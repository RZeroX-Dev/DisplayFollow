using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using DisplayFollow.Services;

namespace DisplayFollow.Shell;

/// <summary>The notification area icon, with a menu, tooltip and check mark that follow the Window Monitoring setting.</summary>
internal sealed class TrayController(Application application, FollowService service, Action openWindow, Action exit)
{
    private TrayIcon? _tray;

    // Tray item whose check mark follows the settings.
    private NativeMenuItem? _monitoringItem;

    public void Create()
    {
        // Kept short on purpose: everything else is one click away in the window.
        var menu = new NativeMenu();

        menu.Items.Add(Item("Open DisplayFollow", openWindow));

        _monitoringItem = Item("Window Monitoring", () => service.SetEnabled(!service.Settings.Enabled));
        _monitoringItem.ToggleType = MenuItemToggleType.CheckBox;
        menu.Items.Add(_monitoringItem);

        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Exit", exit));

        _tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DisplayFollow/Assets/icon.ico"))),
            ToolTipText = "DisplayFollow",
            Menu = menu,
        };
        _tray.Clicked += (_, _) => openWindow();

        TrayIcon.SetIcons(application, [_tray]);
        Update();
    }

    public void Update()
    {
        var enabled = service.Settings.Enabled;

        _monitoringItem?.IsChecked = enabled; // ticked = Window Monitoring is enabled

        _tray?.ToolTipText = enabled ? "DisplayFollow - Window Monitoring Enabled" : "DisplayFollow - Window Monitoring Disabled";
    }

    private static NativeMenuItem Item(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();
        return item;
    }
}
