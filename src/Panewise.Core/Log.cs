using System.Text;

namespace Panewise.Core;

/// <summary>Eenvoudig logboek. Schrijft geen venstertitels of andere inhoud van vensters.</summary>
public static class Log
{
    static readonly object Gate = new();
    static string? path;
    public static string? Directory { get; private set; }
    public static bool ToConsole { get; set; }

    public static void Init(string directory, string prefix, int keepDays = 7)
    {
        Directory = directory;
        System.IO.Directory.CreateDirectory(directory);
        path = Path.Combine(directory, $"{prefix}-{DateTime.Now:yyyyMMdd}.log");
        try
        {
            foreach (var f in new DirectoryInfo(directory).GetFiles("*.log"))
                if (f.LastWriteTime < DateTime.Now.AddDays(-keepDays)) f.Delete();
        }
        catch { /* opruimen is niet belangrijk genoeg om te falen */ }
    }

    public static void Write(string message)
    {
        string line = $"{DateTime.Now:HH:mm:ss.fff}  {message}";
        lock (Gate)
        {
            if (ToConsole) Console.WriteLine(line);
            if (path is null) return;
            try { File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false)); }
            catch { /* logboek mag de app nooit laten vastlopen */ }
        }
    }
}
