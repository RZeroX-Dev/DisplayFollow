using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DisplayFollow.Platform;

/// <summary>
/// Registers DisplayFollow to start at sign-in. The usual Run registry key can't launch an app
/// that requires administrator, so this uses a Task Scheduler task with "run with highest privileges",
/// which starts elevated without a UAC prompt each time.
/// The task is created straight through the Task Scheduler COM API, so there is no task file on disk
/// for another process to tamper with and no helper process to wait for.
/// </summary>
internal sealed class StartupManager(ILogger<StartupManager> log)
{
    private const string TaskName = "DisplayFollow";

    // Task Scheduler constants (taskschd.h).
    private const int TaskCreateOrUpdate = 6;
    private const int TaskLogonInteractiveToken = 3;
    private const int TaskRunLevelHighest = 1;
    private const int TaskTriggerLogon = 9;
    private const int TaskActionExec = 0;
    private const int TaskInstancesIgnoreNew = 2;

    // GetTask returns this (ERROR_FILE_NOT_FOUND) when there is no task with that name.
    private const int HResultFileNotFound = unchecked((int)0x80070002);

    private readonly ILogger<StartupManager> _log = log;

    /// <summary>True when the start-at-sign-in task exists.</summary>
    public bool IsEnabled()
    {
        try
        {
            // Having no task is the normal answer when start with Windows is off, so it is read from the
            // result code. Letting COM turn it into a FileNotFoundException would throw on every check.
            var result = Connect().GetFolder("\\").GetTask(TaskName, out _);
            if (result == HResultFileNotFound) return false;

            Marshal.ThrowExceptionForHR(result);
            return true;
        }
        catch (Exception exception)
        {
            _log.LogDebug(exception, "Couldn't check the Start with Windows task");
            return false;
        }
    }

    /// <summary>
    /// Creates (or updates) the task when <paramref name="enabled"/>, or removes it when not.
    /// Creating also refreshes the saved exe path, so moving the app doesn't leave a stale task behind.
    /// </summary>
    public bool SetEnabled(bool enabled) => enabled ? Register() : Remove();

    private bool Register()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Unknown executable path");
            WarnIfUserWritable(exePath);
            var user = WindowsIdentity.GetCurrent().Name;

            var service = Connect();
            var folder = service.GetFolder("\\");
            var definition = service.NewTask(0);

            definition.RegistrationInfo.Description = "Opens apps on the monitor you launched them from.";

            definition.Principal.UserId = user;
            definition.Principal.LogonType = TaskLogonInteractiveToken;
            definition.Principal.RunLevel = TaskRunLevelHighest;

            // The defaults would stop the task after 3 days and refuse to start it on battery,
            // which is wrong for a background utility.
            definition.Settings.Enabled = true;
            definition.Settings.DisallowStartIfOnBatteries = false;
            definition.Settings.StopIfGoingOnBatteries = false;
            definition.Settings.ExecutionTimeLimit = "PT0S";
            definition.Settings.MultipleInstances = TaskInstancesIgnoreNew;
            definition.Settings.Priority = 6;

            var trigger = (ILogonTrigger)definition.Triggers.Create(TaskTriggerLogon);
            trigger.UserId = user;
            trigger.Delay = "PT10S";
            trigger.Enabled = true;

            var action = (IExecAction)definition.Actions.Create(TaskActionExec);
            action.Path = exePath;
            action.Arguments = "--minimized";
            action.WorkingDirectory = Path.GetDirectoryName(exePath) ?? "";

            folder.RegisterTaskDefinition(TaskName, definition, TaskCreateOrUpdate, null, null, TaskLogonInteractiveToken, null);

            _log.LogInformation("Start with Windows enabled");
            return true;
        }
        catch (Exception exception)
        {
            _log.LogWarning(exception, "Couldn't enable Start with Windows");
            return false;
        }
    }

    private bool Remove()
    {
        if (!IsEnabled()) return true;

        try
        {
            var folder = Connect().GetFolder("\\");
            folder.DeleteTask(TaskName, 0);
            _log.LogInformation("Start with Windows disabled");
            return true;
        }
        catch (Exception exception)
        {
            _log.LogWarning(exception, "Couldn't disable Start with Windows");
            return false;
        }
    }

    /// <summary>Connects to the local Task Scheduler service.</summary>
    private static ITaskService Connect()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
                   ?? throw new InvalidOperationException("The Windows Task Scheduler isn't available");
        var service = (ITaskService)Activator.CreateInstance(type)!;
        service.Connect(null, null, null, null);
        return service;
    }

    /// <summary>
    /// The task runs the app with administrator rights at every sign-in. If the exe sits in a folder a
    /// normal program can write to, that program could swap the exe and be run elevated.
    /// </summary>
    private void WarnIfUserWritable(string exePath)
    {
        var userFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Path.GetTempPath(),
        };

        if (userFolders.Any(folder => !string.IsNullOrEmpty(folder) && exePath.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            _log.LogWarning("DisplayFollow is running from {Path}, which can be modified by other programs running under your user account. " +
                            "Install it under Program Files to prevent other programs from replacing the executable that runs with administrator privileges.",
                exePath);
    }
}

internal static class Elevation
{
    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
