using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DisplayFollow.Services;
using DisplayFollow.Shell;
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
    private TrayController? _tray;
    private SecondInstanceListener? _secondInstance;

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

            _tray = new TrayController(this, _service, () => ShowMainWindow(), ExitApp);
            _tray.Create();
            _secondInstance = new SecondInstanceListener(() => ShowMainWindow());

            _service.SettingsChanged += _tray.Update;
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
                WindowPlacement.FitOnCursorScreen(_window);
            }
            _window.Show();
        }
        else if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    public void ExitApp()
    {
        IsExiting = true;
        Log.Information("Exit requested");
        _window?.Close();
        _secondInstance?.Dispose();
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
