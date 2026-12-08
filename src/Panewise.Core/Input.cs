using System.Runtime.InteropServices;

namespace Panewise.Core;

/// <summary>Toets- en muisinvoer via SendInput.</summary>
public static class Input
{
    /// <summary>Onschuldige, niet-toegewezen toets. Voorkomt dat het Startmenu opent nadat een Win-combinatie is afgevangen.</summary>
    public static void SendDummyKey() => Send([Key(0xE8, false, false), Key(0xE8, true, false)]);

    /// <summary>Eén toets indrukken en loslaten, bijvoorbeeld de Windows-toets voor het Startmenu.</summary>
    public static void SendKey(ushort vk) => Send([Key(vk, false, false), Key(vk, true, false)]);

    /// <summary>Een toetscombinatie, bijvoorbeeld Win+S (0x5B, 0x53): alles indrukken en in omgekeerde volgorde loslaten.</summary>
    public static void SendCombo(params ushort[] keys)
    {
        var list = new List<Native.INPUT>();
        foreach (ushort vk in keys) list.Add(Key(vk, false, vk is >= 0x21 and <= 0x2E));
        for (int i = keys.Length - 1; i >= 0; i--) list.Add(Key(keys[i], true, keys[i] is >= 0x21 and <= 0x2E));
        Send([.. list]);
    }

    public static void SendWinArrow(ushort vk, bool shift = false)
    {
        var list = new List<Native.INPUT> { Key(0x5B, false, false) };
        if (shift) list.Add(Key(0x10, false, false));
        list.Add(Key(vk, false, true));
        list.Add(Key(vk, true, true));
        if (shift) list.Add(Key(0x10, true, false));
        list.Add(Key(0x5B, true, false));
        Send([.. list]);
    }

    public static void MoveMouse(int x, int y)
    {
        int vx = Native.GetSystemMetrics(76), vy = Native.GetSystemMetrics(77);
        int vw = Native.GetSystemMetrics(78), vh = Native.GetSystemMetrics(79);
        var i = new Native.INPUT { type = 0 };
        i.u.mi.dx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1));
        i.u.mi.dy = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
        i.u.mi.dwFlags = 0x0001 | 0x8000 | 0x4000; // MOVE | ABSOLUTE | VIRTUALDESK
        Send([i]);
    }

    public static void LeftButton(bool up)
    {
        var i = new Native.INPUT { type = 0 };
        i.u.mi.dwFlags = up ? 0x0004u : 0x0002u;
        Send([i]);
    }

    static Native.INPUT Key(ushort vk, bool up, bool extended)
    {
        var i = new Native.INPUT { type = 1 };
        i.u.ki.wVk = vk;
        i.u.ki.dwFlags = (up ? 0x0002u : 0u) | (extended ? 0x0001u : 0u);
        return i;
    }

    static void Send(Native.INPUT[] inputs) =>
        Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
}
