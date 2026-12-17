using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Nefarius.Drivers.HidHide;
using Nefarius.Drivers.HidHide.Exceptions;

namespace InputOne;

internal static partial class SteamControllerMode
{
    private const string SettingsKey = @"HKEY_CURRENT_USER\Software\InputOne";
    private const string ReleasedDevices = "TemporarilyVisibleForSteam";
    private static readonly int SessionId = CurrentSessionId();

    internal static bool IsSteamRunning()
    {
        var processes = Process.GetProcessesByName("steam");
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.SessionId == SessionId && !process.HasExited)
                        return true;
                }
                catch (InvalidOperationException)
                {
                    // Steam can exit between discovering its process and checking it.
                }
            }

            return false;
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static int CurrentSessionId()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }

    internal static bool ExposeControllers()
    {
        try
        {
            var filter = new HidHideControlService();
            if (!filter.IsActive)
                return true;

            var blocked = filter.BlockedInstanceIds;
            var changes = blocked.Where(id => DualShockDeviceId().IsMatch(id)).ToArray();
            if (changes.Length == 0)
                return true;

            // Record the original blocks before changing the driver. A restarted
            // monitor can restore them even if it was interrupted mid-transition.
            var restore = ReadRestoreList().Union(changes, StringComparer.OrdinalIgnoreCase).ToArray();
            WriteRestoreList(restore);
            foreach (var instanceId in changes)
                filter.RemoveBlockedInstanceId(instanceId);

            return true;
        }
        catch (HidHideException)
        {
            return false;
        }
    }

    internal static bool RestoreControllers()
    {
        var restore = ReadRestoreList();
        if (restore.Length == 0)
            return true;

        try
        {
            var filter = new HidHideControlService();
            var blocked = filter.BlockedInstanceIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var instanceId in restore)
            {
                if (!blocked.Contains(instanceId))
                    filter.AddBlockedInstanceId(instanceId);
            }

            WriteRestoreList([]);
            return true;
        }
        catch (HidHideException)
        {
            return false;
        }
    }

    private static string[] ReadRestoreList() =>
        (Registry.GetValue(SettingsKey, ReleasedDevices, Array.Empty<string>()) as string[] ?? [])
            .Where(id => DualShockDeviceId().IsMatch(id)).ToArray();

    private static void WriteRestoreList(string[] instances) =>
        Registry.SetValue(SettingsKey, ReleasedDevices, instances, RegistryValueKind.MultiString);

    [GeneratedRegex(@"^HID\\[^\\]*(?:VID_054C&PID_|VID&0002054C_PID&)(?:05C4|09CC)(?=[&\\])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DualShockDeviceId();
}
