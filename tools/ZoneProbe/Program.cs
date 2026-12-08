// ZoneProbe: test and check tool for Panewise.
//
//   ZoneProbe selftest                  Layout maths, settings and screen choice (opens no windows).
//   ZoneProbe probe [--mouse] [app ...] Opens test windows and checks the behaviour with the real engine.
//   ZoneProbe appcheck                  Checks the divider lines of a running Panewise.

using System.Diagnostics;
using System.Text;
using Panewise.Core;
using ZoneProbe;

Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0)
{
    Console.WriteLine("Usage: ZoneProbe selftest | probe [--mouse] [app ...] | appcheck");
    return 2;
}

switch (args[0].ToLowerInvariant())
{
    case "selftest":
    case "zelftest":
        return SelfTest.Run();
    case "probe":
        if (Process.GetProcessesByName("Panewise").Length > 0 || Process.GetProcessesByName("ZoneSpike").Length > 0)
        {
            Console.WriteLine("Quit Panewise or ZoneSpike first: two engines at the same time interfere with each other.");
            return 2;
        }
        return Probe.Run(args.Skip(1).ToList());
    case "appcheck":
        return AppCheck.Run();
    default:
        Console.WriteLine("Unknown command: " + args[0]);
        return 2;
}
