// ZoneProbe: test- en controleprogramma voor Panewise.
//
//   ZoneProbe zelftest                 Rekenregels, instellingen en schermkeuze (opent geen vensters).
//   ZoneProbe probe [--muis] [app ...] Opent testvensters en controleert het gedrag met de echte engine.
//   ZoneProbe appcheck                 Controleert de scheidingslijnen van een draaiende Panewise.

using System.Diagnostics;
using System.Text;
using Panewise.Core;
using ZoneProbe;

Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0)
{
    Console.WriteLine("Gebruik: ZoneProbe zelftest | probe [--muis] [app ...] | appcheck");
    return 2;
}

switch (args[0].ToLowerInvariant())
{
    case "zelftest":
        return SelfTest.Run();
    case "probe":
        if (Process.GetProcessesByName("Panewise").Length > 0 || Process.GetProcessesByName("ZoneSpike").Length > 0)
        {
            Console.WriteLine("Sluit eerst Panewise of ZoneSpike: twee engines tegelijk beïnvloeden elkaar.");
            return 2;
        }
        return Probe.Run(args.Skip(1).ToList());
    case "appcheck":
        return AppCheck.Run();
    default:
        Console.WriteLine("Onbekende opdracht: " + args[0]);
        return 2;
}
