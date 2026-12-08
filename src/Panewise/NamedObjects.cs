using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Panewise;

/// <summary>
/// Benoemde mutex en events die werken tussen een gewoon exemplaar en een exemplaar met beheerdersrechten.
/// Standaard kan een gewoon programma niets met objecten van een programma met beheerdersrechten; deze krijgen
/// daarom een beveiliging die iedereen in dezelfde sessie toelaat.
/// </summary>
static class NamedObjects
{
    const string Sddl = "D:(A;;GA;;;WD)(A;;GA;;;SY)(A;;GA;;;BA)S:(ML;;NW;;;LW)";
    const int ERROR_ALREADY_EXISTS = 183;
    const uint SYNCHRONIZE = 0x00100000, EVENT_MODIFY_STATE = 0x0002;

    /// <summary>Maakt of opent de mutex en probeert hem meteen te bezitten. Null als hij niet te openen is.</summary>
    public static Mutex? Mutex(string name, out bool owned)
    {
        owned = false;
        IntPtr handle = WithAttributes(sa => CreateMutexW(sa, true, name), out int error);
        if (handle == IntPtr.Zero) return null;
        owned = error != ERROR_ALREADY_EXISTS;
        var mutex = new Mutex(false);
        mutex.SafeWaitHandle.Dispose();
        mutex.SafeWaitHandle = new SafeWaitHandle(handle, true);
        return mutex;
    }

    /// <summary>Maakt of opent een event. existed: hij bestond al (er luistert dus een ander exemplaar).</summary>
    public static EventWaitHandle? Event(string name, bool manualReset, out bool existed)
    {
        existed = false;
        IntPtr handle = WithAttributes(sa => CreateEventW(sa, manualReset, false, name), out int error);
        if (handle == IntPtr.Zero)
        {
            // Bestaat al met strengere beveiliging (oudere versie): alleen openen om te signaleren.
            handle = OpenEventW(SYNCHRONIZE | EVENT_MODIFY_STATE, false, name);
            if (handle == IntPtr.Zero) return null;
            error = ERROR_ALREADY_EXISTS;
        }
        existed = error == ERROR_ALREADY_EXISTS;
        var wait = new EventWaitHandle(false, manualReset ? EventResetMode.ManualReset : EventResetMode.AutoReset);
        wait.SafeWaitHandle.Dispose();
        wait.SafeWaitHandle = new SafeWaitHandle(handle, true);
        return wait;
    }

    /// <summary>Of een event bestaat, zonder hem te maken.</summary>
    public static bool Exists(string name)
    {
        IntPtr handle = OpenEventW(SYNCHRONIZE, false, name);
        if (handle == IntPtr.Zero) return false;
        CloseHandle(handle);
        return true;
    }

    /// <summary>Zet een bestaand event (bijvoorbeeld "afsluiten" van een draaiend exemplaar). False als het niet bestaat.</summary>
    public static bool Signal(string name)
    {
        IntPtr handle = OpenEventW(EVENT_MODIFY_STATE, false, name);
        if (handle == IntPtr.Zero) return false;
        try { return SetEvent(handle); }
        finally { CloseHandle(handle); }
    }

    static IntPtr WithAttributes(Func<IntPtr, IntPtr> create, out int error)
    {
        IntPtr descriptor = IntPtr.Zero, attributes = IntPtr.Zero;
        try
        {
            if (ConvertStringSecurityDescriptorToSecurityDescriptorW(Sddl, 1, out descriptor, IntPtr.Zero))
            {
                var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), lpSecurityDescriptor = descriptor };
                attributes = Marshal.AllocHGlobal(sa.nLength);
                Marshal.StructureToPtr(sa, attributes, false);
            }
            IntPtr handle = create(attributes);
            error = Marshal.GetLastWin32Error();
            return handle;
        }
        finally
        {
            if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
            if (descriptor != IntPtr.Zero) LocalFree(descriptor);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SECURITY_ATTRIBUTES { public int nLength; public IntPtr lpSecurityDescriptor; public int bInheritHandle; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateMutexW(IntPtr attributes, bool initialOwner, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateEventW(IntPtr attributes, bool manualReset, bool initialState, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenEventW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool SetEvent(IntPtr handle);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, int revision, out IntPtr descriptor, IntPtr size);
}
