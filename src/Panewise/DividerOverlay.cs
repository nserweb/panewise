using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Panewise.Core;

namespace Panewise;

/// <summary>
/// Thin lines between the virtual monitors, like the bezel between two monitors.
/// Simple Win32 windows: always on top, click-through and never focused.
/// </summary>
sealed class DividerOverlay : IDisposable
{
    const string ClassName = "PanewiseDivider";
    const uint WS_POPUP = 0x80000000;
    const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    const int GCLP_HBRBACKGROUND = -10;
    static readonly IntPtr HWND_TOPMOST = new(-1);
    static bool classRegistered;

    readonly List<IntPtr> windows = new();
    IntPtr brush;
    string? color;
    byte alpha = 255;

    static void EnsureClass()
    {
        if (classRegistered) return;
        var wc = new Native.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Native.GetProcAddress(Native.GetModuleHandle("user32.dll"), "DefWindowProcW"),
            hInstance = Native.GetModuleHandle(null),
            lpszClassName = ClassName,
        };
        if (Native.RegisterClassEx(ref wc) == 0)
            throw new InvalidOperationException("The window class for the divider could not be registered.");
        classRegistered = true;
    }

    public void Update(IReadOnlyList<RECT> rects, string hexColor, byte opacity = 255)
    {
        EnsureClass();

        while (windows.Count > rects.Count)
        {
            Native.DestroyWindow(windows[^1]);
            windows.RemoveAt(windows.Count - 1);
        }
        while (windows.Count < rects.Count)
        {
            IntPtr h = Native.CreateWindowEx(WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE,
                ClassName, "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (h == IntPtr.Zero) break;
            Native.SetLayeredWindowAttributes(h, 0, opacity, 2); // LWA_ALPHA
            windows.Add(h);
            color = null; // set the colour on the class again
        }

        if (windows.Count > 0 && hexColor != color && Geometry.TryParseColor(hexColor, out byte r, out byte g, out byte b))
        {
            IntPtr newBrush = Native.CreateSolidBrush((uint)(r | (g << 8) | (b << 16)));
            Native.SetClassLongPtr(windows[0], GCLP_HBRBACKGROUND, newBrush);
            if (brush != IntPtr.Zero) Native.DeleteObject(brush);
            brush = newBrush;
            color = hexColor;
        }

        if (opacity != alpha)
        {
            foreach (var h in windows) Native.SetLayeredWindowAttributes(h, 0, opacity, 2);
            alpha = opacity;
        }

        for (int i = 0; i < windows.Count; i++)
        {
            var rc = rects[i];
            Native.SetWindowPos(windows[i], HWND_TOPMOST, rc.Left, rc.Top, rc.Width, rc.Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Native.InvalidateRect(windows[i], IntPtr.Zero, true);
        }
    }

    public void Dispose()
    {
        foreach (var h in windows) Native.DestroyWindow(h);
        windows.Clear();
        if (brush != IntPtr.Zero) Native.DeleteObject(brush);
        brush = IntPtr.Zero;
    }
}
