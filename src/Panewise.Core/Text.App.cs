namespace Panewise.Core;

public static partial class Text
{
    static void AppTexts()
    {
        // Navigatie en algemeen
        Add("Nav.Layouts", "Indelingen", "Layouts");
        Add("Nav.Monitor", "Scherm", "Screen");
        Add("Nav.Look", "Uiterlijk", "Appearance");
        Add("Nav.Taskbars", "Taakbalken", "Taskbars");
        Add("Nav.Windows", "Vensters", "Windows");
        Add("Nav.Keys", "Sneltoetsen", "Shortcuts");
        Add("Nav.Exclusions", "Uitzonderingen", "Exceptions");
        Add("Nav.General", "Algemeen", "General");
        Add("Settings.NotSaved", "Nog niet opgeslagen", "Not saved yet");
        Add("Settings.KeepPrevious", "De vorige instellingen blijven actief tot dit is opgelost.", "The previous settings stay active until this is fixed.");

        // Indelingen
        Add("Layouts.Intro",
            "Stel je scherm samen uit zoveel virtuele schermen als je wilt. Klik op + om een scherm toe te voegen, sleep het naar zijn plek en trek aan de randen of hoeken om de grootte te veranderen. Wijzigingen werken meteen.",
            "Build your screen from as many virtual screens as you like. Click + to add a screen, drag it into place and pull its edges or corners to resize it. Changes apply right away.");
        Add("Layouts.NamePlaceholder", "Naam van de indeling", "Layout name");
        Add("Layouts.Use", "Gebruiken", "Use");
        Add("Layouts.InUse", "In gebruik", "In use");
        Add("Layouts.Duplicate", "Dupliceren", "Duplicate");
        Add("Layouts.Delete", "Verwijderen", "Delete");
        Add("Layouts.ForThis", "Bij deze indeling", "For this layout");
        Add("Layouts.WindowsTaskbar", "Windows-taakbalk op dit scherm", "Windows taskbar on this screen");
        Add("Layouts.WindowsTaskbarText",
            "Verberg de gewone taakbalk als je eigen taakbalken gebruikt. De indeling gebruikt dan het hele scherm. Bij afsluiten komt de taakbalk altijd terug.",
            "Hide the regular taskbar when you use your own taskbars. The layout then uses the whole screen. The taskbar always comes back when you quit.");
        Add("Layouts.TaskbarShow", "Gewoon tonen", "Show");
        Add("Layouts.TaskbarAutoHide", "Automatisch verbergen", "Hide automatically");
        Add("Layouts.TaskbarHide", "Verbergen", "Hide");
        Add("Layouts.OneZone", "{0} scherm", "{0} screen");
        Add("Layouts.Zones", "{0} schermen", "{0} screens");
        Add("Layouts.InUseTip", "Deze indeling is nu in gebruik", "This layout is in use now");
        Add("Layouts.EditTip", "Klik om te bewerken, dubbelklik om te gebruiken", "Click to edit, double-click to use");
        Add("Layouts.ChipName", "Indeling {0}", "Layout {0}");
        Add("Layouts.NewTip", "Begin met één leeg scherm en deel het zelf in", "Start with one empty screen and divide it yourself");
        Add("Layouts.FromTemplate", "Van sjabloon…", "From template…");
        Add("Layouts.FromTemplateTip", "Begin met een kant-en-klare verdeling", "Start from a ready-made layout");
        Add("Layouts.CopyName", "{0} (kopie)", "{0} (copy)");
        Add("Layouts.NameLength", "Een naam moet 1 tot 40 tekens hebben.", "A name must be 1 to 40 characters.");
        Add("Layouts.NameTaken", "Er is al een indeling met de naam \"{0}\".", "There is already a layout named \"{0}\".");

        // Editor
        Add("Editor.Add", "Scherm toevoegen", "Add screen");
        Add("Editor.AddTip", "Nieuw virtueel scherm (Insert)", "New virtual screen (Insert)");
        Add("Editor.SplitColumns", "Naast elkaar splitsen", "Split side by side");
        Add("Editor.SplitRows", "Onder elkaar splitsen", "Split top and bottom");
        Add("Editor.Remove", "Scherm verwijderen", "Remove screen");
        Add("Editor.Undo", "Ongedaan maken", "Undo");
        Add("Editor.ShowOnScreen", "Laat zien op scherm", "Show on screen");
        Add("Editor.Help",
            "Sleep een scherm om het te verplaatsen en trek aan een rand of hoek om de grootte te veranderen. Randen klikken vast op andere schermen en op 1/2, 1/3 en 1/4; houd Alt ingedrukt om vrij te slepen. Een rand neemt het scherm ernaast mee; met Shift beweegt alleen dit scherm. Dubbelklik op een lege plek voor een nieuw scherm. Toetsen: pijltjes verplaatsen (Ctrl: per pixel), Shift+pijltjes veranderen de grootte, Delete verwijdert, Ctrl+Z maakt ongedaan, Page Up/Down kiest een ander scherm.",
            "Drag a screen to move it and pull an edge or corner to resize it. Edges snap to other screens and to 1/2, 1/3 and 1/4; hold Alt to drag freely. An edge takes the neighbouring screen along; with Shift only this screen moves. Double-click an empty spot for a new screen. Keys: arrows move (Ctrl: by one pixel), Shift+arrows resize, Delete removes, Ctrl+Z undoes, Page Up/Down selects another screen.");
        Add("Editor.Overlap", "Schermen liggen over elkaar heen ({0}). Vensters in het overlappende stuk komen in het eerste scherm.",
            "Screens overlap ({0}). Windows in the overlapping part go to the first screen.");
        Add("Editor.Empty", "{0}% van het scherm hoort bij geen enkel virtueel scherm. Vensters die daar staan, worden gemaximaliseerd in het dichtstbijzijnde scherm.",
            "{0}% of the screen is not part of any virtual screen. Windows there are maximised in the nearest screen.");
        Add("Editor.ZoneName", "Scherm {0}, {1} bij {2}", "Screen {0}, {1} by {2}");
        Add("Editor.NoTaskbar", "Geen eigen taakbalk", "No own taskbar");
        Add("Editor.TaskbarBottom", "Eigen taakbalk onderin", "Own taskbar at the bottom");
        Add("Editor.TaskbarTop", "Eigen taakbalk bovenin", "Own taskbar at the top");

        // Gekozen scherm
        Add("Zone.Title", "Gekozen scherm", "Selected screen");
        Add("Zone.TitleNumber", "Gekozen scherm: nummer {0}", "Selected screen: number {0}");
        Add("Zone.Position", "Plek en grootte", "Position and size");
        Add("Zone.PositionText", "In pixels, gemeten vanaf de linkerbovenhoek. Druk op Enter om toe te passen.", "In pixels, measured from the top left corner. Press Enter to apply.");
        Add("Zone.Left", "Links", "Left");
        Add("Zone.Top", "Boven", "Top");
        Add("Zone.Width", "Breedte", "Width");
        Add("Zone.Height", "Hoogte", "Height");
        Add("Zone.Taskbar", "Eigen taakbalk", "Own taskbar");
        Add("Zone.TaskbarText", "Een taakbalk met alleen de vensters van dit virtuele scherm. Hoe hij eruitziet, stel je in bij Taakbalken.",
            "A taskbar with only the windows of this virtual screen. Choose how it looks under Taskbars.");
        Add("Zone.TaskbarNone", "Geen", "None");
        Add("Zone.TaskbarBottom", "Onderin", "At the bottom");
        Add("Zone.TaskbarTop", "Bovenin", "At the top");

        // Scherm
        Add("Monitor.Intro",
            "Welk scherm wordt verdeeld? Andere schermen blijven gewoon zoals ze zijn. Is het gekozen scherm niet aangesloten, dan doet Panewise niets tot het terug is.",
            "Which screen is divided? Other screens stay as they are. If the chosen screen is not connected, Panewise does nothing until it is back.");
        Add("Monitor.Missing", "Het gekozen scherm ({0} × {1}) is nu niet aangesloten.", "The chosen screen ({0} × {1}) is not connected right now.");

        // Uiterlijk
        Add("Look.Intro", "Een dunne lijn tussen de virtuele schermen laat het lijken alsof er echte monitoren naast elkaar staan.",
            "A thin line between the virtual screens makes it look like real monitors side by side.");
        Add("Look.Divider", "Scheidingslijn", "Divider line");
        Add("Look.ShowDivider", "Scheidingslijn tonen", "Show divider line");
        Add("Look.ShowDividerText", "Klikken gaan er gewoon doorheen.", "Clicks go straight through it.");
        Add("Look.Thickness", "Dikte", "Thickness");
        Add("Look.Color", "Kleur", "Colour");
        Add("Look.Opacity", "Dekking", "Opacity");
        Add("Look.Swatch", "Kleur {0}", "Colour {0}");
        Add("Look.HideFullscreen", "Verbergen bij volledig scherm", "Hide for full screen");
        Add("Look.HideFullscreenText", "Bij een film, presentatie of game over het hele scherm verdwijnen lijn en eigen taakbalken.",
            "During a film, presentation or game across the whole screen, the line and own taskbars disappear.");
        Add("Look.Space", "Ruimte", "Spacing");
        Add("Look.Gap", "Ruimte tussen de schermen", "Space between screens");
        Add("Look.GapText", "Een rand tussen gemaximaliseerde vensters, zoals de rand van een monitor.", "A border between maximised windows, like the bezel of a monitor.");
        Add("Look.Margin", "Ruimte langs de rand", "Space along the edge");
        Add("Look.MarginText", "Afstand tussen de schermen en de rand van het echte scherm.", "Distance between the screens and the edge of the real screen.");

        // Taakbalken
        Add("Bars.Intro",
            "Elk virtueel scherm kan een eigen taakbalk krijgen, met alleen de vensters die daar staan. Kies een stijl en zet daarna elk onderdeel aan of uit. Welke schermen een taakbalk hebben, kies je per indeling.",
            "Every virtual screen can have its own taskbar, with only the windows that are on it. Pick a style, then switch each part on or off. Which screens have a taskbar is chosen per layout.");
        Add("Bars.Preview", "Voorbeeld", "Preview");
        Add("Bars.Style", "Stijl", "Style");
        Add("Bars.StyleText", "Een stijl kiezen zet de onderdelen hieronder op de standaard van die stijl. Daarna kun je alles zelf aanpassen.",
            "Choosing a style sets the parts below to that style's defaults. After that you can change everything yourself.");
        Add("Bars.StyleWin11", "Windows 11", "Windows 11");
        Add("Bars.StyleWin11Text", "Zoals de echte taakbalk: in het midden, met vastgemaakte apps, voorbeelden en systeempictogrammen.",
            "Like the real taskbar: centred, with pinned apps, previews and system icons.");
        Add("Bars.StyleCompact", "Compact", "Compact");
        Add("Bars.StyleCompactText", "Smal en links, met de titel van elk venster.", "Slim and left-aligned, with the title of every window.");
        Add("Bars.Parts", "Onderdelen", "Parts");
        Add("Bars.Start", "Startknop", "Start button");
        Add("Bars.StartText", "Opent het Startmenu, ook als de Windows-taakbalk verborgen is.", "Opens the Start menu, even when the Windows taskbar is hidden.");
        Add("Bars.Search", "Zoeken", "Search");
        Add("Bars.SearchText", "Opent Windows Zoeken (Win+S).", "Opens Windows Search (Win+S).");
        Add("Bars.SearchBox", "Zoekvak", "Search box");
        Add("Bars.SearchIcon", "Alleen pictogram", "Icon only");
        Add("Bars.SearchKind", "Weergave van Zoeken", "Search display");
        Add("Bars.TaskView", "Taakweergave", "Task view");
        Add("Bars.TaskViewText", "Alle vensters en bureaubladen (Win+Tab).", "All windows and desktops (Win+Tab).");
        Add("Bars.Pinned", "Vastgemaakte apps", "Pinned apps");
        Add("Bars.PinnedText", "Dezelfde apps als op je Windows-taakbalk, in dezelfde volgorde. Klik om te starten.",
            "The same apps as on your Windows taskbar, in the same order. Click to start.");
        Add("Bars.Titles", "Titels tonen", "Show titles");
        Add("Bars.TitlesText", "Een knop per venster met de titel erbij, in plaats van één icoon per app.", "One button per window with its title, instead of one icon per app.");
        Add("Bars.Previews", "Voorbeelden bij aanwijzen", "Previews on hover");
        Add("Bars.PreviewsText", "Een live miniatuur van de vensters als je een knop aanwijst.", "A live thumbnail of the windows when you point at a button.");
        Add("Bars.SystemIcons", "Systeempictogrammen", "System icons");
        Add("Bars.SystemIconsText", "Netwerk, volume en batterij. Klik voor de snelle instellingen (Win+A).", "Network, volume and battery. Click for quick settings (Win+A).");
        Add("Bars.Clock", "Klok", "Clock");
        Add("Bars.ClockText", "Klik voor meldingen en de agenda (Win+N).", "Click for notifications and the calendar (Win+N).");
        Add("Bars.Date", "Datum onder de tijd", "Date below the time");
        Add("Bars.Desktop", "Bureaublad tonen", "Show desktop");
        Add("Bars.DesktopText", "Een smalle knop helemaal rechts die de vensters van dit scherm minimaliseert. Nog een keer klikken zet ze terug.",
            "A narrow button at the far right that minimises the windows on this screen. Click again to bring them back.");
        Add("Bars.Look", "Weergave", "Display");
        Add("Bars.Alignment", "Uitlijning", "Alignment");
        Add("Bars.Center", "Midden", "Centre");
        Add("Bars.Left", "Links", "Left");
        Add("Bars.Height", "Hoogte", "Height");
        Add("Bars.Translucent", "Doorschijnend", "Translucent");
        Add("Bars.TranslucentText", "Wazig doorschijnende achtergrond, zoals in Windows 11.", "Blurred translucent background, as in Windows 11.");
        Add("Bars.Where", "Waar", "Where");
        Add("Bars.InLayout", "Eigen taakbalken in de actieve indeling", "Own taskbars in the active layout");
        Add("Bars.ToLayouts", "Naar Indelingen", "Go to Layouts");
        Add("Bars.Summary", "In \"{0}\" hebben {1} van de {2} schermen een eigen taakbalk. De Windows-taakbalk {3}.",
            "In \"{0}\", {1} of the {2} screens have their own taskbar. The Windows taskbar {3}.");
        Add("Bars.WinAutoHide", "wordt automatisch verborgen", "hides automatically");
        Add("Bars.WinHidden", "is verborgen", "is hidden");
        Add("Bars.WinVisible", "blijft zichtbaar", "stays visible");

        // Vensters
        Add("Windows.Intro", "Hoe vensters zich gedragen op het verdeelde scherm. Maximaliseren vult altijd alleen het eigen virtuele scherm, bij elke app.",
            "How windows behave on the divided screen. Maximising always fills only the window's own virtual screen, in every app.");
        Add("Windows.AtCursor", "Nieuwe vensters openen bij de muis", "Open new windows at the mouse");
        Add("Windows.AtCursorText", "Een nieuw venster komt in het virtuele scherm waar de muis staat.", "A new window appears in the virtual screen where the mouse is.");
        Add("Windows.DragRestore", "Wegslepen maakt het venster weer klein", "Dragging away restores the window");
        Add("Windows.DragRestoreText", "Net als bij een echte monitor krijgt een gemaximaliseerd venster bij wegslepen zijn oude grootte terug.",
            "Just like on a real monitor, a maximised window gets its old size back when you drag it away.");
        Add("Windows.Flicker", "Flitsen beperken", "Reduce flicker");
        Add("Windows.FlickerText", "Schakelt de animatie van Windows kort uit tijdens het maximaliseren, zodat het venster minder zichtbaar verspringt.",
            "Briefly turns off the Windows animation while maximising, so the window jumps less visibly.");
        Add("Windows.Admin", "Ook apps met beheerdersrechten", "Also apps with administrator rights");
        Add("Windows.AdminText",
            "Apps die als administrator draaien, zoals Taakbeheer, mag alleen een programma met dezelfde rechten verplaatsen. Zet dit aan om Panewise met beheerdersrechten te starten; Windows vraagt dan één keer om toestemming.",
            "Apps running as administrator, such as Task Manager, can only be moved by a program with the same rights. Turn this on to run Panewise with administrator rights; Windows asks for permission once.");
        Add("Windows.AdminOn", "Panewise draait nu met beheerdersrechten en verdeelt ook apps zoals Taakbeheer.",
            "Panewise now runs with administrator rights and also handles apps such as Task Manager.");
        Add("Windows.Pause", "Pauzeren", "Pause");
        Add("Windows.PauseText", "Tijdelijk alles uit: vensters maximaliseren weer over het hele scherm. Na herstarten staat het weer aan.",
            "Temporarily turn everything off: windows maximise across the whole screen again. It is back on after a restart.");

        // Sneltoetsen
        Add("Keys.Intro", "De Windows-toetsen werken met de virtuele schermen alsof het echte monitoren zijn. Zet een groep uit als je liever het gewone gedrag van Windows houdt.",
            "The Windows keys work with the virtual screens as if they were real monitors. Turn a group off if you prefer the regular Windows behaviour.");
        Add("Keys.Arrows", "Win + ← / →", "Win + ← / →");
        Add("Keys.ArrowsText", "Venster naar het virtuele scherm links of rechts; aan de rand door naar een ander scherm.",
            "Move a window to the virtual screen on the left or right; at the edge on to another screen.");
        Add("Keys.Vertical", "Win + Alt + ↑ / ↓", "Win + Alt + ↑ / ↓");
        Add("Keys.VerticalText", "Venster naar het virtuele scherm erboven of eronder.", "Move a window to the virtual screen above or below.");
        Add("Keys.Layouts", "Win + Ctrl + Alt + 1 t/m 9", "Win + Ctrl + Alt + 1 to 9");
        Add("Keys.LayoutsText", "Kiest direct een indeling: {0}.", "Switches to a layout right away: {0}.");
        Add("Keys.Always", "Altijd actief", "Always active");
        Add("Keys.WinUp", "Win + ↑", "Win + ↑");
        Add("Keys.WinUpText", "Maximaliseren in het eigen virtuele scherm", "Maximise in the window's own virtual screen");
        Add("Keys.WinDown", "Win + ↓", "Win + ↓");
        Add("Keys.WinDownText", "Terugzetten naar de oude grootte (niet minimaliseren)", "Restore to the old size (not minimise)");
        Add("Keys.DoubleClick", "Dubbelklik op de titelbalk", "Double-click the title bar");
        Add("Keys.DoubleClickText", "Maximaliseren of terugzetten", "Maximise or restore");
        Add("Keys.DragTop", "Naar de bovenrand slepen", "Drag to the top edge");
        Add("Keys.DragTopText", "Maximaliseren in het scherm onder de muis", "Maximise in the screen under the mouse");
        Add("Keys.DragAway", "Gemaximaliseerd venster wegslepen", "Drag a maximised window away");
        Add("Keys.DragAwayText", "Oude grootte terug, zoals bij een echte monitor", "Old size back, as on a real monitor");

        // Uitzonderingen
        Add("Apps.Intro",
            "Apps op deze lijst laat Panewise met rust: ze maximaliseren gewoon over het hele scherm en worden niet verplaatst. Handig voor bijvoorbeeld een videospeler of een tekenprogramma.",
            "Panewise leaves the apps on this list alone: they maximise across the whole screen and are not moved. Useful for a video player or a drawing program, for example.");
        Add("Apps.Hint", "Kies een geopende app of typ een naam, bijvoorbeeld vlc", "Pick an open app or type a name, for example vlc");
        Add("Apps.Add", "Toevoegen", "Add");
        Add("Apps.None", "Nog geen uitzonderingen.", "No exceptions yet.");
        Add("Apps.RemoveName", "{0} verwijderen", "Remove {0}");

        // Algemeen
        Add("General.Intro", "Taal, opstarten, bestanden en herstellen.", "Language, startup, files and reset.");
        Add("General.LanguageText", "De taal van Panewise. Automatisch volgt de taal van Windows.", "The language of Panewise. Automatic follows the Windows language.");
        Add("General.LanguageAuto", "Automatisch (taal van Windows)", "Automatic (Windows language)");
        Add("General.Autostart", "Starten met Windows", "Start with Windows");
        Add("General.AutostartText", "Panewise start vanzelf als je inlogt.", "Panewise starts by itself when you sign in.");
        Add("General.Wizard", "Welkomstwizard", "Welcome wizard");
        Add("General.WizardText", "Scherm en indeling opnieuw kiezen in drie stappen.", "Choose the screen and layout again in three steps.");
        Add("General.Open", "Openen", "Open");
        Add("General.File", "Instellingenbestand", "Settings file");
        Add("General.FileText", "Alles staat ook in een tekstbestand. Wijzigingen daarin werken direct.", "Everything is also in a text file. Changes to it apply right away.");
        Add("General.Log", "Logboek", "Log");
        Add("General.LogText", "Handig bij problemen. Bevat geen venstertitels.", "Useful when something goes wrong. Contains no window titles.");
        Add("General.OpenFolder", "Map openen", "Open folder");
        Add("General.Reset", "Standaardinstellingen", "Default settings");
        Add("General.ResetText", "Zet alles terug zoals na installatie. Je eigen indelingen verdwijnen dan.", "Puts everything back as after installation. Your own layouts are removed.");
        Add("General.ResetButton", "Herstellen", "Reset");
        Add("General.ResetConfirm", "Zeker weten? Klik nog eens", "Are you sure? Click again");
        Add("General.Version", "Panewise {0} · instellingen in {1}", "Panewise {0} · settings in {1}");

        // Wizard
        Add("Setup.Title", "Panewise instellen", "Set up Panewise");
        Add("Setup.Step1", "Stap 1 van 3", "Step 1 of 3");
        Add("Setup.Step2", "Stap 2 van 3", "Step 2 of 3");
        Add("Setup.Step3", "Stap 3 van 3", "Step 3 of 3");
        Add("Setup.WhichMonitor", "Welk scherm wil je verdelen?", "Which screen do you want to divide?");
        Add("Setup.WhichMonitorText", "Kies je grote scherm. Dit scherm wordt verdeeld in virtuele schermen; andere schermen blijven gewoon zoals ze zijn.",
            "Pick your large screen. It is divided into virtual screens; other screens stay as they are.");
        Add("Setup.ChooseLayout", "Kies een indeling", "Choose a layout");
        Add("Setup.ChooseLayoutText", "Elk vak gedraagt zich als een eigen scherm. In de instellingen kun je later zoveel schermen maken als je wilt, met eigen taakbalken.",
            "Each part behaves as a screen of its own. Later, in the settings, you can create as many screens as you like, with their own taskbars.");
        Add("Setup.Ready", "Klaar om te gebruiken", "Ready to use");
        Add("Setup.Maximize", "Maximaliseren", "Maximise");
        Add("Setup.MaximizeText", "Maximaliseerknop, dubbelklik op de titelbalk of Win+↑. Het venster vult alleen zijn eigen virtuele scherm.",
            "The maximise button, a double-click on the title bar or Win+↑. The window fills only its own virtual screen.");
        Add("Setup.Restore", "Terugzetten", "Restore");
        Add("Setup.RestoreText", "Nog een keer maximaliseren, Win+↓, of het venster wegslepen. Het krijgt dan zijn oude grootte terug.",
            "Maximise again, press Win+↓ or drag the window away. It then gets its old size back.");
        Add("Setup.Move", "Verplaatsen", "Move");
        Add("Setup.MoveText", "Win+← en Win+→ verplaatsen een venster naar het virtuele scherm ernaast, en aan de rand door naar een ander scherm.",
            "Win+← and Win+→ move a window to the next virtual screen, and at the edge on to another screen.");
        Add("Setup.Customize", "Aanpassen", "Customise");
        Add("Setup.CustomizeText", "Dubbelklik op het icoon rechtsonder bij de klok. Daar stel je alles in: eigen indelingen, taakbalken per scherm, sneltoetsen en meer.",
            "Double-click the icon at the bottom right near the clock. That is where you set everything: your own layouts, taskbars per screen, shortcuts and more.");
        Add("Setup.Back", "Vorige", "Back");
        Add("Setup.Next", "Volgende", "Next");
        Add("Setup.Done", "Klaar", "Done");
        Add("Setup.MonitorName", "Scherm van {0} bij {1}", "Screen of {0} by {1}");
        Add("Setup.Monitor", "Scherm {0} × {1}", "Screen {0} × {1}");
        Add("Setup.Primary", "hoofdscherm", "main screen");
        Add("Setup.Largest", "grootste scherm", "largest screen");
        Add("Setup.Custom", "Zelf samenstellen…", "Build my own…");
        Add("Setup.CustomName", "Zelf een indeling samenstellen", "Build a layout yourself");
        Add("Setup.SummaryCustom", "Na Klaar openen de instellingen, waar je je eigen indeling voor het scherm van {0} × {1} samenstelt. Zo werkt het:",
            "After Done, the settings open so you can build your own layout for the {0} × {1} screen. This is how it works:");
        Add("Setup.Summary", "Je scherm van {0} × {1} wordt verdeeld als {2}. Zo werkt het:", "Your {0} × {1} screen is divided as {2}. This is how it works:");

        // Systeemvak
        Add("Tray.Settings", "Instellingen…", "Settings…");
        Add("Tray.Layout", "Indeling", "Layout");
        Add("Tray.Divider", "Scheidingslijn tonen", "Show divider line");
        Add("Tray.Pause", "Pauzeren", "Pause");
        Add("Tray.Wizard", "Wizard opnieuw doorlopen…", "Run the wizard again…");
        Add("Tray.Autostart", "Starten met Windows", "Start with Windows");
        Add("Tray.Exit", "Afsluiten", "Quit");
        Add("Tray.EditLayouts", "Indelingen bewerken…", "Edit layouts…");

        // Meldingen van de app
        Add("App.AlreadyRunning", "Panewise draait al. Je vindt het icoon in het systeemvak, rechtsonder bij de klok.",
            "Panewise is already running. You will find its icon in the notification area, at the bottom right near the clock.");
        Add("App.ElevatedSkipped", "{0} draait met beheerdersrechten en kan daarom niet worden verdeeld. Zet in Instellingen > Vensters \"Ook apps met beheerdersrechten\" aan.",
            "{0} runs with administrator rights and cannot be moved. Turn on \"Also apps with administrator rights\" under Settings > Windows.");
        Add("App.DefaultsUsed", "De standaardinstellingen worden gebruikt.", "The default settings are used.");
        Add("App.FirstRunDefault", "Panewise gebruikt nu 50/50 op je grootste scherm. Dubbelklik op dit icoon om alles in te stellen.",
            "Panewise now uses 50/50 on your largest screen. Double-click this icon to set everything up.");
        Add("App.AutostartFailed", "Starten met Windows kon niet worden ingesteld: {0}", "Start with Windows could not be set: {0}");

        // Eigen taakbalk
        Add("Bar.Start", "Start", "Start");
        Add("Bar.Search", "Zoeken", "Search");
        Add("Bar.TaskView", "Taakweergave", "Task view");
        Add("Bar.QuickSettings", "Snelle instellingen", "Quick settings");
        Add("Bar.Clock", "Klok en meldingen", "Clock and notifications");
        Add("Bar.ShowDesktop", "Bureaublad weergeven", "Show desktop");
        Add("Bar.TaskManager", "Taakbeheer", "Task Manager");
        Add("Bar.Settings", "Taakbalkinstellingen", "Taskbar settings");
        Add("Bar.CloseWindow", "Venster sluiten", "Close window");
        Add("Bar.CloseAll", "Alle vensters sluiten", "Close all windows");
        Add("Bar.Wifi", "Wifi: verbonden", "Wi-Fi: connected");
        Add("Bar.Ethernet", "Netwerk: verbonden", "Network: connected");
        Add("Bar.NoNetwork", "Geen netwerkverbinding", "No network connection");
        Add("Bar.Volume", "Volume: {0}%", "Volume: {0}%");
        Add("Bar.Muted", "Geluid uit ({0}%)", "Sound off ({0}%)");
        Add("Bar.NoSound", "Geen geluidsapparaat", "No audio device");
        Add("Bar.Battery", "Batterij: {0}%", "Battery: {0}%");
        Add("Bar.BatteryCharging", "Batterij: {0}% (wordt opgeladen)", "Battery: {0}% (charging)");

        // Installeren en verwijderen
        Add("Install.Title", "Panewise installeren", "Install Panewise");
        Add("Install.Tagline", "Eén scherm. Zoveel monitoren als je wilt.", "One screen. As many monitors as you want.");
        Add("Install.Intro", "Panewise verdeelt je grote scherm in virtuele monitoren. Vensters maximaliseren in hun eigen deel, met een eigen taakbalk zoals in Windows 11.",
            "Panewise splits your big screen into virtual monitors. Windows maximize inside their own part, each with its own Windows 11 style taskbar.");
        Add("Install.Version", "Versie {0}", "Version {0}");
        Add("Install.Options", "Opties", "Options");
        Add("Install.Autostart", "Starten wanneer ik me aanmeld", "Start when I sign in");
        Add("Install.Desktop", "Snelkoppeling op het bureaublad", "Create a desktop shortcut");
        Add("Install.Location", "Wordt geïnstalleerd in {0}. Er zijn geen beheerdersrechten nodig.", "Installs to {0}. No administrator rights needed.");
        Add("Install.Existing", "Versie {0} is al geïnstalleerd en wordt bijgewerkt. Je instellingen blijven bewaard.", "Version {0} is already installed and will be updated. Your settings are kept.");
        Add("Install.Install", "Installeren", "Install");
        Add("Install.Update", "Bijwerken", "Update");
        Add("Install.Cancel", "Annuleren", "Cancel");
        Add("Install.Busy", "Bezig met installeren…", "Installing…");
        Add("Install.Failed", "Installeren is niet gelukt: {0}", "Installation failed: {0}");
        Add("Install.StillRunning", "Panewise draait nog en kon niet worden gestopt. Sluit het af via het systeemvak en probeer het opnieuw.",
            "Panewise is still running and could not be stopped. Exit it from the system tray and try again.");
        Add("Uninstall.Title", "Panewise verwijderen", "Uninstall Panewise");
        Add("Uninstall.Confirm", "Panewise van deze pc verwijderen?", "Remove Panewise from this PC?");
        Add("Uninstall.Settings", "Ook je instellingen en indelingen verwijderen?\n\nKies Nee om ze te bewaren voor een latere installatie.",
            "Also delete your settings and layouts?\n\nChoose No to keep them for a later installation.");
        Add("Uninstall.Done", "Panewise is verwijderd.", "Panewise has been removed.");
    }
}
