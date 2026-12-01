namespace LyricOverlay.App.Shell;

/// <summary>
/// Per-session single-instance guard. The first instance owns a named mutex and listens on a
/// named event; a later instance signals that event (so the first one can come forward) and
/// gets <c>null</c> from <see cref="TryAcquire"/>.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    public const string DefaultName = "LyricOverlay";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _wake;
    private readonly CancellationTokenSource _cts = new();
    private readonly WaitHandle[] _handles;
    private readonly Thread _listener;
    private bool _disposed;

    private SingleInstance(Mutex mutex, EventWaitHandle wake)
    {
        _mutex = mutex;
        _wake = wake;
        _handles = new[] { wake, _cts.Token.WaitHandle };
        _listener = new Thread(Listen) { IsBackground = true, Name = "SingleInstance.Wake" };
    }

    /// <summary>Raised on a background thread each time another instance starts.</summary>
    public event EventHandler? Woken;

    /// <summary>
    /// Owns the instance, or signals the running one and returns null.
    /// Names are session-local (<c>Local\</c>) so each signed-in user gets their own instance.
    /// </summary>
    public static SingleInstance? TryAcquire(string name = DefaultName)
    {
        var mutex = new Mutex(true, $@"Local\{name}.SingleInstance", out var owns);
        var wake = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.WakeEvent");
        if (!owns)
        {
            wake.Set();
            wake.Dispose();
            mutex.Dispose();
            return null;
        }

        var instance = new SingleInstance(mutex, wake);
        instance._listener.Start();
        return instance;
    }

    private void Listen()
    {
        while (true)
        {
            int index;
            try
            {
                index = WaitHandle.WaitAny(_handles);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (index != 0 || _cts.IsCancellationRequested)
            {
                return;
            }

            Woken?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        // Let the listener leave WaitAny before its handles are disposed.
        if (Thread.CurrentThread != _listener)
        {
            _listener.Join(TimeSpan.FromSeconds(1));
        }

        _mutex.ReleaseMutex();
        _mutex.Dispose();
        _wake.Dispose();
        _cts.Dispose();
    }
}
