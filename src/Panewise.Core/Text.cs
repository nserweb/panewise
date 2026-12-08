using System.Globalization;

namespace Panewise.Core;

/// <summary>
/// All texts of the app in Dutch and English, looked up by key.
/// If a translation is missing, the Dutch text is used.
/// </summary>
public static partial class Text
{
    public static string Language { get; private set; } = Resolve(null);
    public static bool English => Language == "en";

    /// <summary>"nl", "en" or "auto"/null (the Windows language).</summary>
    public static void SetLanguage(string? choice) => Language = Resolve(choice);

    static string Resolve(string? choice) => choice switch
    {
        "nl" => "nl",
        "en" => "en",
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "nl" ? "nl" : "en",
    };

    public static string Get(string key)
    {
        if (!Table.TryGetValue(key, out var t)) return key;
        return English && t.En is not null ? t.En : t.Nl;
    }

    public static string Format(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    static readonly Dictionary<string, (string Nl, string? En)> Table = new(StringComparer.Ordinal);

    static void Add(string key, string nl, string en) => Table[key] = (nl, en);

    /// <summary>Whether a text with this key exists (for the self-test).</summary>
    public static bool Has(string key) => Table.ContainsKey(key);

    static Text()
    {
        CoreTexts();
        AppTexts();
    }

    static void CoreTexts()
    {
        Add("Layout.Mine", "Mijn indeling", "My layout");
        Add("Layout.New", "Nieuwe indeling", "New layout");

        Add("Template.One", "Eén scherm", "One screen");
        Add("Template.Half", "50/50", "50/50");
        Add("Template.TwoThirds", "2/3 + 1/3", "2/3 + 1/3");
        Add("Template.Three", "Drie kolommen", "Three columns");
        Add("Template.BigTwo", "Groot + twee gestapeld", "Large + two stacked");
        Add("Template.Grid", "Raster 2 × 2", "Grid 2 × 2");
        Add("Template.TopTwo", "Eén boven, twee onder met taakbalk", "One on top, two below with taskbars");

        Add("Error.NoZones", "Indeling \"{0}\" heeft geen vakken.", "Layout \"{0}\" has no zones.");
        Add("Error.WindowsTaskbar", "Indeling \"{0}\": \"windowsTaskbar\" moet \"normal\", \"autoHide\" of \"hidden\" zijn.",
            "Layout \"{0}\": \"windowsTaskbar\" must be \"normal\", \"autoHide\" or \"hidden\".");
        Add("Error.TooManyZones", "Indeling \"{0}\" heeft {1} vakken; het maximum is {2}.", "Layout \"{0}\" has {1} zones; the maximum is {2}.");
        Add("Error.ZoneOutside", "Indeling \"{0}\": een vak valt buiten het scherm of is te klein.", "Layout \"{0}\": a zone is outside the screen or too small.");
        Add("Error.ZoneTaskbar", "Indeling \"{0}\": \"taskbar\" moet \"bottom\" of \"top\" zijn.", "Layout \"{0}\": \"taskbar\" must be \"bottom\" or \"top\".");
        Add("Error.NoLayouts", "Er moet minstens één indeling zijn.", "There must be at least one layout.");
        Add("Error.TooManyLayouts", "Maximaal 50 indelingen.", "No more than 50 layouts.");
        Add("Error.EmptyLayout", "Een indeling is leeg.", "A layout is empty.");
        Add("Error.NoName", "Elke indeling heeft een naam nodig.", "Every layout needs a name.");
        Add("Error.LongName", "De naam \"{0}…\" is te lang (maximaal 40 tekens).", "The name \"{0}…\" is too long (40 characters at most).");
        Add("Error.DoubleName", "Er zijn twee indelingen met de naam \"{0}\".", "There are two layouts named \"{0}\".");
        Add("Error.Range", "\"{0}\" moet tussen {1} en {2} liggen.", "\"{0}\" must be between {1} and {2}.");
        Add("Error.Missing", "\"{0}\" ontbreekt.", "\"{0}\" is missing.");
        Add("Error.Color", "\"divider.color\" moet een kleur zijn zoals \"#5A5A5A\".", "\"divider.color\" must be a colour such as \"#5A5A5A\".");
        Add("Error.TaskbarStyle", "\"taskbars.style\" moet \"windows11\" of \"compact\" zijn.", "\"taskbars.style\" must be \"windows11\" or \"compact\".");
        Add("Error.TaskbarAlign", "\"taskbars.alignment\" moet \"center\" of \"left\" zijn.", "\"taskbars.alignment\" must be \"center\" or \"left\".");
        Add("Error.EmptyExclusion", "\"exceptions\" bevat een lege naam.", "\"exceptions\" contains an empty name.");
        Add("Error.Language", "\"language\" moet \"nl\", \"en\" of \"auto\" zijn.", "\"language\" must be \"nl\", \"en\" or \"auto\".");
        Add("Error.Monitor", "\"monitor.width\" en \"monitor.height\" mogen niet negatief zijn.", "\"monitor.width\" and \"monitor.height\" cannot be negative.");
        Add("Error.Parse", "De instellingen bevatten een fout:", "The settings contain an error:");
        Add("Error.ParseLine", "De instellingen bevatten een fout op regel {0}:", "The settings contain an error on line {0}:");
        Add("Error.Unknown", "onbekende instelling \"{0}\" (controleer de spelling).", "unknown setting \"{0}\" (check the spelling).");
        Add("Error.Type", "een waarde heeft het verkeerde type (bij {0}).", "a value has the wrong type (at {0}).");
        Add("Error.Json", "de tekst is geen geldige JSON.", "the text is not valid JSON.");
        Add("Error.KeepPrevious", "De vorige instellingen blijven actief.", "The previous settings stay active.");

        Add("Status.Paused", "Gepauzeerd", "Paused");
        Add("Status.Active", "{0} op {1} × {2}", "{0} on {1} × {2}");
        Add("Status.Inactive", "Niet actief: {0}", "Not active: {0}");
        Add("Status.NotStarted", "niet gestart", "not started");
        Add("Status.NoMonitor", "het gekozen scherm is niet aangesloten", "the chosen screen is not connected");
    }
}
