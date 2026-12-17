using System.Diagnostics;
using System.IO;
using Nefarius.Drivers.HidHide;
using Nefarius.Drivers.HidHide.Exceptions;
using Nefarius.Utilities.DeviceManagement.Exceptions;
using Nefarius.Utilities.DeviceManagement.PnP;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;

namespace InputOne;

internal sealed class VirtualXboxOutput : IDisposable
{
    private readonly object gate = new();
    private ViGEmClient? client;
    private IXbox360Controller? target;
    private DualShockReader? source;
    private XboxReport? previousReport;
    private string? sourcePath;
    private PadRemap[] remaps = [];
    private uint remapPressed;

    public string Refresh(string? devicePath, DualShockReader? reader)
    {
        // PnP and HidHide queries can block. Keep them off the report submission lock.
        string? isolationIssue = devicePath is not null && reader?.Latest is not null
            ? GetIsolationIssue(devicePath)
            : "Aguardando DualShock 4";

        lock (gate)
        {
            if (devicePath is null || reader?.Latest is null)
            {
                StopOutput();
                return "Aguardando DualShock 4";
            }

            if (isolationIssue is not null)
            {
                StopOutput();
                return isolationIssue;
            }

            try
            {
                client ??= new ViGEmClient();
                if (!ReferenceEquals(source, reader) || target is null)
                {
                    StopOutput();
                    target = client.CreateXbox360Controller();
                    target.AutoSubmitReport = false;
                    target.Connect();
                    // ViGEmBus ignores an initial all-zero report as a duplicate.
                    // Prime the report cache with one count, then center the stick.
                    Submit(default(XboxReport) with { LeftX = 1 });
                    Submit(default);
                    source = reader;
                    sourcePath = devicePath;
                    remaps = PadRemap.Load(devicePath);
                    remapPressed = 0;
                    reader.ReportReceived += OnReport;
                    if (reader.Latest is { } initialReading)
                        SendReading(initialReading);
                }
                return "Xbox 360 virtual ativo";
            }
            catch (VigemBusNotFoundException)
            {
                StopOutput();
                return "ViGEmBus não instalado";
            }
            catch (Exception error) when (IsViGEmError(error))
            {
                StopOutput();
                client?.Dispose();
                client = null;
                return "Falha ao iniciar o controle virtual";
            }
        }
    }

    private static string? GetIsolationIssue(string devicePath)
    {
        try
        {
            return CheckIsolation(devicePath);
        }
        catch (HidHideException)
        {
            return "HidHide indisponível";
        }
        catch (PnPDeviceNotFoundException)
        {
            return "DualShock 4 fora do isolamento";
        }
    }

    private static string? CheckIsolation(string devicePath)
    {
        var competingApps = Process.GetProcessesByName("DS4Windows");
        foreach (var process in competingApps)
            process.Dispose();
        if (competingApps.Length > 0)
            return "Feche o DS4Windows para emular";

        var filter = new HidHideControlService();
        string? instance = PnPDevice.GetInstanceIdFromInterfaceId(devicePath);
        if (!filter.IsActive)
            return "Emulação pausada · HidHide desativado";

        if (filter.IsAppListInverted)
            return "Desative a lista invertida no HidHide";

        if (string.IsNullOrWhiteSpace(instance))
            return "Não foi possível identificar o controle no HidHide";

        // Configure the minimum isolation required for a single physical pad.
        string? appPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(appPath))
            return "Não foi possível identificar o InputOne no HidHide";

        // Add-only operations preserve entries created by other controller apps.
        HidHideConfiguration.Ensure(filter, instance, appPath);

        var applications = filter.ApplicationPaths;
        if (applications.Any(path => Path.GetFileName(path).Equals("steam.exe", StringComparison.OrdinalIgnoreCase)))
            return "Retire o Steam da lista do HidHide";

        return null;
    }

    private void OnReport(DualShockReader sender, DualShockReading? reading)
    {
        lock (gate)
        {
            if (!ReferenceEquals(source, sender))
                return;

            if (reading is null)
            {
                StopOutput();
                return;
            }

            try
            {
                SendReading(reading);
            }
            catch (Exception error) when (IsViGEmError(error))
            {
                StopOutput();
            }
        }
    }

    internal void UpdateRemap(string devicePath, PadRemap[] mappings)
    {
        lock (gate)
        {
            if (!string.Equals(sourcePath, devicePath, StringComparison.OrdinalIgnoreCase))
                return;

            remaps = mappings;
            remapPressed = 0;
            if (source?.Latest is { } reading)
            {
                try
                {
                    SendReading(reading);
                }
                catch (Exception error) when (IsViGEmError(error))
                {
                    StopOutput();
                }
            }
        }
    }

    private void SendReading(DualShockReading reading)
    {
        var report = XboxReport.FromDualShock(reading);
        report = PadRemap.ApplyAll(report, (reading.Buttons & (1 << (int)PadButton.Touchpad)) != 0, remaps, ref remapPressed);
        Submit(report, reading.ReadAt);
    }

    private void Submit(XboxReport report, long readAt = 0)
    {
        if (target is null || report == previousReport)
            return;

        target.ButtonState = report.Buttons;
        target.LeftThumbX = report.LeftX;
        target.LeftThumbY = report.LeftY;
        target.RightThumbX = report.RightX;
        target.RightThumbY = report.RightY;
        target.LeftTrigger = report.LeftTrigger;
        target.RightTrigger = report.RightTrigger;
        target.SubmitReport();
        if (readAt != 0)
            LatencyTrace.Output(readAt, System.Diagnostics.Stopwatch.GetTimestamp(), report.Buttons);
        previousReport = report;
    }

    private static bool IsViGEmError(Exception error) =>
        error.GetType().Namespace == typeof(VigemBusNotFoundException).Namespace;

    private void StopOutput()
    {
        if (source is not null)
            source.ReportReceived -= OnReport;
        source = null;
        sourcePath = null;
        remaps = [];
        remapPressed = 0;

        if (target is { } attached)
        {
            try
            {
                Submit(default);
            }
            catch (Exception error) when (IsViGEmError(error))
            {
                // Disconnection still needs to be attempted if the neutral report failed.
            }

            try
            {
                attached.Disconnect();
            }
            catch (Exception error) when (IsViGEmError(error))
            {
                // Disposing the bus client also releases all its targets.
                client?.Dispose();
                client = null;
            }
        }
        target = null;
        previousReport = null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            StopOutput();
            client?.Dispose();
            client = null;
        }
    }
}









