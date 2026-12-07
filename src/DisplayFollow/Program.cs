using Avalonia;
using DisplayFollow.Logging;
using Serilog;

namespace DisplayFollow;

internal static class Program
{
    private const string MutexName = @"Local\DisplayFollow.SingleInstance";
    internal const string ShowEventName = @"Local\DisplayFollow.Show";

    public static bool StartMinimized { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var isFirst);
        if (!isFirst)
        {
            // Already running: ask the existing instance to show its window, then quit.
            try
            {
                using var show = EventWaitHandle.OpenExisting(ShowEventName);
                show.Set();
            }
            catch (Exception exception) when (exception is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { }
            return 0;
        }

        StartMinimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);

        LogSetup.Configure();
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            Log.Fatal(eventArgs.ExceptionObject as Exception, "Unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            Log.Error(eventArgs.Exception, "Unobserved task exception");
            eventArgs.SetObserved();
        };

        try
        {
            Log.Information("Starting DisplayFollow {Version}", typeof(Program).Assembly.GetName().Version);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
            return 0;
        }
        catch (Exception exception)
        {
            Log.Fatal(exception, "DisplayFollow crashed");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Also used by the Avalonia previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
