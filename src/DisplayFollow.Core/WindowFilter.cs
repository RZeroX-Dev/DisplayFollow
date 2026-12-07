namespace DisplayFollow.Core;

/// <summary>Decides whether a window is a real, user-facing app window worth moving.</summary>
public static class WindowFilter
{
    /// <summary>Shell and system surfaces that must never be moved.</summary>
    public static readonly IReadOnlySet<string> ExcludedClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Shell_TrayWnd",              // primary taskbar
        "Shell_SecondaryTrayWnd",     // taskbar on other monitors
        "Progman",                    // desktop
        "WorkerW",                    // desktop wallpaper host
        "NotifyIconOverflowWindow",   // tray overflow
        "Windows.UI.Core.CoreWindow", // start menu, search, action centre
        "ForegroundStaging",
        "MultitaskingViewFrame",      // alt-tab
        "XamlExplorerHostIslandWindow",
        "TaskManagerWindow",          // has its own monitor memory and is often intentional
        "#32768",                     // menus
        "#32770_tooltip",
        "tooltips_class32",
        "SysShadow",
        "IME",
        "MSCTFIME UI",
    };

    /// <summary>Processes whose windows are part of the shell.</summary>
    public static readonly IReadOnlySet<string> ExcludedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchApp",
        "TextInputHost",
        "LockApp",
        "dwm",
        "csrss",
        "winlogon",
        "consent", // UAC prompt — lives on the secure desktop anyway
    };

    public static bool IsCandidate(WindowSnapshot window, out string reason)
    {
        if (!window.IsVisible) { reason = "not visible"; return false; }
        if (window.IsChild) { reason = "child window"; return false; }
        if (window.IsCloaked) { reason = "cloaked (hidden UWP/virtual desktop)"; return false; }
        if (window.IsToolWindow) { reason = "tool window"; return false; }
        if (window.HasOwner) { reason = "owned popup or dialog"; return false; }
        if (window.Bounds.IsEmpty || window.Bounds.Width < 64 || window.Bounds.Height < 48) { reason = "too small"; return false; }
        if (ExcludedClasses.Contains(window.ClassName)) { reason = $"shell class {window.ClassName}"; return false; }
        if (ExcludedProcesses.Contains(window.ProcessName)) { reason = $"shell process {window.ProcessName}"; return false; }

        reason = "";
        return true;
    }
}
