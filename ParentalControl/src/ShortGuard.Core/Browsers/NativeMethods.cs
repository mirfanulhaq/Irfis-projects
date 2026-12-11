using System.Runtime.InteropServices;

namespace ShortGuard.Core.Browsers;

/// <summary>Small set of Windows API calls used to find the window the user is looking at.</summary>
internal static partial class NativeMethods
{
    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetForegroundWindow();

    /// <summary>Walks from a pop-up (e.g. a translate bubble) to the main window that owns it.</summary>
    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    internal const uint GA_ROOTOWNER = 3;

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    internal static partial void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    internal const byte VK_RETURN = 0x0D;
    internal const uint KEYEVENTF_KEYUP = 0x0002;
}
