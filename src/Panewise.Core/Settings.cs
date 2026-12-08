using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Panewise.Core;

public sealed class MonitorChoice
{
    [JsonPropertyName("apparaat")] public string Device { get; set; } = "";
    [JsonPropertyName("breedte")] public int Width { get; set; }
    [JsonPropertyName("hoogte")] public int Height { get; set; }
}

public sealed class DividerSettings
{
    [JsonPropertyName("aan")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("dikte")] public int Thickness { get; set; } = 2;
    [JsonPropertyName("kleur")] public string Color { get; set; } = "#5A5A5A";
    [JsonPropertyName("dekking")] public int Opacity { get; set; } = 100;
    [JsonPropertyName("verbergBijVolledigScherm")] public bool HideForFullscreen { get; set; } = true;
}

public sealed class TaskbarSettings
{
    public const string StyleWindows11 = "windows11", StyleCompact = "compact";
    public const string AlignCenter = "midden", AlignLeft = "links";

    /// <summary>"windows11": zoals de taakbalk van Windows 11. "compact": iconen met titels, links uitgelijnd.</summary>
    [JsonPropertyName("stijl")] public string Style { get; set; } = StyleWindows11;
    [JsonPropertyName("hoogte")] public int Height { get; set; } = 48;
    [JsonPropertyName("uitlijning")] public string Alignment { get; set; } = AlignCenter;
    [JsonPropertyName("titels")] public bool ShowTitles { get; set; }
    [JsonPropertyName("startknop")] public bool StartButton { get; set; } = true;
    [JsonPropertyName("zoeken")] public bool Search { get; set; } = true;
    /// <summary>Zoeken als zoekvak met tekst (zoals Windows 11 standaard) of alleen als pictogram.</summary>
    [JsonPropertyName("zoekvak")] public bool SearchBox { get; set; } = true;
    [JsonPropertyName("taakweergave")] public bool TaskView { get; set; } = true;
    [JsonPropertyName("vastgemaakteApps")] public bool PinnedApps { get; set; } = true;
    [JsonPropertyName("systeemPictogrammen")] public bool SystemIcons { get; set; } = true;
    [JsonPropertyName("klok")] public bool Clock { get; set; } = true;
    [JsonPropertyName("datum")] public bool Date { get; set; } = true;
    [JsonPropertyName("bureaubladKnop")] public bool ShowDesktop { get; set; } = true;
    [JsonPropertyName("voorbeeldBijAanwijzen")] public bool Previews { get; set; } = true;
    [JsonPropertyName("doorschijnend")] public bool Translucent { get; set; } = true;

    [JsonIgnore] public bool IsWindows11 => Style != StyleCompact;

    /// <summary>De standaardonderdelen van een stijl, als startpunt om zelf aan te passen.</summary>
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
    /// <summary>Win+← en Win+→ verplaatsen tussen virtuele schermen.</summary>
    [JsonPropertyName("pijlen")] public bool Arrows { get; set; } = true;
    /// <summary>Win+Alt+↑ en Win+Alt+↓ verplaatsen naar het virtuele scherm erboven of eronder.</summary>
    [JsonPropertyName("verticaal")] public bool Vertical { get; set; } = true;
    /// <summary>Win+Ctrl+Alt+1 t/m 9 kiest een indeling.</summary>
    [JsonPropertyName("indelingWisselen")] public bool SwitchLayouts { get; set; } = true;
}

/// <summary>Instellingen zoals ze in settings.json staan. Namen in het Nederlands, omdat de gebruiker het bestand kan lezen.</summary>
public sealed class AppSettings
{
    public const int CurrentVersion = 3;
    public const string LanguageAuto = "automatisch";

    [JsonPropertyName("versie")] public int Version { get; set; } = CurrentVersion;
    [JsonPropertyName("scherm")] public MonitorChoice? Monitor { get; set; }
    [JsonPropertyName("indelingen")] public List<ZoneLayout> Layouts { get; set; } = LayoutTemplates.Defaults();
    [JsonPropertyName("actieveIndeling")] public string ActiveLayout { get; set; } = "50/50";
    [JsonPropertyName("tussenruimte")] public int Gap { get; set; }
    [JsonPropertyName("randruimte")] public int Margin { get; set; }
    [JsonPropertyName("scheidingslijn")] public DividerSettings Divider { get; set; } = new();
    [JsonPropertyName("taakbalken")] public TaskbarSettings Taskbars { get; set; } = new();
    [JsonPropertyName("toetsenbord")] public KeyboardSettings Keyboard { get; set; } = new();
    [JsonPropertyName("nieuweVenstersInZoneVanMuis")] public bool NewWindowsToCursorZone { get; set; } = true;
    [JsonPropertyName("wegslepenKrimptTerug")] public bool DragRestore { get; set; } = true;
    [JsonPropertyName("animatieOnderdrukken")] public bool SuppressAnimation { get; set; } = true;
    /// <summary>Procesnamen (zonder .exe) van apps die gewoon over het hele scherm maximaliseren.</summary>
    [JsonPropertyName("uitzonderingen")] public List<string> Exclusions { get; set; } = [];
    [JsonPropertyName("eersteStartAfgerond")] public bool FirstRunCompleted { get; set; }
    /// <summary>"nl", "en" of "automatisch" (de taal van Windows).</summary>
    [JsonPropertyName("taal")] public string Language { get; set; } = LanguageAuto;
    /// <summary>Als administrator starten, zodat ook vensters van apps met administratorrechten werken.</summary>
    [JsonPropertyName("alsAdministrator")] public bool RunAsAdministrator { get; set; }

    /// <summary>De actieve indeling; bestaat de naam niet (meer), dan de eerste.</summary>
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
        if (Gap < 0 || Gap > 100) errors.Add(Text.Format("Error.Range", "tussenruimte", 0, 100));
        if (Margin < 0 || Margin > 200) errors.Add(Text.Format("Error.Range", "randruimte", 0, 200));
        if (Divider is null) errors.Add(Text.Format("Error.Missing", "scheidingslijn"));
        else
        {
            if (Divider.Thickness < 1 || Divider.Thickness > 20) errors.Add(Text.Format("Error.Range", "scheidingslijn.dikte", 1, 20));
            if (!Geometry.TryParseColor(Divider.Color, out _, out _, out _)) errors.Add(Text.Get("Error.Color"));
            if (Divider.Opacity < 10 || Divider.Opacity > 100) errors.Add(Text.Format("Error.Range", "scheidingslijn.dekking", 10, 100));
        }
        if (Taskbars is null) errors.Add(Text.Format("Error.Missing", "taakbalken"));
        else
        {
            if (Taskbars.Height < 28 || Taskbars.Height > 72) errors.Add(Text.Format("Error.Range", "taakbalken.hoogte", 28, 72));
            if (Taskbars.Style is not (TaskbarSettings.StyleWindows11 or TaskbarSettings.StyleCompact)) errors.Add(Text.Get("Error.TaskbarStyle"));
            if (Taskbars.Alignment is not (TaskbarSettings.AlignCenter or TaskbarSettings.AlignLeft)) errors.Add(Text.Get("Error.TaskbarAlign"));
        }
        if (Keyboard is null) errors.Add(Text.Format("Error.Missing", "toetsenbord"));
        if (Exclusions is null) errors.Add(Text.Format("Error.Missing", "uitzonderingen"));
        else if (Exclusions.Any(string.IsNullOrWhiteSpace)) errors.Add(Text.Get("Error.EmptyExclusion"));
        if (Language is not (LanguageAuto or "nl" or "en")) errors.Add(Text.Get("Error.Language"));
        if (Monitor is not null && (Monitor.Width < 0 || Monitor.Height < 0)) errors.Add(Text.Get("Error.Monitor"));
        return errors;
    }

    public AppSettings Clone() => SettingsStore.Parse(SettingsStore.Serialize(this));
}

/// <summary>Leest, bewaakt en schrijft settings.json.</summary>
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

    /// <summary>Nieuwe, geldige instellingen uit het bestand (na een wijziging door de gebruiker).</summary>
    public event Action<AppSettings>? Changed;
    /// <summary>Het bestand bevat een fout; de laatste goede instellingen blijven actief.</summary>
    public event Action<string>? Error;

    public SettingsStore(string? directory = null)
    {
        Directory = directory ?? DefaultDirectory();
        FilePath = Path.Combine(Directory, "settings.json");
    }

    /// <summary>
    /// %AppData%\Panewise. Instellingen van de versie die nog "Monitor Optimizer" heette, worden één keer overgenomen.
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

    /// <summary>Leest instellingen, ook uit een ouder formaat. Gooit een JsonException bij een fout.</summary>
    public static AppSettings Parse(string json)
    {
        var node = JsonNode.Parse(json, documentOptions: DocumentOptions) as JsonObject
            ?? throw new JsonException("Het bestand bevat geen instellingen.");
        Migrate(node);
        return node.Deserialize<AppSettings>(Options) ?? throw new JsonException("Het bestand is leeg.");
    }

    /// <summary>
    /// Zet oudere instellingen om. Versie 1: alleen kolommen. Versie 2: indelingen als boom van splitsingen.
    /// Versie 3: indelingen als vrije vakken.
    /// </summary>
    static void Migrate(JsonObject o)
    {
        int version = o["versie"] is JsonValue v && v.TryGetValue(out int n) ? n : 1;
        if (version >= AppSettings.CurrentVersion) return;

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
        else
        {
            if (o["indelingen"] is JsonArray list)
                foreach (var layout in list.OfType<JsonObject>())
                    if (layout["vakken"] is JsonObject tree)
                    {
                        var zones = new JsonArray();
                        TreeToZones(tree, 0, 0, 1, 1, zones);
                        layout["vakken"] = zones;
                    }
            // De taakbalken van versie 2 waren smal met titels. Ze krijgen nu het uiterlijk van Windows 11; de eigen
            // keuzes (startknop, klok) blijven. De compacte stijl is met één klik terug te kiezen.
            if (o["taakbalken"] is JsonObject bars && !bars.ContainsKey("stijl"))
            {
                bars.Remove("hoogte");
                bars.Remove("titels");
            }
        }
        o["versie"] = AppSettings.CurrentVersion;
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

    /// <summary>Probeert tekst te lezen en te controleren. Geeft bij een fout een begrijpelijke melding.</summary>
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

    /// <summary>Laadt het bestand. Bestaat het niet, dan gelden de standaardinstellingen.</summary>
    public AppSettings Load(out string? error)
    {
        error = null;
        if (!File.Exists(FilePath))
        {
            Current = new AppSettings();
            return Current;
        }
        string text = File.ReadAllText(FilePath);
        if (TryParse(text, out var s, out error)) Current = s;
        else Current = new AppSettings { FirstRunCompleted = true };
        lastWritten = text;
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
            if (text == lastWritten) return; // eigen wijziging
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
