using System.Diagnostics;
using System.IO;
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
    private DispatcherTimer? timer;
    private MainWindow? window;
    private Forms.NotifyIcon? trayIcon;
    private UpdateInfo? updateAvailable;
    private Forms.ToolStripMenuItem? updateMenuItem;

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

        int updateHelperIndex = Array.IndexOf(e.Args, "--install-update");
        if (updateHelperIndex >= 0)
        {
            RunUpdateHelper(e.Args.Skip(updateHelperIndex + 1).ToArray());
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
            Shutdown();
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
        _ = CheckForUpdatesAsync();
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
            if (updateAvailable is not null && !IsUpdateDismissed(updateAvailable))
                window.OfferUpdate(updateAvailable);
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
        updateMenuItem = new Forms.ToolStripMenuItem("Verificar atualizações", null,
            (_, _) => Dispatcher.BeginInvoke(() => _ = CheckForUpdatesAsync(showResult: true)));
        menu.Items.Add(updateMenuItem);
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

    private async Task CheckForUpdatesAsync(bool showResult = false)
    {
        try
        {
            var found = await UpdateService.CheckForUpdateAsync();
            if (found is not null)
                updateAvailable = found;
            else if (found is null)
                updateAvailable = null;

            if (updateMenuItem is not null)
                updateMenuItem.Text = updateAvailable is null
                    ? "Verificar atualizações"
                    : $"Atualização disponível · v{updateAvailable.Version}";

            if (updateAvailable is not null && window is not null
                && (showResult || !IsUpdateDismissed(updateAvailable)))
                window.OfferUpdate(updateAvailable);
            else if (showResult && updateAvailable is not null && window is null)
                ShowMonitor();
            else if (showResult && updateAvailable is null)
                Forms.MessageBox.Show("Você já está usando a versão mais recente do InputOne.", "InputOne",
                    Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            if (showResult)
                Forms.MessageBox.Show($"Não foi possível verificar atualizações.\n{ex.Message}", "InputOne",
                    Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
        }
    }

    private static bool IsUpdateDismissed(UpdateInfo update) => string.Equals(
        Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\InputOne", "DismissedUpdate", null) as string,
        update.Tag, StringComparison.OrdinalIgnoreCase);

    internal void StartUpdate(string installerPath)
    {
        string installedExe = Environment.ProcessPath
            ?? throw new InvalidOperationException("Não foi possível localizar o InputOne instalado.");
        string helperPath = Path.Combine(Path.GetTempPath(), $"InputOne-Update-{Guid.NewGuid():N}.exe");
        File.Copy(installedExe, helperPath);
        var start = new ProcessStartInfo(helperPath) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--install-update");
        start.ArgumentList.Add(installerPath);
        start.ArgumentList.Add(installedExe);
        _ = Process.Start(start) ?? throw new InvalidOperationException("Não foi possível iniciar o instalador.");
        SignalEvent(ShutdownRequestName);
        SignalEvent(WatchdogShutdownName);
        Shutdown();
    }

    private void RunUpdateHelper(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[0]) || !File.Exists(args[1]))
        {
            Shutdown();
            return;
        }

        string installer = args[0];
        string installedExe = args[1];
        for (int attempt = 0; attempt < 60; attempt++)
        {
            bool appStillRunning = Process.GetProcessesByName("InputOne").Any();
            if (!appStillRunning)
                break;
            Thread.Sleep(500);
        }

        try
        {
            using var setup = Process.Start(new ProcessStartInfo(installer)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="
            });
            setup?.WaitForExit();
        }
        catch
        {
            // If UAC is cancelled or installation fails, restart the existing version.
        }

        try
        {
            Process.Start(new ProcessStartInfo(installedExe)
            {
                UseShellExecute = false,
                Arguments = "--show"
            });
        }
        catch { }
        Shutdown();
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
        openResponse?.Dispose();
        openRequest?.Dispose();
        shutdownRequest?.Dispose();
        base.OnExit(e);
    }
}










