using System.IO;
using System.Windows;
using System.Windows.Forms;
using LyricOverlay.Core.Configuration;
using LyricOverlay.Core.Imaging;
using LyricOverlay.Core.Infrastructure;
using LyricOverlay.Core.Lyrics;
using LyricOverlay.Core.Playback;
using LyricOverlay.Core.Startup;
using LyricOverlay.Core.Volume;
using LyricOverlay.Core.YesPlayMusic;
using LyricOverlay.Core.YesPlayMusic.Mcp;
using Application = System.Windows.Application;
namespace LyricOverlay.App;

/// <summary>
/// Application bootstrap: single-instance guard, tray icon, config and dependency wiring.
/// </summary>
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\LyricOverlay.SingleInstance";
    private const string WakeEventName = @"Local\LyricOverlay.WakeEvent";
    private const string AutoStartValueName = "LyricOverlay";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _wakeEvent;
    private CancellationTokenSource? _wakeCts;
    private NotifyIcon? _trayIcon;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, SingleInstanceMutexName, out _ownsMutex);
        _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        if (!_ownsMutex)
        {
            _wakeEvent.Set();
            Shutdown();
            return;
        }

        _wakeCts = new CancellationTokenSource();
        _ = Task.Run(() => ListenForWake(_wakeCts.Token));

        var configStore = new ConfigStore(ConfigPath);
        var config = configStore.Load();

        var autoStartManager = new AutoStartManager(new RegistryAutoStartStore(), () =>
        {
            var path = Environment.ProcessPath;
            return string.IsNullOrEmpty(path) ? "" : $"\"{path}\"";
        });
        if (config.AutoStart)
        {
            autoStartManager.Apply(AutoStartValueName, true);
        }

        var http = HttpClientFactory.Create(PlayerApiClient.DefaultBaseAddress);
        var mcpHttp = HttpClientFactory.Create(new McpConnectionSettings().HealthUri);
        var mcpClient = new YesPlayMusicMcpClient(
            mcpHttp,
            () => new McpConnectionSettings(config.YesPlayMusicMcpPort, config.YesPlayMusicMcpToken));
        var source = new AutoPlayerPollSource(
            new PlayerApiClient(http),
            new McpPlayerPollSource(mcpClient),
            mcpClient,
            () => config.YesPlayMusicMode,
            SystemClock.Instance);
        var tracker = new ProgressTracker(SystemClock.Instance, PlayerApiScales.PositionToSecondsScale);
        var lyricsResolver = new LyricsResolver(
            new LyricCache(LyricCachePath, LyricCacheTtl),
            new NeteaseLyricsClient(http),
            new LrclibLyricsClient(http),
            new YesPlayMusicMcpLyricsClient(mcpClient));

        _window = new MainWindow(
            config,
            configStore,
            source,
            tracker,
            lyricsResolver,
            SystemClock.Instance,
            mcpClient,
            new CoverImageCache(http),
            autoStartManager,
            AutoStartValueName,
            new CoreAudioVolumeProvider(),
            new WasapiLoopbackSource());
        _window.BalloonRequested += (_, message) =>
            _trayIcon?.ShowBalloonTip(3000, "LyricOverlay", message, ToolTipIcon.Info);

        CreateTrayIcon(config.AutoStart);
        _window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _wakeCts?.Cancel();
        _window?.DisposePolling();
        _window?.SaveConfigNow();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        _wakeEvent?.Dispose();
        if (_ownsMutex)
        {
            _mutex?.ReleaseMutex();
        }

        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static string ConfigPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LyricOverlay",
            "config.json");

    private static string LyricCachePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LyricOverlay",
            "lyric-cache");

    private static readonly TimeSpan LyricCacheTtl = TimeSpan.FromDays(30);

    private void ListenForWake(CancellationToken ct)
    {
        while (true)
        {
            try
            {
                var wakeHandle = _wakeEvent ?? throw new ObjectDisposedException(WakeEventName);
                var index = WaitHandle.WaitAny(new[] { wakeHandle, ct.WaitHandle });
                if (index == 1)
                {
                    return;
                }
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            Dispatcher.Invoke(() =>
            {
                _window?.WakeUp();
                _trayIcon?.ShowBalloonTip(2000, "LyricOverlay", "已在运行，窗口已前置", ToolTipIcon.Info);
            });
        }
    }

    private void CreateTrayIcon(bool autoStart)
    {
        var editModeItem = new ToolStripMenuItem("编辑模式") { CheckOnClick = true };
        editModeItem.CheckedChanged += (_, _) => _window?.SetEditMode(editModeItem.Checked);
        if (_window is not null)
        {
            _window.EditModeChanged += (_, enabled) => editModeItem.Checked = enabled;
        }

        var autoStartItem = new ToolStripMenuItem("开机自启") { CheckOnClick = true, Checked = autoStart };
        autoStartItem.CheckedChanged += (_, _) => _window?.SetAutoStart(autoStartItem.Checked);
        if (_window is not null)
        {
            _window.AutoStartChanged += (_, enabled) => autoStartItem.Checked = enabled;
        }

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += (_, _) => Shutdown();

        var menu = new ContextMenuStrip();
        menu.Items.Add(editModeItem);
        menu.Items.Add(autoStartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "LyricOverlay",
            ContextMenuStrip = menu,
            Visible = true,
        };
    }
}
