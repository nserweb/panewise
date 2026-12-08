using System.Collections.Concurrent;

namespace Panewise.Core;

public sealed class EngineOptions
{
    public MonitorChoice? Monitor { get; init; }
    public ZoneLayout Layout { get; init; } = LayoutTemplates.Defaults()[0];
    public int Gap { get; init; }
    public int Margin { get; init; }
    public int TaskbarHeight { get; init; } = 40;
    public bool ArrowKeys { get; init; } = true;
    public bool VerticalKeys { get; init; } = true;
    public bool LayoutKeys { get; init; } = true;
    public bool NewWindowsToCursorZone { get; init; } = true;
    public bool DragRestore { get; init; } = true;
    public bool DwmTrick { get; init; } = true;
    public IReadOnlyCollection<string> Exclusions { get; init; } = [];
    public bool Paused { get; init; }

    public static EngineOptions From(AppSettings s, bool paused) => new()
    {
        Monitor = s.Monitor,
        Layout = s.GetActiveLayout().Clone(),
        Gap = s.Gap,
        Margin = s.Margin,
        TaskbarHeight = s.Taskbars.Height,
        ArrowKeys = s.Keyboard.Arrows,
        VerticalKeys = s.Keyboard.Vertical,
        LayoutKeys = s.Keyboard.SwitchLayouts,
        NewWindowsToCursorZone = s.NewWindowsToCursorZone,
        DragRestore = s.DragRestore,
        DwmTrick = s.SuppressAnimation,
        Exclusions = s.Exclusions.Select(NormalizeProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase),
        Paused = paused,
    };

    public static string NormalizeProcessName(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    /// <summary>Het gebied dat wordt verdeeld: zonder Windows-taakbalk het hele scherm, anders het werkgebied.</summary>
    public static RECT AreaFor(MonitorDescriptor monitor, ZoneLayout layout) => layout.UsesFullScreen ? monitor.Bounds : monitor.Work;
}

public sealed record EngineLayout(bool Active, string Status, MonitorDescriptor? Monitor, IReadOnlyList<RECT> Zones, LayoutResult Result, ZoneLayout? Layout)
{
    public static readonly EngineLayout Inactive = new(false, Text.Get("Status.NotStarted"), null, [], LayoutResult.Empty, null);
}

/// <summary>
/// Laat vensters op het verdeelde scherm zich gedragen alsof elke zone een eigen monitor is.
/// Alle Windows-hooks en vensterwijzigingen lopen via één eigen thread met berichtenlus.
/// De aanpak voor werkgebiedcoördinaten en onzichtbare randen volgt het idee van PowerToys FancyZones (MIT).
/// </summary>
public sealed class WindowEngine : IDisposable
{
    const uint WM_APP_INVOKE = 0x8001;
    const uint WM_APP_STOP = 0x8002;

    const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
    const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    const uint EVENT_OBJECT_CREATE = 0x8000;
    const uint EVENT_OBJECT_DESTROY = 0x8001;
    const uint EVENT_OBJECT_SHOW = 0x8002;
    const uint EVENT_OBJECT_HIDE = 0x8003;
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    const uint EVENT_OBJECT_CLOAKED = 0x8017;
    const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
    const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;

    sealed class Tracked
    {
        public RECT Saved;   // vensterrechthoek vóór het maximaliseren (schermcoördinaten)
        public int Zone;
        public RECT Applied; // vensterrechthoek na plaatsen in de zone
    }

    readonly object sync = new();
    readonly Dictionary<IntPtr, Tracked> tracked = new();
    readonly Dictionary<IntPtr, int> maxLatency = new();
    readonly ConcurrentQueue<Action> queue = new();
    readonly ManualResetEventSlim ready = new();

    // Alleen op de engine-thread gebruikt
    readonly Dictionary<IntPtr, List<int>> actionTicks = new();
    readonly HashSet<IntPtr> conflicts = new();
    readonly HashSet<IntPtr> inMoveSize = new();
    readonly Dictionary<IntPtr, int> lastMoveSizeEnd = new();
    readonly Dictionary<IntPtr, RECT> dragStart = new();
    readonly Dictionary<IntPtr, RECT> moveStartRect = new();
    readonly Dictionary<IntPtr, int> created = new();
    readonly Dictionary<IntPtr, int> shownNormal = new();
    readonly Dictionary<IntPtr, Shrink> shrinking = new();
    readonly HashSet<IntPtr> known = new();
    readonly HashSet<IntPtr> dwmLogged = new();

    EngineOptions options = new();
    EngineLayout layout = EngineLayout.Inactive;
    Thread? thread;
    uint threadId;
    Native.WinEventDelegate? winEventProc;
    Native.LowLevelKeyboardProc? keyProc;
    IntPtr hookObject, hookCloak, hookSystem, hookKeyboard;
    bool winHeld;
    uint swallowedVk;
    bool fullscreen;

    /// <summary>Indeling gewijzigd. Wordt aangeroepen op de engine-thread.</summary>
    public event Action<EngineLayout>? LayoutChanged;
    /// <summary>Een app op volledig scherm staat wel of niet meer vooraan op het verdeelde scherm. Engine-thread.</summary>
    public event Action<bool>? FullscreenChanged;
    /// <summary>Win+Ctrl+Alt+cijfer: de gebruiker wil indeling nummer (0-based) gebruiken. Engine-thread.</summary>
    public event Action<int>? LayoutHotkey;
    /// <summary>Windows heeft een taakbalk weer zichtbaar gemaakt (voor "verbergen"). Engine-thread.</summary>
    public event Action<IntPtr>? ShellTaskbarShown;

    int windowsDirty = 1;
    static readonly uint ownProcessId = (uint)Environment.ProcessId;
    readonly HashSet<string> elevatedReported = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Een venster van een app met administratorrechten werd gemaximaliseerd, maar Windows staat niet toe dat
    /// Panewise het verplaatst. Eén keer per app.
    /// </summary>
    public event Action<string>? ElevatedWindowSkipped;
    readonly Dictionary<IntPtr, bool> excludedCache = new();

    /// <summary>Of er sinds de vorige vraag vensters zijn bijgekomen, verdwenen, verplaatst of van titel veranderd.</summary>
    public bool TakeWindowsChanged() => Interlocked.Exchange(ref windowsDirty, 0) == 1;

    public EngineLayout Layout { get { lock (sync) return layout; } }

    public void Start(EngineOptions startOptions)
    {
        if (thread is not null) throw new InvalidOperationException("De engine draait al.");
        options = startOptions;
        thread = new Thread(Run) { IsBackground = true, Name = "Venster-engine" };
        thread.Start();
        ready.Wait();
        Invoke(Configure);
    }

    public void Apply(EngineOptions newOptions) => Invoke(() => { options = newOptions; Configure(); });

    /// <summary>Opnieuw schermen uitlezen, bijvoorbeeld na aan- of afkoppelen of slaapstand.</summary>
    public void Reconfigure() => Invoke(Configure);

    public void Stop()
    {
        if (thread is null) return;
        Native.PostThreadMessage(threadId, WM_APP_STOP, IntPtr.Zero, IntPtr.Zero);
        thread.Join(3000);
        thread = null;
    }

    public void Dispose() => Stop();

    public bool IsTracked(IntPtr hwnd) { lock (sync) return tracked.ContainsKey(hwnd); }

    public void Forget(IntPtr hwnd)
    {
        lock (sync) tracked.Remove(hwnd);
        Invoke(() => { conflicts.Remove(hwnd); actionTicks.Remove(hwnd); });
    }

    public int MaxLatency(IntPtr hwnd) { lock (sync) return maxLatency.TryGetValue(hwnd, out int v) ? v : -1; }

    void Invoke(Action action)
    {
        queue.Enqueue(action);
        Native.PostThreadMessage(threadId, WM_APP_INVOKE, IntPtr.Zero, IntPtr.Zero);
    }

    bool Active => layout.Active;
    IntPtr TargetMonitor => layout.Monitor?.Handle ?? IntPtr.Zero;

    // ---------------------------------------------------------------- berichtenlus

    void Run()
    {
        Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); // Per-Monitor V2
        threadId = Native.GetCurrentThreadId();
        Native.PeekMessage(out Native.MSG msg, IntPtr.Zero, 0, 0, 0); // berichtenwachtrij aanmaken

        Native.EnumWindows((h, _) => { known.Add(h); return true; }, IntPtr.Zero);

        winEventProc = OnWinEvent;
        keyProc = OnKey;
        // Ook de eigen vensters (zoals het instellingenvenster) horen erbij; de eigen hulpvensters vallen af in OnWinEvent.
        const uint flags = 0; // WINEVENT_OUTOFCONTEXT
        hookObject = Native.SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, winEventProc, 0, 0, flags);
        hookCloak = Native.SetWinEventHook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED, IntPtr.Zero, winEventProc, 0, 0, flags);
        hookSystem = Native.SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, winEventProc, 0, 0, flags);
        hookKeyboard = Native.SetWindowsHookEx(13, keyProc, Native.GetModuleHandle(null), 0);
        Log.Write($"Hooks actief: vensters={hookObject != IntPtr.Zero}, systeem={hookSystem != IntPtr.Zero}, toetsenbord={hookKeyboard != IntPtr.Zero}");
        ready.Set();

        while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.hwnd == IntPtr.Zero && msg.message == WM_APP_STOP) break;
            if (msg.hwnd == IntPtr.Zero && msg.message == WM_APP_INVOKE)
            {
                while (queue.TryDequeue(out var action)) SafeRun(action);
                continue;
            }
            Native.TranslateMessage(ref msg);
            Native.DispatchMessage(ref msg);
        }

        Native.UnhookWinEvent(hookObject);
        Native.UnhookWinEvent(hookCloak);
        Native.UnhookWinEvent(hookSystem);
        Native.UnhookWindowsHookEx(hookKeyboard);
        Log.Write("Engine gestopt.");
    }

    static void SafeRun(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log.Write("Fout in engine: " + ex); }
    }

    // ---------------------------------------------------------------- configuratie

    void Configure()
    {
        var all = Monitors.GetAll();
        var chosen = Monitors.Select(all, options.Monitor);
        EngineLayout next;
        if (options.Paused) next = new EngineLayout(false, Text.Get("Status.Paused"), chosen, [], LayoutResult.Empty, options.Layout);
        else if (chosen is null) next = new EngineLayout(false, Text.Get("Status.NoMonitor"), null, [], LayoutResult.Empty, options.Layout);
        else
        {
            var result = Geometry.Compute(EngineOptions.AreaFor(chosen, options.Layout), options.Layout, options.Gap, options.Margin, options.TaskbarHeight);
            next = new EngineLayout(true, "actief", chosen, result.WindowRects, result, options.Layout);
        }

        lock (sync) layout = next;
        excludedCache.Clear();
        Interlocked.Exchange(ref windowsDirty, 1);
        Log.Write(next.Active
            ? $"Indeling \"{options.Layout.Name}\" actief op {next.Monitor!.DeviceName} {next.Monitor.Bounds}: {string.Join(", ", next.Zones)}"
            : $"Indeling niet actief: {next.Status}.");

        if (next.Active)
        {
            Reflow();
            AdoptMaximizedWindows();
        }
        CheckFullscreen(force: true);
        LayoutChanged?.Invoke(next);
    }

    /// <summary>Zone-gemaximaliseerde vensters passend maken in de (nieuwe) zones.</summary>
    void Reflow()
    {
        List<KeyValuePair<IntPtr, Tracked>> items;
        lock (sync) items = tracked.ToList();
        foreach (var (hwnd, t) in items)
        {
            if (!Native.IsWindow(hwnd) || Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST) != TargetMonitor)
            {
                lock (sync) tracked.Remove(hwnd);
                continue;
            }
            int zone = Geometry.ZoneIndexAt(layout.Zones, Native.Frame(hwnd).Center);
            SetNormal(hwnd, layout.Zones[zone], TargetMonitor);
            var applied = FitFrameTo(hwnd, layout.Zones[zone]);
            lock (sync) tracked[hwnd] = new Tracked { Saved = t.Saved, Zone = zone, Applied = applied };
        }
    }

    /// <summary>Vensters die al echt gemaximaliseerd op het verdeelde scherm staan, in hun zone zetten.</summary>
    void AdoptMaximizedWindows()
    {
        var list = new List<IntPtr>();
        Native.EnumWindows((h, _) => { if (Native.IsZoomed(h)) list.Add(h); return true; }, IntPtr.Zero);
        foreach (var h in list) HandleMaximized(h, (uint)Environment.TickCount);
    }

    // ---------------------------------------------------------------- gebeurtenissen

    void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint evThread, uint evTime)
    {
        if (hwnd == IntPtr.Zero) return;
        // Eigen hulpvensters (taakbalken, scheidingslijnen, het oplichten van de vakken) negeren.
        if (Native.ProcessIdOf(hwnd) == ownProcessId && (Native.ExStyle(hwnd) & Native.WS_EX_TOOLWINDOW) != 0) return;
        if (ev == EVENT_SYSTEM_FOREGROUND)
        {
            windowsDirty = 1;
            SafeRun(() => CheckFullscreen(false));
            return;
        }
        if (idObject != 0 || idChild != 0) return;
        if (ev is EVENT_OBJECT_CREATE or EVENT_OBJECT_DESTROY or EVENT_OBJECT_SHOW or EVENT_OBJECT_HIDE or EVENT_OBJECT_LOCATIONCHANGE
            or EVENT_OBJECT_NAMECHANGE or EVENT_OBJECT_CLOAKED or EVENT_OBJECT_UNCLOAKED or EVENT_SYSTEM_MOVESIZEEND or 0x0016 or EVENT_SYSTEM_MINIMIZEEND)
            windowsDirty = 1;
        if (ev == EVENT_OBJECT_SHOW && ShellTaskbarShown is not null && Native.ClassName(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            ShellTaskbarShown.Invoke(hwnd);
            return;
        }

        SafeRun(() =>
        {
            switch (ev)
            {
                case EVENT_OBJECT_CREATE:
                    if (Native.GetAncestor(hwnd, Native.GA_ROOT) == hwnd) created[hwnd] = Environment.TickCount;
                    break;

                case EVENT_OBJECT_LOCATIONCHANGE:
                    if (Native.IsZoomed(hwnd)) HandleMaximized(hwnd, evTime);
                    else if (dragStart.ContainsKey(hwnd)) HandleDragFromZoneMaximized(hwnd);
                    else if (shrinking.ContainsKey(hwnd)) CheckShrinkHeld(hwnd);
                    if (hwnd == Native.GetForegroundWindow()) CheckFullscreen(false);
                    break;

                case EVENT_OBJECT_SHOW:
                case EVENT_OBJECT_UNCLOAKED:
                    if (Native.IsZoomed(hwnd)) HandleMaximized(hwnd, evTime);
                    else if (IsManaged(hwnd) && known.Add(hwnd) && IsNew(hwnd)) PlaceNewWindow(hwnd);
                    if (IsManaged(hwnd)) known.Add(hwnd);
                    if (!Native.IsZoomed(hwnd)) shownNormal.TryAdd(hwnd, Environment.TickCount);
                    break;

                case EVENT_OBJECT_DESTROY:
                    lock (sync) { tracked.Remove(hwnd); maxLatency.Remove(hwnd); }
                    conflicts.Remove(hwnd); actionTicks.Remove(hwnd); inMoveSize.Remove(hwnd);
                    lastMoveSizeEnd.Remove(hwnd); dragStart.Remove(hwnd); moveStartRect.Remove(hwnd);
                    created.Remove(hwnd); known.Remove(hwnd); dwmLogged.Remove(hwnd);
                    shownNormal.Remove(hwnd); shrinking.Remove(hwnd); excludedCache.Remove(hwnd);
                    break;

                case EVENT_SYSTEM_MOVESIZESTART:
                {
                    inMoveSize.Add(hwnd);
                    var r = Native.WindowRect(hwnd);
                    moveStartRect[hwnd] = r;
                    if (IsTracked(hwnd)) dragStart[hwnd] = r;
                    break;
                }

                case EVENT_SYSTEM_MOVESIZEEND:
                {
                    inMoveSize.Remove(hwnd);
                    dragStart.Remove(hwnd);
                    // Een klik op de titelbalk (ook de eerste klik van een dubbelklik) start een sleepbeweging zonder
                    // verplaatsing. Alleen een echte verplaatsing telt als slepen.
                    var r = Native.WindowRect(hwnd);
                    if (moveStartRect.TryGetValue(hwnd, out var start) && (Native.IsZoomed(hwnd) || !r.Near(start, 0)))
                        lastMoveSizeEnd[hwnd] = Environment.TickCount;
                    moveStartRect.Remove(hwnd);
                    CheckManualMove(hwnd);
                    break;
                }
            }
        });
    }

    bool IsNew(IntPtr hwnd) => created.TryGetValue(hwnd, out int t) && Environment.TickCount - t < 5000;

    /// <summary>
    /// Opent een nieuw venster gemaximaliseerd, dan komt het in de zone van de muis. Een venster dat al even normaal
    /// in beeld stond en daarna wordt gemaximaliseerd, is een gewone keuze van de gebruiker: dat blijft in zijn eigen zone.
    /// </summary>
    bool OpensMaximized(IntPtr hwnd) =>
        IsNew(hwnd) && (!shownNormal.TryGetValue(hwnd, out int t) || Environment.TickCount - t < 1000);

    bool IsManaged(IntPtr hwnd) => IsManageable(hwnd) && !IsExcluded(hwnd);

    /// <summary>Vensters van apps op de uitzonderingenlijst laat de engine helemaal met rust.</summary>
    bool IsExcluded(IntPtr hwnd)
    {
        if (options.Exclusions.Count == 0) return false;
        if (excludedCache.TryGetValue(hwnd, out bool excluded)) return excluded;
        excluded = options.Exclusions.Contains(Native.ProcessName(hwnd));
        excludedCache[hwnd] = excluded;
        return excluded;
    }

    static bool IsManageable(IntPtr hwnd)
    {
        if (Native.GetAncestor(hwnd, Native.GA_ROOT) != hwnd) return false;
        if (!Native.IsWindowVisible(hwnd)) return false;
        long style = Native.Style(hwnd), ex = Native.ExStyle(hwnd);
        if ((style & Native.WS_CHILD) != 0) return false;
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;
        if ((style & Native.WS_MAXIMIZEBOX) == 0) return false;
        if (Native.IsCloaked(hwnd)) return false;
        string cls = Native.ClassName(hwnd);
        return cls is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    // ---------------------------------------------------------------- maximaliseren

    void HandleMaximized(IntPtr hwnd, uint evTime)
    {
        if (!Active || !IsManaged(hwnd) || conflicts.Contains(hwnd)) return;
        IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
        if (mon != TargetMonitor) return;

        string desc = Native.Describe(hwnd);
        if (!Native.IsElevated && Native.HasHigherIntegrity(hwnd))
        {
            string name = Native.ProcessName(hwnd);
            if (elevatedReported.Add(name))
            {
                Log.Write($"{desc}: app draait als administrator; verplaatsen kan alleen als Panewise dat ook doet.");
                ElevatedWindowSkipped?.Invoke(name);
            }
            return;
        }
        if (TooManyActions(hwnd))
        {
            conflicts.Add(hwnd);
            Log.Write($"{desc}: te veel wijzigingen achter elkaar; dit venster wordt verder met rust gelaten.");
            return;
        }

        int start = Environment.TickCount;
        var current = Native.WindowRect(hwnd);
        bool movedInLoop = inMoveSize.Contains(hwnd) && moveStartRect.TryGetValue(hwnd, out var ms) && !current.Near(ms, 0);
        bool dragged = movedInLoop || (lastMoveSizeEnd.TryGetValue(hwnd, out int lastEnd) && start - lastEnd < 600);

        Tracked? previous;
        lock (sync)
        {
            if (tracked.TryGetValue(hwnd, out previous)) tracked.Remove(hwnd);
        }

        if (previous is not null && !dragged)
        {
            SetNormal(hwnd, previous.Saved, mon);
            Log.Write($"{desc}: nogmaals gemaximaliseerd, terugzetten naar {previous.Saved}");
        }
        else
        {
            var wp = Placement(hwnd);
            RECT saved = previous?.Saved ?? WorkspaceToScreen(wp.rcNormalPosition, mon);
            bool isNew = OpensMaximized(hwnd) && options.NewWindowsToCursorZone;
            int zone = PickZone(saved, preferCursor: dragged || isNew);
            var z = layout.Zones[zone];
            SetNormal(hwnd, z, mon);
            var applied = FitFrameTo(hwnd, z);
            lock (sync) tracked[hwnd] = new Tracked { Saved = saved, Zone = zone, Applied = applied };
            Log.Write($"{desc}: gemaximaliseerd in zone {zone + 1}{(dragged ? " (via slepen)" : isNew ? " (nieuw venster)" : "")}");
        }

        int now = Environment.TickCount;
        int latency = unchecked(now - (int)evTime);
        if (latency < 0 || latency > 60000) latency = now - start;
        lock (sync)
        {
            if (!maxLatency.TryGetValue(hwnd, out int old) || latency > old) maxLatency[hwnd] = latency;
        }
    }

    bool TooManyActions(IntPtr hwnd)
    {
        int now = Environment.TickCount;
        if (!actionTicks.TryGetValue(hwnd, out var ticks)) actionTicks[hwnd] = ticks = new List<int>();
        ticks.RemoveAll(t => now - t > 2000);
        ticks.Add(now);
        return ticks.Count > 6;
    }

    int PickZone(RECT saved, bool preferCursor)
    {
        Native.GetCursorPos(out var cursor);
        if (preferCursor && OnTarget(cursor)) return Geometry.ZoneIndexAt(layout.Zones, cursor);
        if (OnTarget(saved.Center)) return Geometry.ZoneIndexAt(layout.Zones, saved.Center);
        if (OnTarget(cursor)) return Geometry.ZoneIndexAt(layout.Zones, cursor);
        return 0;
    }

    bool OnTarget(POINT p) => Native.MonitorFromPoint(p, Native.MONITOR_DEFAULTTONULL) == TargetMonitor;

    void CheckManualMove(IntPtr hwnd)
    {
        Tracked? t;
        lock (sync) { if (!tracked.TryGetValue(hwnd, out t)) return; }
        if (Native.IsZoomed(hwnd)) return; // naar de bovenrand gesleept: HandleMaximized regelt dit
        if (!Native.WindowRect(hwnd).Near(t.Applied, 2))
        {
            lock (sync) tracked.Remove(hwnd);
            Log.Write($"{Native.Describe(hwnd)}: handmatig verplaatst of van formaat veranderd.");
        }
    }

    /// <summary>
    /// Wegslepen vanuit zone-gemaximaliseerd: net als bij een echt gemaximaliseerd venster krimpt het venster bij
    /// de eerste beweging terug, met de muis op dezelfde relatieve plek. De sleepbeweging van Windows onthoudt de oude
    /// grootte; daarom wordt die afgebroken en meteen opnieuw gestart vanaf het verkleinde venster.
    /// </summary>
    void HandleDragFromZoneMaximized(IntPtr hwnd)
    {
        var start = dragStart[hwnd];
        var now = Native.WindowRect(hwnd);
        if (now.Width != start.Width || now.Height != start.Height) { dragStart.Remove(hwnd); return; } // formaat wijzigen
        if (now.Left == start.Left && now.Top == start.Top) return; // nog niet bewogen
        dragStart.Remove(hwnd);
        if (!options.DragRestore) return; // CheckManualMove maakt het venster daarna gewoon los

        Tracked? t;
        lock (sync)
        {
            if (!tracked.TryGetValue(hwnd, out t)) return;
            tracked.Remove(hwnd);
        }

        ShrinkAndRestartDrag(hwnd, now, t.Saved.Width, t.Saved.Height);
        shrinking[hwnd] = new Shrink(t.Saved.Width, t.Saved.Height, start.Width, start.Height, Environment.TickCount);
        Log.Write($"{Native.Describe(hwnd)}: weggesleept, terug naar {t.Saved.Width}x{t.Saved.Height}");
    }

    static void ShrinkAndRestartDrag(IntPtr hwnd, RECT now, int width, int height)
    {
        Native.GetCursorPos(out var cursor);
        var target = Geometry.DragRestoreRect(now, cursor, width, height);
        bool buttonDown = Native.KeyDown(0x01);
        // De sleepbeweging eerst echt laten stoppen; anders kan die het oude formaat nog terugzetten.
        if (buttonDown) Native.SendMessageTimeout(hwnd, 0x001F, IntPtr.Zero, IntPtr.Zero, 2, 200, out _); // WM_CANCELMODE
        Native.SetWindowPos(hwnd, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        if (buttonDown) Native.PostMessage(hwnd, 0x0112, new IntPtr(0xF012), IntPtr.Zero); // SC_MOVE | HTCAPTION
    }

    sealed record Shrink(int Width, int Height, int ZoneWidth, int ZoneHeight, int Tick)
    {
        public int Retries { get; set; }
    }

    /// <summary>
    /// Vlak na het wegslepen kan de sleepbeweging van de app zelf het zonevullende formaat terugzetten.
    /// Gebeurt dat, dan wordt het verkleinen nog één keer herhaald.
    /// </summary>
    void CheckShrinkHeld(IntPtr hwnd)
    {
        var s = shrinking[hwnd];
        if (Environment.TickCount - s.Tick > 2000 || !Native.KeyDown(0x01)) { shrinking.Remove(hwnd); return; }
        var now = Native.WindowRect(hwnd);
        if (now.Width != s.ZoneWidth || now.Height != s.ZoneHeight) return;
        if (s.Retries >= 2) { shrinking.Remove(hwnd); return; }
        s.Retries++;
        ShrinkAndRestartDrag(hwnd, now, s.Width, s.Height);
        Log.Write($"{Native.Describe(hwnd)}: app zette het oude formaat terug; opnieuw verkleind");
    }

    void RestoreFromKeyboard(IntPtr hwnd)
    {
        Tracked? t;
        lock (sync)
        {
            if (!tracked.TryGetValue(hwnd, out t)) return;
            tracked.Remove(hwnd);
        }
        SetNormal(hwnd, t.Saved, Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST));
        Log.Write($"{Native.Describe(hwnd)}: Win+Omlaag, terugzetten naar {t.Saved}");
    }

    // ---------------------------------------------------------------- verplaatsen tussen zones

    /// <summary>Het vak waar een venster nu bij hoort: het onthouden vak, anders het vak onder het midden van het venster.</summary>
    int CurrentZone(IntPtr hwnd, out Tracked? t, out RECT frame)
    {
        lock (sync) tracked.TryGetValue(hwnd, out t);
        frame = Native.Frame(hwnd);
        int from = t?.Zone ?? Geometry.ZoneIndexAt(layout.Zones, frame.Center);
        return Math.Clamp(from, 0, layout.Zones.Count - 1);
    }

    /// <summary>Buurvak in een richting; null als er geen is. Werkt op de engine-thread én in de toetsenbordhook.</summary>
    int? NeighbourZone(IntPtr hwnd, int dx, int dy)
    {
        var zones = layout.Zones;
        if (zones.Count == 0) return null;
        int from = CurrentZone(hwnd, out _, out var frame);
        var reference = frame.Center;
        if (!zones[from].Contains(reference)) reference = zones[from].Center;
        int to = Geometry.Neighbour(zones, from, dx, dy, reference);
        return to < 0 ? null : to;
    }

    void MoveZone(IntPtr hwnd, int dx, int dy)
    {
        if (!Active || !Native.IsWindow(hwnd)) return;
        var zones = layout.Zones;
        var monitor = layout.Monitor!;
        int from = CurrentZone(hwnd, out var t, out var frame);
        int to = NeighbourZone(hwnd, dx, dy) ?? -1;
        string desc = Native.Describe(hwnd);

        if (to >= 0)
        {
            if (t is not null)
            {
                var saved = Geometry.MoveBetween(t.Saved, zones[from], zones[to]);
                SetNormal(hwnd, zones[to], monitor.Handle);
                var applied = FitFrameTo(hwnd, zones[to]);
                lock (sync) tracked[hwnd] = new Tracked { Saved = saved, Zone = to, Applied = applied };
            }
            else
            {
                SetFrame(hwnd, Geometry.MoveBetween(frame, zones[from], zones[to]));
            }
            Log.Write($"{desc}: naar zone {to + 1}");
            return;
        }

        if (dx == 0) return; // boven en onder: alleen binnen het verdeelde scherm
        var all = Monitors.GetAll();
        var current = all.FirstOrDefault(m => m.Handle == monitor.Handle) ?? monitor;
        var neighbour = Monitors.Neighbour(all, current, dx);
        if (neighbour is null) return;

        if (t is not null)
        {
            lock (sync) tracked.Remove(hwnd);
            var normal = Geometry.MoveBetween(t.Saved, zones[from], neighbour.Work);
            SetNormal(hwnd, normal, neighbour.Handle);
            Native.ShowWindow(hwnd, Native.SW_MAXIMIZE);
        }
        else
        {
            SetFrame(hwnd, Geometry.MoveBetween(frame, zones[from], neighbour.Work));
        }
        Log.Write($"{desc}: naar scherm {neighbour.DeviceName}");
    }

    // ---------------------------------------------------------------- nieuwe vensters

    void PlaceNewWindow(IntPtr hwnd)
    {
        if (!Active || !options.NewWindowsToCursorZone) return;
        if (Native.GetWindow(hwnd, 4) != IntPtr.Zero) return; // GW_OWNER: dialoogvensters niet verplaatsen
        if (Native.IsIconic(hwnd)) return;
        if (Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST) != TargetMonitor) return;
        Native.GetCursorPos(out var cursor);
        if (!OnTarget(cursor)) return;

        int zi = Geometry.ZoneIndexAt(layout.Zones, cursor);
        var zone = layout.Zones[zi];
        var frame = Native.Frame(hwnd);
        if (frame.Left >= zone.Left - 8 && frame.Right <= zone.Right + 8 && frame.Top >= zone.Top - 8 && frame.Bottom <= zone.Bottom + 8)
            return; // staat al in deze zone
        SetFrame(hwnd, Geometry.CenterInArea(frame, zone));
        Log.Write($"{Native.Describe(hwnd)}: nieuw venster in zone {zi + 1} gezet");
    }

    // ---------------------------------------------------------------- volledig scherm

    void CheckFullscreen(bool force)
    {
        bool fs = false;
        if (Active)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero && Native.ClassName(fg) is not ("Progman" or "WorkerW" or "Shell_TrayWnd") && !Native.IsZoomed(fg))
            {
                var r = Native.WindowRect(fg);
                var b = layout.Monitor!.Bounds;
                fs = r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
            }
        }
        if (fs == fullscreen && !force) return;
        fullscreen = fs;
        FullscreenChanged?.Invoke(fs);
    }

    // ---------------------------------------------------------------- vensters plaatsen

    void SetNormal(IntPtr hwnd, RECT screenRect, IntPtr monitor)
    {
        if (options.DwmTrick) SetTransitionsDisabled(hwnd, true);
        var wp = Placement(hwnd);
        wp.showCmd = Native.SW_SHOWNOACTIVATE;
        wp.flags &= ~2; // WPF_RESTORETOMAXIMIZED
        wp.rcNormalPosition = ScreenToWorkspace(screenRect, monitor);
        Native.SetWindowPlacement(hwnd, ref wp);
        if (options.DwmTrick)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(400);
                SetTransitionsDisabled(hwnd, false);
            });
        }
    }

    void SetTransitionsDisabled(IntPtr hwnd, bool disabled)
    {
        int value = disabled ? 1 : 0;
        int hr = Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_TRANSITIONS_FORCEDISABLED, ref value, 4);
        if (hr != 0)
        {
            bool first;
            lock (sync) first = dwmLogged.Add(hwnd);
            if (first) Log.Write($"Animatie uitzetten niet toegestaan voor {Native.ClassName(hwnd)} (0x{hr:X8})");
        }
    }

    /// <summary>Maakt het zichtbare kader (zonder onzichtbare rand) precies gelijk aan de zone.</summary>
    static RECT FitFrameTo(IntPtr hwnd, RECT zone)
    {
        SetFrame(hwnd, zone);
        return Native.WindowRect(hwnd);
    }

    /// <summary>Plaatst een venster zo dat het zichtbare kader op de gegeven rechthoek valt.</summary>
    static void SetFrame(IntPtr hwnd, RECT frameTarget)
    {
        var wr = Native.WindowRect(hwnd);
        var fr = Native.Frame(hwnd);
        int l = fr.Left - wr.Left, t = fr.Top - wr.Top, r = wr.Right - fr.Right, b = wr.Bottom - fr.Bottom;
        if (l is < 0 or > 30 || t is < 0 or > 30 || r is < 0 or > 30 || b is < 0 or > 30) l = t = r = b = 0;
        int x = frameTarget.Left - l, y = frameTarget.Top - t;
        int w = frameTarget.Right + r - x, h = frameTarget.Bottom + b - y;
        const uint flags = Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
        Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, flags);

        // Sommige vensters (bijvoorbeeld het Configuratiescherm) worden door Windows ineens veel breder zodra hun
        // onzichtbare rand een stukje over een ander scherm valt. Dan binnen de schermrand blijven.
        var asked = new RECT(x, y, x + w, y + h);
        var got = Native.WindowRect(hwnd);
        if (got.Near(asked, 2)) return;
        var screen = Native.MonitorBoundsAt(frameTarget.Center);
        var inside = new RECT(Math.Max(x, screen.Left), Math.Max(y, screen.Top), Math.Min(x + w, screen.Right), Math.Min(y + h, screen.Bottom));
        if (inside.Near(asked, 0)) return; // stak niet uit; de app heeft zelf een minimum- of maximumgrootte
        Native.SetWindowPos(hwnd, IntPtr.Zero, inside.Left, inside.Top, inside.Width, inside.Height, flags);
        Log.Write($"{Native.Describe(hwnd)}: paste niet over de schermrand; binnen het scherm gezet.");
    }

    static Native.WINDOWPLACEMENT Placement(IntPtr hwnd)
    {
        var wp = new Native.WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(hwnd, ref wp);
        return wp;
    }

    static (int dx, int dy) WorkspaceOffset(IntPtr monitor)
    {
        var mi = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
        Native.GetMonitorInfo(monitor, ref mi);
        return (mi.rcWork.Left - mi.rcMonitor.Left, mi.rcWork.Top - mi.rcMonitor.Top);
    }

    static RECT ScreenToWorkspace(RECT r, IntPtr monitor)
    {
        var (dx, dy) = WorkspaceOffset(monitor);
        return r.Offset(-dx, -dy);
    }

    static RECT WorkspaceToScreen(RECT r, IntPtr monitor)
    {
        var (dx, dy) = WorkspaceOffset(monitor);
        return r.Offset(dx, dy);
    }

    // ---------------------------------------------------------------- toetsenbord

    /// <summary>
    /// Win+Omhoog op een zone-gemaximaliseerd venster doet niets (het is al gemaximaliseerd); Win+Omlaag zet het terug
    /// in plaats van het te minimaliseren. Win+(Shift+)Links/Rechts verplaatst tussen virtuele schermen.
    /// </summary>
    IntPtr OnKey(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            int m = wParam.ToInt32();
            bool down = m is 0x0100 or 0x0104;
            bool up = m is 0x0101 or 0x0105;
            uint vk = k.vkCode;

            if (vk is 0x5B or 0x5C)
            {
                if (down) winHeld = true; else if (up) winHeld = false;
            }
            else if (vk is 0x25 or 0x26 or 0x27 or 0x28 || vk is >= 0x31 and <= 0x39)
            {
                if (swallowedVk == vk)
                {
                    if (up) swallowedVk = 0;
                    return new IntPtr(1);
                }
                bool win = winHeld || Native.KeyDown(0x5B) || Native.KeyDown(0x5C);
                bool ctrl = Native.KeyDown(0x11), alt = Native.KeyDown(0x12);
                bool shift = Native.KeyDown(0x10);
                if (down && win && TryHandleKey(vk, shift, ctrl, alt)) return new IntPtr(1);
            }
        }
        return Native.CallNextHookEx(hookKeyboard, nCode, wParam, lParam);
    }

    bool TryHandleKey(uint vk, bool shift, bool ctrl, bool alt)
    {
        // Win+Ctrl+Alt+1..9: indeling kiezen (ook als de engine gepauzeerd of het scherm niet aangesloten is).
        if (vk is >= 0x31 and <= 0x39)
        {
            if (!(ctrl && alt && !shift) || !options.LayoutKeys || LayoutHotkey is null) return false;
            swallowedVk = vk;
            int index = (int)(vk - 0x31);
            ThreadPool.QueueUserWorkItem(_ => LayoutHotkey?.Invoke(index));
            Input.SendDummyKey();
            return true;
        }
        if (!Active || ctrl) return false;

        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;

        if (alt)
        {
            // Win+Alt+↑/↓: naar het virtuele scherm erboven of eronder, als dat er is.
            if (vk is not (0x26 or 0x28) || shift || !options.VerticalKeys) return false;
            IntPtr w = Native.GetAncestor(fg, Native.GA_ROOT);
            if (!IsManaged(w)) w = Native.GetAncestor(fg, Native.GA_ROOTOWNER);
            if (!IsManaged(w) || Native.MonitorFromWindow(w, Native.MONITOR_DEFAULTTONEAREST) != TargetMonitor) return false;
            int dy = vk == 0x26 ? -1 : 1;
            if (NeighbourZone(w, 0, dy) is null) return false;
            swallowedVk = vk;
            Invoke(() => MoveZone(w, 0, dy));
            Input.SendDummyKey();
            return true;
        }

        if (vk is 0x26 or 0x28)
        {
            if (shift) return false; // Win+Shift+Omhoog/Omlaag is van Windows
            IntPtr root = Native.GetAncestor(fg, Native.GA_ROOT);
            IntPtr owner = Native.GetAncestor(fg, Native.GA_ROOTOWNER);
            IntPtr target = IsTracked(root) ? root : IsTracked(owner) ? owner : IntPtr.Zero;
            if (target == IntPtr.Zero) return false;
            swallowedVk = vk;
            if (vk == 0x28) Invoke(() => RestoreFromKeyboard(target));
            Input.SendDummyKey();
            return true;
        }

        if (!options.ArrowKeys) return false;
        IntPtr hwnd = Native.GetAncestor(fg, Native.GA_ROOT);
        if (!IsManaged(hwnd)) hwnd = Native.GetAncestor(fg, Native.GA_ROOTOWNER);
        if (!IsManaged(hwnd) || Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST) != TargetMonitor) return false;
        swallowedVk = vk;
        int direction = vk == 0x25 ? -1 : 1;
        Invoke(() => MoveZone(hwnd, direction, 0));
        Input.SendDummyKey();
        return true;
    }
}
