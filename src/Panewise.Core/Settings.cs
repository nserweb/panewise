using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Panewise.Core;

public sealed class MonitorChoice
{
    [JsonPropertyName("device")] public string Device { get; set; } = "";
    [JsonPropertyName("width")] public int Width { get; set; }
    [JsonPropertyName("height")] public int Height { get; set; }
}

public sealed class DividerSettings
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("thickness")] public int Thickness { get; set; } = 2;
    [JsonPropertyName("color")] public string Color { get; set; } = "#5A5A5A";
    [JsonPropertyName("opacity")] public int Opacity { get; set; } = 100;
    [JsonPropertyName("hideForFullScreen")] public bool HideForFullscreen { get; set; } = true;
}

public sealed class TaskbarSettings
{
    public const string StyleWindows11 = "windows11", StyleCompact = "compact";
    public const string AlignCenter = "center", AlignLeft = "left";

    /// <summary>"windows11": like the Windows 11 taskbar. "compact": icons with titles, aligned left.</summary>
    [JsonPropertyName("style")] public string Style { get; set; } = StyleWindows11;
    [JsonPropertyName("height")] public int Height { get; set; } = 48;
    [JsonPropertyName("alignment")] public string Alignment { get; set; } = AlignCenter;
    [JsonPropertyName("titles")] public bool ShowTitles { get; set; }
    [JsonPropertyName("startButton")] public bool StartButton { get; set; } = true;
    [JsonPropertyName("search")] public bool Search { get; set; } = true;
    /// <summary>Search as a box with text (the Windows 11 default) or as an icon only.</summary>
    [JsonPropertyName("searchBox")] public bool SearchBox { get; set; } = true;
    [JsonPropertyName("taskView")] public bool TaskView { get; set; } = true;
    [JsonPropertyName("pinnedApps")] public bool PinnedApps { get; set; } = true;
    [JsonPropertyName("systemIcons")] public bool SystemIcons { get; set; } = true;
    [JsonPropertyName("clock")] public bool Clock { get; set; } = true;
    [JsonPropertyName("date")] public bool Date { get; set; } = true;
    [JsonPropertyName("showDesktop")] public bool ShowDesktop { get; set; } = true;
    [JsonPropertyName("hoverPreviews")] public bool Previews { get; set; } = true;
    [JsonPropertyName("translucent")] public bool Translucent { get; set; } = true;

    [JsonIgnore] public bool IsWindows11 => Style != StyleCompact;

    /// <summary>The default parts of a style, as a starting point for your own choices.</summary>
    public static TaskbarSettings Preset(string style) => style == StyleCompact
        ? new TaskbarSettings
        {
            Style = StyleCompact, Height = 40, Alignment = AlignLeft, ShowTitles = true, Search = false, TaskView = false,
            PinnedApps = false, SystemIcons = false, ShowDesktop = false, Previews = false, Translucent = false,
        }
        : new TaskbarSettings();
}

public sealed class KeyboardSettings
{
    /// <summary>Win+Left and Win+Right move between virtual monitors.</summary>
    [JsonPropertyName("arrows")] public bool Arrows { get; set; } = true;
    /// <summary>Win+Alt+Up and Win+Alt+Down move to the virtual monitor above or below.</summary>
    [JsonPropertyName("vertical")] public bool Vertical { get; set; } = true;
    /// <summary>Win+Ctrl+Alt+1 to 9 picks a layout.</summary>
    [JsonPropertyName("switchLayouts")] public bool SwitchLayouts { get; set; } = true;
}

/// <summary>The settings as stored in settings.json, which users may read and edit by hand.</summary>
public sealed class AppSettings
{
    /// <summary>4: English names. 3 and older used Dutch names and are converted on load.</summary>
    public const int CurrentVersion = 4;
    public const string LanguageAuto = "auto";

    [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
    [JsonPropertyName("monitor")] public MonitorChoice? Monitor { get; set; }
    [JsonPropertyName("layouts")] public List<ZoneLayout> Layouts { get; set; } = LayoutTemplates.Defaults();
    [JsonPropertyName("activeLayout")] public string ActiveLayout { get; set; } = "50/50";
    [JsonPropertyName("gap")] public int Gap { get; set; }
    [JsonPropertyName("margin")] public int Margin { get; set; }
    [JsonPropertyName("divider")] public DividerSettings Divider { get; set; } = new();
    [JsonPropertyName("taskbars")] public TaskbarSettings Taskbars { get; set; } = new();
    [JsonPropertyName("keyboard")] public KeyboardSettings Keyboard { get; set; } = new();
    [JsonPropertyName("newWindowsInMouseZone")] public bool NewWindowsToCursorZone { get; set; } = true;
    [JsonPropertyName("dragAwayRestores")] public bool DragRestore { get; set; } = true;
    [JsonPropertyName("suppressAnimation")] public bool SuppressAnimation { get; set; } = true;
    /// <summary>Process names (without .exe) of apps that maximize over the whole screen as usual.</summary>
    [JsonPropertyName("exceptions")] public List<string> Exclusions { get; set; } = [];
    [JsonPropertyName("firstRunCompleted")] public bool FirstRunCompleted { get; set; }
    /// <summary>"nl", "en" or "auto" (the Windows language).</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = LanguageAuto;
    /// <summary>Run as administrator, so windows of apps with administrator rights work too.</summary>
    [JsonPropertyName("runAsAdministrator")] public bool RunAsAdministrator { get; set; }

    /// <summary>The active layout; if that name doesn't exist (any more), the first one.</summary>
    public ZoneLayout GetActiveLayout() =>
        Layouts.FirstOrDefault(l => string.Equals(l.Name, ActiveLayout, StringComparison.OrdinalIgnoreCase))
        ?? Layouts.FirstOrDefault()
        ?? LayoutTemplates.Defaults()[0];

    public List<string> Validate()
    {
        var errors = new List<string>();
        if (Layouts is null || Layouts.Count == 0) errors.Add(Text.Get("Error.NoLayouts"));
        else
        {
            if (Layouts.Count > 50) errors.Add(Text.Get("Error.TooManyLayouts"));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in Layouts)
            {
                if (l is null) { errors.Add(Text.Get("Error.EmptyLayout")); continue; }
                if (string.IsNullOrWhiteSpace(l.Name)) errors.Add(Text.Get("Error.NoName"));
                else if (l.Name.Length > 40) errors.Add(Text.Format("Error.LongName", l.Name[..20]));
                else if (!seen.Add(l.Name.Trim())) errors.Add(Text.Format("Error.DoubleName", l.Name));
                errors.AddRange(LayoutEditing.Validate(l));
            }
        }
        if (Gap < 0 || Gap > 100) errors.Add(Text.Format("Error.Range", "gap", 0, 100));
        if (Margin < 0 || Margin > 200) errors.Add(Text.Format("Error.Range", "margin", 0, 200));
        if (Divider is null) errors.Add(Text.Format("Error.Missing", "divider"));
        else
        {
            if (Divider.Thickness < 1 || Divider.Thickness > 20) errors.Add(Text.Format("Error.Range", "divider.thickness", 1, 20));
            if (!Geometry.TryParseColor(Divider.Color, out _, out _, out _)) errors.Add(Text.Get("Error.Color"));
            if (Divider.Opacity < 10 || Divider.Opacity > 100) errors.Add(Text.Format("Error.Range", "divider.opacity", 10, 100));
        }
        if (Taskbars is null) errors.Add(Text.Format("Error.Missing", "taskbars"));
        else
        {
            if (Taskbars.Height < 28 || Taskbars.Height > 72) errors.Add(Text.Format("Error.Range", "taskbars.height", 28, 72));
            if (Taskbars.Style is not (TaskbarSettings.StyleWindows11 or TaskbarSettings.StyleCompact)) errors.Add(Text.Get("Error.TaskbarStyle"));
            if (Taskbars.Alignment is not (TaskbarSettings.AlignCenter or TaskbarSettings.AlignLeft)) errors.Add(Text.Get("Error.TaskbarAlign"));
        }
        if (Keyboard is null) errors.Add(Text.Format("Error.Missing", "keyboard"));
        if (Exclusions is null) errors.Add(Text.Format("Error.Missing", "exceptions"));
        else if (Exclusions.Any(string.IsNullOrWhiteSpace)) errors.Add(Text.Get("Error.EmptyExclusion"));
        if (Language is not (LanguageAuto or "nl" or "en")) errors.Add(Text.Get("Error.Language"));
        if (Monitor is not null && (Monitor.Width < 0 || Monitor.Height < 0)) errors.Add(Text.Get("Error.Monitor"));
        return errors;
    }

    public AppSettings Clone() => SettingsStore.Parse(SettingsStore.Serialize(this));
}

/// <summary>Reads, watches and writes settings.json.</summary>
public sealed class SettingsStore : IDisposable
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    readonly object gate = new();
    FileSystemWatcher? watcher;
    Timer? debounce;
    string? lastWritten;

    public string Directory { get; }
    public string FilePath { get; }
    public AppSettings Current { get; private set; } = new();

    /// <summary>New, valid settings from the file (after the user changed it).</summary>
    public event Action<AppSettings>? Changed;
    /// <summary>The file contains an error; the last good settings stay active.</summary>
    public event Action<string>? Error;

    public SettingsStore(string? directory = null)
    {
        Directory = directory ?? DefaultDirectory();
        FilePath = Path.Combine(Directory, "settings.json");
    }

    /// <summary>
    /// %AppData%\Panewise. Settings of the version that was still called "Monitor Optimizer" are copied over once.
    /// </summary>
    static string DefaultDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string dir = Path.Combine(appData, "Panewise");
        string oldFile = Path.Combine(appData, "monitoroptimizer", "settings.json");
        try
        {
            if (!File.Exists(Path.Combine(dir, "settings.json")) && File.Exists(oldFile))
            {
                System.IO.Directory.CreateDirectory(dir);
                File.Copy(oldFile, Path.Combine(dir, "settings.json"));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return dir;
    }

    public static string Serialize(AppSettings s) => JsonSerializer.Serialize(s, Options);

    /// <summary>Reads settings, including older formats. Throws a JsonException on an error.</summary>
    public static AppSettings Parse(string json)
    {
        var node = JsonNode.Parse(json, documentOptions: DocumentOptions) as JsonObject
            ?? throw new JsonException("The file contains no settings.");
        Migrate(node);
        return node.Deserialize<AppSettings>(Options) ?? throw new JsonException("The file is empty.");
    }

    /// <summary>
    /// Converts older settings. Version 1: columns only. Version 2: layouts as a tree of splits. Version 3: layouts as
    /// free zones. Versions 1 to 3 used Dutch names; version 4 uses English names. Files without any Dutch name are
    /// taken as the current format, so a hand-written file doesn't need a version.
    /// </summary>
    static void Migrate(JsonObject o)
    {
        if (!IsOld(o)) return;
        int version = o["versie"] is JsonValue v && v.TryGetValue(out int n) ? n : 1;

        if (version < 2)
        {
            var layouts = LayoutTemplates.Defaults();
            string active = layouts[0].Name;
            if (o["kolommen"] is JsonArray columns)
            {
                var weights = columns.Select(c => c?.GetValue<double>() ?? 1).ToArray();
                var match = layouts.FirstOrDefault(l => SameColumns(l, weights));
                if (match is not null) active = match.Name;
                else
                {
                    var own = ZoneLayout.Create(Text.Get("Layout.Mine"), weights.All(w => w > 0) ? LayoutTemplates.Columns(weights) : [FreeZone.Of(0, 0, 1, 1)]);
                    layouts.Add(own);
                    active = own.Name;
                }
                o.Remove("kolommen");
            }
            if (!o.ContainsKey("indelingen"))
            {
                o["indelingen"] = JsonSerializer.SerializeToNode(layouts, Options);
                o["actieveIndeling"] = active;
            }
            if (o["toetsenbord"] is JsonValue kb && kb.TryGetValue(out bool on))
                o["toetsenbord"] = new JsonObject { ["pijlen"] = on, ["verticaal"] = on, ["indelingWisselen"] = on };
        }
        else if (version < 3)
        {
            if (o["indelingen"] is JsonArray list)
                foreach (var layout in list.OfType<JsonObject>())
                    if (layout["vakken"] is JsonObject tree)
                    {
                        var zones = new JsonArray();
                        TreeToZones(tree, 0, 0, 1, 1, zones);
                        layout["vakken"] = zones;
                    }
            // Version 2 taskbars were narrow with titles. They now get the Windows 11 look; the user's own choices
            // (start button, clock) stay. The compact style is one click away.
            if (o["taakbalken"] is JsonObject bars && !bars.ContainsKey("stijl"))
            {
                bars.Remove("hoogte");
                bars.Remove("titels");
            }
        }
        o.Remove("versie");
        ToEnglish(o);
        o["version"] = AppSettings.CurrentVersion;
    }

    static bool IsOld(JsonObject o) => o.Any(p => p.Key == "kolommen" || DutchNames.ContainsKey(p.Key));

    /// <summary>Whether text is settings in a format from before version 4 (Dutch names).</summary>
    public static bool IsOldFormat(string json)
    {
        try { return JsonNode.Parse(json, documentOptions: DocumentOptions) is JsonObject o && IsOld(o); }
        catch (JsonException) { return false; }
    }

    /// <summary>The copy of an older settings file, kept when it is converted to the current format.</summary>
    public const string BackupName = "settings.before-0.2.json";

    /// <summary>The Dutch names of settings up to version 3, with their English names.</summary>
    static readonly Dictionary<string, string> DutchNames = new()
    {
        ["versie"] = "version", ["scherm"] = "monitor", ["apparaat"] = "device", ["breedte"] = "width", ["hoogte"] = "height",
        ["indelingen"] = "layouts", ["actieveIndeling"] = "activeLayout", ["naam"] = "name", ["vakken"] = "zones",
        ["taakbalk"] = "taskbar", ["windowsTaakbalk"] = "windowsTaskbar", ["tussenruimte"] = "gap", ["randruimte"] = "margin",
        ["scheidingslijn"] = "divider", ["aan"] = "enabled", ["dikte"] = "thickness", ["kleur"] = "color", ["dekking"] = "opacity",
        ["verbergBijVolledigScherm"] = "hideForFullScreen", ["taakbalken"] = "taskbars", ["stijl"] = "style",
        ["uitlijning"] = "alignment", ["titels"] = "titles", ["startknop"] = "startButton", ["zoeken"] = "search",
        ["zoekvak"] = "searchBox", ["taakweergave"] = "taskView", ["vastgemaakteApps"] = "pinnedApps",
        ["systeemPictogrammen"] = "systemIcons", ["klok"] = "clock", ["datum"] = "date", ["bureaubladKnop"] = "showDesktop",
        ["voorbeeldBijAanwijzen"] = "hoverPreviews", ["doorschijnend"] = "translucent", ["toetsenbord"] = "keyboard",
        ["pijlen"] = "arrows", ["verticaal"] = "vertical", ["indelingWisselen"] = "switchLayouts",
        ["nieuweVenstersInZoneVanMuis"] = "newWindowsInMouseZone", ["wegslepenKrimptTerug"] = "dragAwayRestores",
        ["animatieOnderdrukken"] = "suppressAnimation", ["uitzonderingen"] = "exceptions",
        ["eersteStartAfgerond"] = "firstRunCompleted", ["taal"] = "language", ["alsAdministrator"] = "runAsAdministrator",
    };

    /// <summary>The Dutch values of settings up to version 3, per (English) setting name.</summary>
    static readonly Dictionary<string, Dictionary<string, string>> DutchValues = new()
    {
        ["language"] = new() { ["automatisch"] = AppSettings.LanguageAuto },
        ["alignment"] = new() { ["midden"] = TaskbarSettings.AlignCenter, ["links"] = TaskbarSettings.AlignLeft },
        ["windowsTaskbar"] = new()
        {
            ["normaal"] = ZoneLayout.TaskbarNormal, ["automatischVerbergen"] = ZoneLayout.TaskbarAutoHide,
            ["verbergen"] = ZoneLayout.TaskbarHidden,
        },
        ["taskbar"] = new() { ["onder"] = FreeZone.TaskbarBottom, ["boven"] = FreeZone.TaskbarTop },
    };

    /// <summary>Renames Dutch names and values to English, everywhere in the tree, keeping the order.</summary>
    static void ToEnglish(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array) ToEnglish(item);
            return;
        }
        if (node is not JsonObject o) return;
        var properties = o.ToList();
        o.Clear();
        foreach (var (key, value) in properties)
        {
            string name = DutchNames.TryGetValue(key, out var english) ? english : key;
            if (o.ContainsKey(name)) continue;
            if (value is JsonValue v && v.TryGetValue(out string? text) && DutchValues.TryGetValue(name, out var values)
                && values.TryGetValue(text, out var englishValue))
                o[name] = englishValue;
            else
            {
                ToEnglish(value);
                o[name] = value;
            }
        }
    }

    static void TreeToZones(JsonObject node, double x, double y, double w, double h, JsonArray output)
    {
        if (node["delen"] is not JsonArray parts || parts.Count == 0)
        {
            var zone = new JsonObject { ["x"] = FreeZone.Round(x), ["y"] = FreeZone.Round(y), ["breedte"] = FreeZone.Round(w), ["hoogte"] = FreeZone.Round(h) };
            if (node["taakbalk"] is JsonValue t) zone["taakbalk"] = t.GetValue<string>();
            output.Add(zone);
            return;
        }
        bool columns = node["splitsing"] is not JsonValue sv || sv.GetValue<string>() != "rijen";
        var weights = parts.Select(p => p is JsonObject po && po["deel"] is JsonValue d ? d.GetValue<double>() : 1).ToList();
        double total = weights.Sum(), acc = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            double a = total > 0 ? acc / total : 0, b = total > 0 ? (acc + weights[i]) / total : 0;
            acc += weights[i];
            if (parts[i] is not JsonObject part) continue;
            if (columns) TreeToZones(part, x + a * w, y, (b - a) * w, h, output);
            else TreeToZones(part, x, y + a * h, w, (b - a) * h, output);
        }
    }

    static bool SameColumns(ZoneLayout layout, double[] weights)
    {
        var expected = weights.All(w => w > 0) ? LayoutTemplates.Columns(weights) : [];
        if (expected.Count != layout.Zones.Count) return false;
        for (int i = 0; i < expected.Count; i++)
            if (Math.Abs(expected[i].X - layout.Zones[i].X) > 0.01 || Math.Abs(expected[i].Width - layout.Zones[i].Width) > 0.01) return false;
        return true;
    }

    /// <summary>Tries to read and check text. Gives an understandable message on an error.</summary>
    public static bool TryParse(string json, out AppSettings settings, out string? error)
    {
        settings = new AppSettings();
        try
        {
            settings = Parse(json);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            long? line = (ex as JsonException)?.LineNumber;
            error = (line is long l ? Text.Format("Error.ParseLine", l + 1) : Text.Get("Error.Parse")) + " " + Friendly(ex);
            return false;
        }
        var problems = settings.Validate();
        error = problems.Count > 0 ? string.Join(" ", problems) : null;
        return problems.Count == 0;
    }

    static string Friendly(Exception ex)
    {
        string m = ex.Message;
        var unknown = Regex.Match(m, "property '([^']+)'");
        if (m.Contains("could not be mapped", StringComparison.OrdinalIgnoreCase))
            return Text.Format("Error.Unknown", unknown.Success ? unknown.Groups[1].Value : "?");
        if (m.Contains("could not be converted", StringComparison.OrdinalIgnoreCase) || ex is InvalidOperationException or FormatException)
            return Text.Format("Error.Type", ex is JsonException { Path: { } p } ? p : "?");
        return Text.Get("Error.Json");
    }

    /// <summary>Loads the file. If it doesn't exist, the default settings apply.</summary>
    public AppSettings Load(out string? error)
    {
        error = null;
        if (!File.Exists(FilePath))
        {
            Current = new AppSettings();
            return Current;
        }
        string text = File.ReadAllText(FilePath);
        lastWritten = text;
        if (!TryParse(text, out var s, out error))
        {
            Current = new AppSettings { FirstRunCompleted = true };
            return Current;
        }
        Current = s;
        if (IsOldFormat(text))
        {
            // Write an older file once in the current format, so editing it by hand uses the current names.
            // The original (with any comments in it) is kept next to it.
            try
            {
                string backup = Path.Combine(Directory, BackupName);
                if (!File.Exists(backup)) File.Copy(FilePath, backup);
                Save(s);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return Current;
    }

    public void Save(AppSettings s)
    {
        string json = Serialize(s);
        lock (gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, FilePath, overwrite: true);
            lastWritten = json;
            Current = s;
        }
    }

    public void Watch()
    {
        System.IO.Directory.CreateDirectory(Directory);
        watcher = new FileSystemWatcher(Directory, "settings.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
        };
        FileSystemEventHandler onChange = (_, _) => debounce?.Change(300, Timeout.Infinite);
        watcher.Changed += onChange;
        watcher.Created += onChange;
        watcher.Renamed += (_, _) => debounce?.Change(300, Timeout.Infinite);
        debounce = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        watcher.EnableRaisingEvents = true;
    }

    void Reload()
    {
        string text;
        try { text = File.ReadAllText(FilePath); }
        catch (IOException) { debounce?.Change(300, Timeout.Infinite); return; }
        catch (UnauthorizedAccessException) { return; }

        lock (gate)
        {
            if (text == lastWritten) return; // our own change
            lastWritten = text;
        }
        if (TryParse(text, out var s, out string? error))
        {
            Current = s;
            Changed?.Invoke(s);
        }
        else
        {
            Error?.Invoke(error + " " + Text.Get("Error.KeepPrevious"));
        }
    }

    public void Dispose()
    {
        watcher?.Dispose();
        debounce?.Dispose();
    }
}
