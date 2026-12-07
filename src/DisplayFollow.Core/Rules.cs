namespace DisplayFollow.Core;

public enum RuleAction
{
    /// <summary>Open on the monitor it was launched from (the default behaviour).</summary>
    FollowLaunch,

    /// <summary>Leave this app alone.</summary>
    Ignore,

    /// <summary>Always open on a specific monitor.</summary>
    AlwaysOnMonitor,
}

/// <summary>A per-app override. Matched against the process name (with or without .exe).</summary>
public sealed class AppRule
{
    /// <summary>Process name pattern. Supports <c>*</c> and <c>?</c> wildcards, case-insensitive.</summary>
    public string ProcessPattern { get; set; } = "";

    /// <summary>Optional substring the window title must contain. Empty matches every title.</summary>
    public string TitleContains { get; set; } = "";

    public RuleAction Action { get; set; } = RuleAction.FollowLaunch;

    /// <summary>1-based monitor number, used when <see cref="Action"/> is <see cref="RuleAction.AlwaysOnMonitor"/>.</summary>
    public int MonitorNumber { get; set; } = 1;

    public bool IsEnabled { get; set; } = true;

    public bool Matches(string processName, string title)
    {
        if (!IsEnabled || string.IsNullOrWhiteSpace(ProcessPattern)) return false;

        var name = StripExe(processName);
        var pattern = StripExe(ProcessPattern.Trim());

        if (!WildcardMatch(name, pattern)) return false;

        return string.IsNullOrEmpty(TitleContains)
               || title.Contains(TitleContains, StringComparison.OrdinalIgnoreCase);
    }

    private static string StripExe(string fileName) =>
        fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;

    internal static bool WildcardMatch(string input, string pattern)
    {
        if (!pattern.Contains('*') && !pattern.Contains('?'))
            return string.Equals(input, pattern, StringComparison.OrdinalIgnoreCase);

        // Plain two-pointer wildcard match: '*' is any run of characters, '?' is any single one.
        var inputIndex = 0;
        var patternIndex = 0;
        var starIndex = -1;
        var starInputIndex = 0;

        while (inputIndex < input.Length)
        {
            if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                starIndex = patternIndex++;
                starInputIndex = inputIndex;
            }
            else if (patternIndex < pattern.Length
                     && (pattern[patternIndex] == '?'
                         || char.ToUpperInvariant(pattern[patternIndex]) == char.ToUpperInvariant(input[inputIndex])))
            {
                inputIndex++;
                patternIndex++;
            }
            else if (starIndex >= 0)
            {
                patternIndex = starIndex + 1; // let the last '*' swallow one more character and retry
                inputIndex = ++starInputIndex;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*') patternIndex++;
        return patternIndex == pattern.Length;
    }
}

public static class RuleEngine
{
    /// <summary>Returns the first enabled rule that matches, or null. Rule order is priority order.</summary>
    public static AppRule? Match(IEnumerable<AppRule> rules, WindowSnapshot window) =>
        rules.FirstOrDefault(rule => rule.Matches(window.ProcessName, window.Title));
}
