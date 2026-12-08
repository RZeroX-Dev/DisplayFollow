using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using DisplayFollow.Platform;
using DisplayFollow.Services;
using DisplayFollow.ViewModels;
using DisplayFollow.Views;
using Serilog;
using Serilog.Extensions.Logging;

namespace DisplayFollow;

public partial class App : Application
{
    private FollowService? _service;
    private MainViewModel? _vm;
    private MainWindow? _window;
    private EventWaitHandle? _showSignal;

    // Tray item whose check mark follows the settings.
    private NativeMenuItem? _movingItem;

    public static bool IsExiting { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var loggerFactory = new SerilogLoggerFactory(Log.Logger);
            _service = new FollowService(loggerFactory);
            _vm = new MainViewModel(_service);

            _service.Start();
            CreateTrayIcon();
            ListenForSecondInstance();

            _service.SettingsChanged += UpdateTray;
            desktop.Exit += (_, _) => _service.Dispose();

            if (!Program.StartMinimized)
                ShowMainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void ShowMainWindow(int? page = null)
    {
        if (_vm is null || _service is null) return;
        if (page is int pageIndex) _vm.ShowPage(pageIndex);

        if (_window is null)
        {
            _window = new MainWindow(_service) { DataContext = _vm };
            _window.Closed += (_, _) =>
            {
                _window = null;
                // With "close to tray" off, closing the window means quitting.
                if (!IsExiting && _service?.Settings.CloseToTray == false) ExitApp();
            };
        }

        if (!_window.IsVisible)
        {
            // If you maximized it before closing to the tray, it comes back maximized. Otherwise it opens at
            // a normal size on the monitor you clicked from (the tray icon is on that monitor's taskbar).
            if (_window.WindowState != WindowState.Maximized)
            {
                _window.WindowState = WindowState.Normal;
                FitOnCursorScreen(_window);
            }
            _window.Show();
        }
        else if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    /// <summary>
    /// Sizes the window to fit the work area of the screen under the mouse and centres it there.
    /// Without this, a 1280x740 window on a 1080p screen at 150% scaling is taller than the
    /// usable area, and Windows shows it filling the screen as if it were maximized.
    /// </summary>
    private static void FitOnCursorScreen(Window window)
    {
        var cursor = new Win32CursorProvider().GetCursorPosition();
        var screen = window.Screens.ScreenFromPoint(new Avalonia.PixelPoint(cursor.X, cursor.Y))
                     ?? window.Screens.All.FirstOrDefault(candidate => candidate.IsPrimary)
                     ?? window.Screens.All.FirstOrDefault();
        if (screen is null) return;

        var area = screen.WorkingArea;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1.0;

        // Leave a margin around the window so it never touches the taskbar or screen edges.
        var maxWidth = area.Width / scale * 0.92;
        var maxHeight = area.Height / scale * 0.92;
        window.MinWidth = Math.Min(window.MinWidth, maxWidth);
        window.MinHeight = Math.Min(window.MinHeight, maxHeight);
        window.Width = Math.Min(double.IsNaN(window.Width) ? 1280 : window.Width, maxWidth);
        window.Height = Math.Min(double.IsNaN(window.Height) ? 740 : window.Height, maxHeight);

        window.Position = new Avalonia.PixelPoint(
            area.X + (int)((area.Width - window.Width * scale) / 2),
            area.Y + (int)((area.Height - window.Height * scale) / 2));
    }

    public void ExitApp()
    {
        IsExiting = true;
        Log.Information("Exit requested");
        _window?.Close();
        _showSignal?.Dispose();
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    // ---- Tray -------------------------------------------------------------------------------

    private void CreateTrayIcon()
    {
        // Kept short on purpose: everything else is one click away in the window.
        var menu = new NativeMenu();

        menu.Items.Add(Item("Open DisplayFollow", () => ShowMainWindow()));

        _movingItem = Item("Window Monitoring", () => _service?.SetEnabled(!_service.Settings.Enabled));
        _movingItem.ToggleType = MenuItemToggleType.CheckBox;
        menu.Items.Add(_movingItem);

        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item("Exit", ExitApp));

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://DisplayFollow/Assets/icon.ico"))),
            ToolTipText = "DisplayFollow",
            Menu = menu,
        };
        tray.Clicked += (_, _) => ShowMainWindow();

        TrayIcon.SetIcons(this, new TrayIcons { tray });
        UpdateTray();
    }

    private static NativeMenuItem Item(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();
        return item;
    }

    private void UpdateTray()
    {
        if (_service is null) return;
        var enabled = _service.Settings.Enabled;

        if (_movingItem is not null) _movingItem.IsChecked = enabled; // ticked = Window Monitoring is enabled

        var icons = TrayIcon.GetIcons(this);
        if (icons is { Count: > 0 })
            icons[0].ToolTipText = enabled ? "DisplayFollow - Window Monitoring Enabled" : "DisplayFollow - Window Monitoring Disabled";
    }

    /// <summary>When the user launches the exe again, show the existing window instead of a second copy.</summary>
    private void ListenForSecondInstance()
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        var signal = _showSignal;
        var thread = new Thread(() =>
        {
            try
            {
                while (!IsExiting && signal.WaitOne())
                    if (!IsExiting) Dispatcher.UIThread.Post(() => ShowMainWindow());
            }
            catch (ObjectDisposedException) { }
        })
        { IsBackground = true, Name = "SecondInstanceListener" };
        thread.Start();
    }
}
