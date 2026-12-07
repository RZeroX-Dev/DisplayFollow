using Avalonia.Controls;
using DisplayFollow.Services;

namespace DisplayFollow.Views;

public partial class MainWindow : Window
{
    private readonly FollowService? _service;

    // Parameterless constructor for the XAML previewer.
    public MainWindow() => InitializeComponent();

    public MainWindow(FollowService service) : this() => _service = service;

    protected override void OnClosing(WindowClosingEventArgs args)
    {
        // Closing the window just hides it; the app keeps working from the tray.
        if (!App.IsExiting && _service?.Settings.CloseToTray == true)
        {
            args.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(args);
    }
}
