using Microsoft.Extensions.Logging;
using System.Management;

namespace DisplayFollow.Platform;

/// <summary>
/// Reports process starts the instant they happen, using the kernel process trace exposed
/// through WMI (<c>Win32_ProcessStartTrace</c>). This needs administrator rights, which is one
/// more reason the app runs elevated. Knowing the exact start moment lets us capture which
/// monitor the user clicked on before they move the mouse away.
/// </summary>
internal sealed class ProcessStartWatcher(ILogger<ProcessStartWatcher> log) : IDisposable
{
    private readonly ILogger<ProcessStartWatcher> _log = log;
    private ManagementEventWatcher? _watcher;

    public event Action<int, int, string>? ProcessStarted;

    public bool IsRunning => _watcher is not null;

    public bool Start()
    {
        if (_watcher is not null) return true;

        try
        {
            var watcher = new ManagementEventWatcher(new WqlEventQuery("Win32_ProcessStartTrace"));
            watcher.EventArrived += OnArrived;
            watcher.Start();
            _watcher = watcher;
            _log.LogInformation("Process start trace running");
            return true;
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _log.LogWarning(exception, "Couldn't start the process start trace. " +
                                "Falling back to the monitor under the mouse cursor for each new window.");
            return false;
        }
    }

    private void OnArrived(object sender, EventArrivedEventArgs args)
    {
        try
        {
            var properties = args.NewEvent.Properties;
            var processId = Convert.ToInt32(properties["ProcessID"].Value);
            var parentProcessId = Convert.ToInt32(properties["ParentProcessID"].Value);
            var name = Path.GetFileNameWithoutExtension(properties["ProcessName"].Value as string ?? "");
            ProcessStarted?.Invoke(processId, parentProcessId, name);
        }
        catch (Exception exception)
        {
            _log.LogDebug(exception, "Malformed process start event");
        }
    }

    public void Dispose()
    {
        if (_watcher is null) return;
        try
        {
            _watcher.EventArrived -= OnArrived;
            _watcher.Stop();
            _watcher.Dispose();
        }
        catch (Exception exception)
        {
            _log.LogDebug(exception, "Error stopping process watcher");
        }
        _watcher = null;
    }
}
