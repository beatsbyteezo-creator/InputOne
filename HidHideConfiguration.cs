using Microsoft.Win32;
using Nefarius.Drivers.HidHide;

namespace InputOne;

internal static class HidHideConfiguration
{
    private const string SettingsKey = @"HKEY_CURRENT_USER\Software\InputOne";
    private const string AddedDevicesValue = "HidHideAddedDevices";
    private const string AddedApplicationValue = "HidHideAddedApplication";

    internal static void Ensure(HidHideControlService filter, string instanceId, string appPath)
    {
        if (!filter.ApplicationPaths.Contains(appPath, StringComparer.OrdinalIgnoreCase))
        {
            filter.AddApplicationPath(appPath, throwIfInvalid: true);
            Registry.SetValue(SettingsKey, AddedApplicationValue, appPath, RegistryValueKind.String);
        }

        if (!filter.BlockedInstanceIds.Contains(instanceId, StringComparer.OrdinalIgnoreCase))
        {
            filter.AddBlockedInstanceId(instanceId);
            var tracked = ReadAddedDevices()
                .Append(instanceId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Registry.SetValue(SettingsKey, AddedDevicesValue, tracked, RegistryValueKind.MultiString);
        }
    }

    internal static bool RemoveAddedConfiguration()
    {
        try
        {
            var filter = new HidHideControlService();
            var blocked = filter.BlockedInstanceIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string instance in ReadAddedDevices())
            {
                if (blocked.Contains(instance))
                    filter.RemoveBlockedInstanceId(instance);
            }

            string? addedApplication = Registry.GetValue(SettingsKey, AddedApplicationValue, null) as string;
            if (!string.IsNullOrWhiteSpace(addedApplication)
                && filter.ApplicationPaths.Contains(addedApplication, StringComparer.OrdinalIgnoreCase))
                filter.RemoveApplicationPath(addedApplication);

            Registry.SetValue(SettingsKey, AddedDevicesValue, Array.Empty<string>(), RegistryValueKind.MultiString);
            Registry.SetValue(SettingsKey, AddedApplicationValue, "", RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string[] ReadAddedDevices() =>
        Registry.GetValue(SettingsKey, AddedDevicesValue, Array.Empty<string>()) as string[] ?? [];
}
