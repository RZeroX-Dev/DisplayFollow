using DisplayFollow.Core;

namespace DisplayFollow.Core.Tests;

public class AppNamesTests
{
    [Theory]
    [InlineData("Notepad++ : a free (GPL) source code editor", "Notepad++", "notepad++", "Notepad++")]
    [InlineData("Google Chrome", "Google Chrome", "chrome", "Google Chrome")]
    [InlineData("Notepad", "Microsoft® Windows® Operating System", "notepad", "Notepad")]
    [InlineData("Steam Client Bootstrapper", "Steam", "steam", "Steam Client Bootstrapper")]
    public void Chooses_the_name_Windows_shows_in_properties(string description, string product, string processName, string expected)
    {
        Assert.Equal(expected, AppNames.Choose(description, product, processName));
    }

    [Theory]
    [InlineData(null, "My Product", "tool", "My Product")]
    [InlineData("", "", "tool", "tool")]
    [InlineData("  ", null, "tool", "tool")]
    public void Falls_back_to_product_name_then_process_name(string? description, string? product, string processName, string expected)
    {
        Assert.Equal(expected, AppNames.Choose(description, product, processName));
    }

    [Fact]
    public void Snapshot_display_name_uses_the_app_name_when_known()
    {
        var window = new WindowSnapshot(1, 1, "notepad++", "Untitled", "Notepad++", PixelRect.FromSize(0, 0, 100, 100), WindowShowState.Normal);

        Assert.Equal("notepad++", window.DisplayName);
        Assert.Equal("Notepad++", (window with { AppName = "Notepad++" }).DisplayName);
    }
}
