namespace DisplayFollow.Core;

/// <summary>Picks the friendly program name shown to people, like "Notepad++" rather than "notepad++".</summary>
public static class AppNames
{
    /// <summary>
    /// Chooses a name from an executable's version info, the same details Windows shows under
    /// Properties > Details. The file description is preferred, trimmed back to the product name when it
    /// is just the product name followed by a tagline ("Notepad++ : a free source code editor" becomes "Notepad++").
    /// Falls back to the product name, then to the plain process name.
    /// </summary>
    public static string Choose(string? fileDescription, string? productName, string processName)
    {
        var description = Clean(fileDescription);
        var product = Clean(productName);

        if (description.Length > product.Length && product.Length > 0
            && description.StartsWith(product, StringComparison.OrdinalIgnoreCase)
            && IsTagline(description[product.Length..]))
            return product;

        if (description.Length > 0) return description;
        if (product.Length > 0) return product;
        return processName;
    }

    private static string Clean(string? text) => (text ?? "").Replace('\0', ' ').Trim();

    private static bool IsTagline(string rest)
    {
        rest = rest.TrimStart();
        return rest.Length > 0 && rest[0] is ':' or '-' or '\u2013' or '\u2014' or '(';
    }
}
