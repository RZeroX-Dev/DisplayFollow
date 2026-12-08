using Avalonia.Threading;

namespace DisplayFollow.Shell;

/// <summary>When the user launches the exe again, show the existing window instead of a second copy.</summary>
internal sealed class SecondInstanceListener : IDisposable
{
    private readonly EventWaitHandle _signal = new(false, EventResetMode.AutoReset, Program.ShowEventName);

    public SecondInstanceListener(Action showWindow)
    {
        var signal = _signal;
        var thread = new Thread(() =>
        {
            try
            {
                while (!App.IsExiting && signal.WaitOne())
                    if (!App.IsExiting) Dispatcher.UIThread.Post(showWindow);
            }
            catch (ObjectDisposedException) { }
        })
        { IsBackground = true, Name = "SecondInstanceListener" };
        thread.Start();
    }

    public void Dispose() => _signal.Dispose();
}
