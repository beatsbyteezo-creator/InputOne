using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using HidSharp;
using Forms = System.Windows.Forms;

namespace InputOne;

public partial class App : System.Windows.Application
{
    private const string OpenRequestName = @"Local\InputOne.OpenWindow";
    private const string OpenResponseName = @"Local\InputOne.WindowShown";
    private const string ShutdownRequestName = @"Local\InputOne.Shutdown";
    private const string WatchdogMutexName = @"Local\InputOne.DeviceWatchdog";
    private const string WatchdogShutdownName = @"Local\InputOne.DeviceWatchdogShutdown";
    private readonly Dictionary<string, DualShockReader> readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly VirtualXboxOutput output = new();
    private Mutex? outputLock;
    private bool holdsOutputLock;
    private bool steamPaused;
    private bool hasOtherControllers;
    internal bool DualShockPausedForSteam => steamPaused;
    private bool controllersVisibleToSteam;
    private EventWaitHandle? openRequest;
    private EventWaitHandle? openResponse;
    private EventWaitHandle? shutdownRequest;
    private RegisteredWaitHandle? openListener;
    private RegisteredWaitHandle? shutdownListener;
    private RegisteredWaitHandle? watchdogShutdownListener;
    private DispatcherTimer? timer;
    private DispatcherTimer? watchdogTimer;
    private MainWindow? window;
    private Forms.NotifyIcon? trayIcon;
    private Mutex? watchdogMutex;
    private EventWaitHandle? watchdogShutdown;
    private bool holdsWatchdogMutex;
    private long lastLaunchAttemptAt;
    private long disconnectedAt;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--cleanup-hidhide"))
        {
            SteamControllerMode.RestoreControllers();
            HidHideConfiguration.RemoveAddedConfiguration();
            Shutdown();
            return;
        }

        if (e.Args.Contains("--shutdown"))
        {
            SignalEvent(ShutdownRequestName);
            SignalEvent(WatchdogShutdownName);
            Shutdown();
            return;
        }

        if (e.Args.Contains("--watch-device"))
        {
            StartDeviceWatchdog();
            return;
        }

        bool requestedWindow = e.Args.Contains("--show");
        if (requestedWindow && TryShowThroughMonitor())
        {
            Shutdown();
            return;
        }
        openRequest = new EventWaitHandle(false, EventResetMode.AutoReset, OpenRequestName, out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        if (e.Args.Contains("--measure-latency"))
            LatencyTrace.Start();

        openResponse = new EventWaitHandle(false, EventResetMode.AutoReset, OpenResponseName);
        shutdownRequest = new EventWaitHandle(false, EventResetMode.AutoReset, ShutdownRequestName);
        openListener = ThreadPool.RegisterWaitForSingleObject(openRequest,
            (_, _) => Dispatcher.BeginInvoke(() =>
            {
                ShowMonitor(resetBounds: true);
                openResponse.Set();
            }), null, Timeout.Infinite, false);
        shutdownListener = ThreadPool.RegisterWaitForSingleObject(shutdownRequest,
            (_, _) => Dispatcher.BeginInvoke(() => Shutdown()), null, Timeout.Infinite, false);

        InitializeTrayIcon();
        StartPolling();
        if (requestedWindow)
            ShowMonitor();
    }

    private static void SignalEvent(string name)
    {
        if (EventWaitHandle.TryOpenExisting(name, out var request))
        {
            using (request)
                request.Set();
        }
    }

    private void StartDeviceWatchdog()
    {
        watchdogMutex = new Mutex(false, WatchdogMutexName, out bool created);
        if (!created)
        {
            watchdogMutex.Dispose();
            watchdogMutex = null;
            Shutdown();
            return;
        }

        try
        {
            holdsWatchdogMutex = watchdogMutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            holdsWatchdogMutex = true;
        }

        watchdogShutdown = new EventWaitHandle(false, EventResetMode.AutoReset, WatchdogShutdownName);
        watchdogShutdownListener = ThreadPool.RegisterWaitForSingleObject(watchdogShutdown,
            (_, _) => Dispatcher.BeginInvoke(() => Shutdown()), null, Timeout.Infinite, false);

        watchdogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
        watchdogTimer.Tick += (_, _) => WatchControllerConnection();
        WatchControllerConnection();
        watchdogTimer.Start();
    }

    private void WatchControllerConnection()
    {
        bool connected;
        try
        {
            connected = DeviceList.Local.GetHidDevices(0x054c)
                .Any(InputOne.MainWindow.IsDualShockDevice);
        }
        catch
        {
            return;
        }

        bool monitorRunning = EventWaitHandle.TryOpenExisting(OpenRequestName, out var monitor);
        monitor?.Dispose();
        long now = Environment.TickCount64;

        if (connected)
        {
            disconnectedAt = 0;
            if (!monitorRunning && now - lastLaunchAttemptAt >= 5000)
            {
                lastLaunchAttemptAt = now;
                try
                {
                    string? executable = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(executable))
                        Process.Start(executable);
                }
                catch
                {
                    // Retry on the next polling cycle after the launch delay.
                }
            }
            return;
        }

        lastLaunchAttemptAt = 0;
        if (!monitorRunning)
        {
            disconnectedAt = 0;
            return;
        }

        if (disconnectedAt == 0)
            disconnectedAt = now;
        if (now - disconnectedAt >= 2500)
            SignalEvent(ShutdownRequestName);
    }

    private void StartPolling()
    {
        outputLock = new Mutex(false, @"Local\InputOne.XboxOutput");
        try
        {
            holdsOutputLock = outputLock.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            holdsOutputLock = true;
        }

        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => PollControllers();
        PollControllers();
        timer.Start();
    }

    private static bool TryShowThroughMonitor()
    {
        if (!EventWaitHandle.TryOpenExisting(OpenRequestName, out var request))
            return false;

        using (request)
        {
            if (!EventWaitHandle.TryOpenExisting(OpenResponseName, out var response))
                return false;

            using (response)
            {
                request.Set();
                return response.WaitOne(TimeSpan.FromSeconds(2));
            }
        }
    }

    internal void ApplyRemap(string devicePath, PadRemap[] mappings)
    {
        PadRemap.Save(devicePath, mappings);
        output.UpdateRemap(devicePath, mappings);
    }

    internal DualShockReader? FindReader(string devicePath) => readers.GetValueOrDefault(devicePath);

    private void PollControllers()
    {
        if (SteamControllerMode.IsSteamRunning())
        {
            if (!steamPaused)
            {
                steamPaused = true;
                output.Refresh(null, null);
                StopReaders();

            }

            if (holdsOutputLock && !controllersVisibleToSteam)
                controllersVisibleToSteam = SteamControllerMode.ExposeControllers();

            hasOtherControllers = InputOne.MainWindow.GetRawControllers(excludeDualShock: true).Length > 0;
            if (!hasOtherControllers)
            {
                window?.Close();
            }

            OutputStatus = hasOtherControllers ? "Controle direto · sem emulação" : "DualShock 4 em modo Steam";
            window?.SetOutputStatus(OutputStatus);
            return;
        }

        if (holdsOutputLock && !SteamControllerMode.RestoreControllers())
            return;

        steamPaused = false;
        controllersVisibleToSteam = false;
        hasOtherControllers = InputOne.MainWindow.GetRawControllers(excludeDualShock: true).Length > 0;

        var connected = DeviceList.Local.GetHidDevices(0x054c)
            .Where(InputOne.MainWindow.IsDualShockDevice)
            .ToDictionary(device => device.DevicePath, StringComparer.OrdinalIgnoreCase);

        foreach (var path in readers.Keys.Where(path => !connected.ContainsKey(path)).ToArray())
        {
            readers[path].Stop();
            readers.Remove(path);
        }

        foreach (var (path, device) in connected)
        {
            if (!readers.ContainsKey(path))
                readers.Add(path, new DualShockReader(device));
        }

        bool hasLiveController = readers.Values.Any(reader =>
            reader.LastReportAt is long lastReportAt && Environment.TickCount64 - lastReportAt < 3000);

        var input = readers.FirstOrDefault(entry => entry.Value.Latest is { } report &&
            Environment.TickCount64 - report.ReceivedAt < 1000);
        OutputStatus = holdsOutputLock
            ? output.Refresh(input.Key, input.Value)
            : "Saída gerenciada em outra janela";
        if (hasOtherControllers && !hasLiveController)
            OutputStatus = "Controle direto · sem emulação";
        window?.SetOutputStatus(OutputStatus);

    }

    private string OutputStatus { get; set; } = "Aguardando DualShock 4";

    private void ShowMonitor(bool resetBounds = false)
    {
        if ((steamPaused || SteamControllerMode.IsSteamRunning()) && !hasOtherControllers)
            return;

        if (window is null)
        {
            window = new MainWindow();
            window.SetOutputStatus(OutputStatus);
            window.Closed += (_, _) => window = null;
            window.Show();
        }

        else if (resetBounds)
        {
            window.RestoreOpeningBounds();
        }

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        if (!window.Activate())
        {
            window.Topmost = true;
            window.Topmost = false;
        }
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir monitor", null, (_, _) => Dispatcher.BeginInvoke(() => ShowMonitor(resetBounds: true)));
        menu.Items.Add("Sair do InputOne", null, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()));

        trayIcon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!,
            Text = "InputOne · monitor de controle",
            ContextMenuStrip = menu,
            Visible = true
        };
        trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(() => ShowMonitor(resetBounds: true));
    }

    private void StopReaders()
    {
        foreach (var reader in readers.Values)
            reader.Stop();
        readers.Clear();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        timer?.Stop();
        watchdogTimer?.Stop();
        output.Dispose();
        if (trayIcon is not null)
        {
            var menu = trayIcon.ContextMenuStrip;
            trayIcon.Visible = false;
            trayIcon.Dispose();
            menu?.Dispose();
        }
        // Steam handoff temporarily unhides the physical DS4. Restore the user's
        // original block list even when they close InputOne before Steam exits.
        SteamControllerMode.RestoreControllers();
        if (holdsOutputLock)
            outputLock?.ReleaseMutex();
        outputLock?.Dispose();
        StopReaders();
        openListener?.Unregister(null);
        shutdownListener?.Unregister(null);
        watchdogShutdownListener?.Unregister(null);
        openResponse?.Dispose();
        openRequest?.Dispose();
        shutdownRequest?.Dispose();
        watchdogShutdown?.Dispose();
        if (holdsWatchdogMutex)
            watchdogMutex?.ReleaseMutex();
        watchdogMutex?.Dispose();
        base.OnExit(e);
    }
}










