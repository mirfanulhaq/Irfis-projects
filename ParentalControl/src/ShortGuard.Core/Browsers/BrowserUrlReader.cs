using System.Diagnostics;
using System.Windows.Automation;

namespace ShortGuard.Core.Browsers;

/// <summary>What the user is currently looking at.</summary>
public sealed record BrowserSnapshot(
    IntPtr WindowHandle,
    string ProcessName,
    string BrowserName,
    string? Url,
    bool AddressBarHasFocus);

/// <summary>
/// Reads the address bar of the foreground browser window using Windows UI Automation
/// (the same accessibility technology screen readers use). No browser extension needed.
/// </summary>
/// <remarks>Not thread-safe: use one instance from a single background thread.</remarks>
public sealed class BrowserUrlReader : Monitoring.IForegroundBrowser
{
    /// <summary>Process names (without .exe) of the supported browsers.</summary>
    public static readonly IReadOnlyDictionary<string, string> SupportedBrowsers =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["msedge"] = "Microsoft Edge",
            ["chrome"] = "Google Chrome",
            ["firefox"] = "Mozilla Firefox",
            ["opera"] = "Opera / Opera GX",
            ["brave"] = "Brave",
            ["vivaldi"] = "Vivaldi",
        };

    // Finding the address bar is the slow part, so remember it per window.
    private readonly Dictionary<IntPtr, AutomationElement> _addressBarCache = new();

    // Last window per browser where the address bar was found.
    private readonly Dictionary<string, IntPtr> _lastMainWindow = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns details of the foreground window if it is a supported browser, otherwise null.
    /// </summary>
    public BrowserSnapshot? ReadForeground()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return null;

        // If a browser pop-up (translate bubble, menu, download panel) is in front,
        // read the main window that owns it instead.
        var owner = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOTOWNER);
        if (owner != IntPtr.Zero)
            hwnd = owner;

        var processName = GetProcessName(hwnd);
        if (processName is null || !SupportedBrowsers.TryGetValue(processName, out var browserName))
            return null;

        var addressBar = GetAddressBar(hwnd, processName);

        // Still nothing (an un-owned pop-up)? Use the last main window of this browser.
        if (addressBar is null && _lastMainWindow.TryGetValue(processName, out var main) && main != hwnd)
        {
            hwnd = main;
            addressBar = GetAddressBar(hwnd, processName);
        }

        if (addressBar is null)
            return new BrowserSnapshot(hwnd, processName, browserName, null, false);

        _lastMainWindow[processName] = hwnd;

        try
        {
            var value = addressBar.TryGetCurrentPattern(ValuePattern.Pattern, out var p)
                ? ((ValuePattern)p).Current.Value
                : null;
            var focused = addressBar.Current.HasKeyboardFocus;
            return new BrowserSnapshot(hwnd, processName, browserName, value, focused);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException)
        {
            // Window changed (e.g. closed or re-created): forget it and try again next time.
            _addressBarCache.Remove(hwnd);
            return new BrowserSnapshot(hwnd, processName, browserName, null, false);
        }
    }

    /// <summary>
    /// Sends the browser window to the given address by writing it into the address bar
    /// and pressing Enter. The current tab is replaced; no new tab is opened.
    /// </summary>
    public bool Navigate(IntPtr hwnd, string url)
    {
        var processName = GetProcessName(hwnd);
        if (processName is null)
            return false;

        var addressBar = GetAddressBar(hwnd, processName);
        if (addressBar is null || !addressBar.TryGetCurrentPattern(ValuePattern.Pattern, out var p))
            return false;

        try
        {
            NativeMethods.SetForegroundWindow(hwnd);
            addressBar.SetFocus();
            ((ValuePattern)p).SetValue(url);
            Thread.Sleep(50);
            NativeMethods.keybd_event(NativeMethods.VK_RETURN, 0, 0, UIntPtr.Zero);
            NativeMethods.keybd_event(NativeMethods.VK_RETURN, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
            return true;
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException)
        {
            _addressBarCache.Remove(hwnd);
            return false;
        }
    }

    private AutomationElement? GetAddressBar(IntPtr hwnd, string processName)
    {
        if (_addressBarCache.TryGetValue(hwnd, out var cached))
            return cached;

        AutomationElement? found = null;
        try
        {
            var window = AutomationElement.FromHandle(hwnd);

            if (processName.Equals("firefox", StringComparison.OrdinalIgnoreCase))
            {
                // Firefox gives its address bar a fixed id.
                found = window.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input"));
            }

            // Chromium browsers (Edge, Chrome, Opera, Brave, Vivaldi): the address bar is the
            // first editable text box in the toolbar, before the web page itself.
            found ??= window.FindFirst(TreeScope.Descendants,
                new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.IsValuePatternAvailableProperty, true)));
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException
                                       or System.Runtime.InteropServices.COMException)
        {
            found = null;
        }

        if (found is not null)
        {
            // Drop entries for windows that no longer exist before adding a new one.
            if (_addressBarCache.Count > 50)
                _addressBarCache.Clear();
            _addressBarCache[hwnd] = found;
        }
        return found;
    }

    private static string? GetProcessName(IntPtr hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
            return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return null; // process exited
        }
    }
}
