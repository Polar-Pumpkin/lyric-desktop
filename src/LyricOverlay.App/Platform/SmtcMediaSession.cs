using System.Windows.Threading;
using LyricOverlay.Core.Media;
using Windows.Media.Control;

namespace LyricOverlay.App.Platform;

/// <summary>
/// 系统媒体会话 via SMTC (ADR 0005). SMTC raises its events on background threads; the state is
/// recomputed there and published on the UI dispatcher, so <see cref="State"/> and
/// <see cref="StateChanged"/> are only touched on the UI thread.
/// </summary>
public sealed class SmtcMediaSession : IMediaSession, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly object _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _disposed;

    public SmtcMediaSession(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public MediaSessionState State { get; private set; } = MediaSessionState.None;

    public event EventHandler? StateChanged;

    /// <summary>Connects to the session manager; failures (no SMTC, old OS) leave the state at None.</summary>
    public async Task StartAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().ConfigureAwait(false);
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _manager = manager;
                manager.CurrentSessionChanged += OnCurrentSessionChanged;
            }

            Attach(manager.GetCurrentSession());
        }
        catch (Exception)
        {
            Publish(MediaSessionState.None);
        }
    }

    public Task PreviousAsync() => Run(s => s.TrySkipPreviousAsync().AsTask());

    public Task PlayPauseAsync() => Run(s => s.TryTogglePlayPauseAsync().AsTask());

    public Task NextAsync() => Run(s => s.TrySkipNextAsync().AsTask());

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            if (_manager is not null)
            {
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
                _manager = null;
            }

            if (_session is not null)
            {
                _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _session = null;
            }
        }
    }

    private async Task Run(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
    {
        GlobalSystemMediaTransportControlsSession? session;
        lock (_gate)
        {
            session = _session;
        }

        if (session is null)
        {
            return;
        }

        try
        {
            await action(session).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The player may have gone away between the click and the call; the next event resyncs.
        }

        Refresh();
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        try
        {
            Attach(sender.GetCurrentSession());
        }
        catch (Exception)
        {
            Attach(null);
        }
    }

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) => Refresh();

    private void Attach(GlobalSystemMediaTransportControlsSession? session)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_session is not null)
            {
                _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            }

            _session = session;
            if (session is not null)
            {
                session.PlaybackInfoChanged += OnPlaybackInfoChanged;
            }
        }

        Refresh();
    }

    private void Refresh()
    {
        GlobalSystemMediaTransportControlsSession? session;
        lock (_gate)
        {
            session = _session;
        }

        Publish(Read(session));
    }

    private static MediaSessionState Read(GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null)
        {
            return MediaSessionState.None;
        }

        try
        {
            var info = session.GetPlaybackInfo();
            var controls = info.Controls;
            return new MediaSessionState(
                HasSession: true,
                IsPlaying: info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                CanPlayPause: controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled,
                CanPrevious: controls.IsPreviousEnabled,
                CanNext: controls.IsNextEnabled);
        }
        catch (Exception)
        {
            return MediaSessionState.None;
        }
    }

    private void Publish(MediaSessionState state)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed || State == state)
            {
                return;
            }

            State = state;
            StateChanged?.Invoke(this, EventArgs.Empty);
        });
    }
}
