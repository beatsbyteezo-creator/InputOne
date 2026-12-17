using HidSharp;
using Nefarius.Utilities.DeviceManagement.Exceptions;
using Nefarius.Utilities.DeviceManagement.PnP;
using Windows.Gaming.Input;

namespace InputOne;

internal static class VirtualDeviceFilter
{
    internal static bool IsEmulated(RawGameController controller)
    {
        if (controller.HardwareVendorId != 0x045e || controller.HardwareProductId != 0x028e)
            return false;

        // WinRT exposes an opaque controller ID. Only hide this VID/PID group when
        // every matching HID interface belongs to ViGEm. A real Xbox 360 shares these IDs.
        var devices = DeviceList.Local.GetHidDevices(controller.HardwareVendorId, controller.HardwareProductId).ToArray();
        return devices.Length != 0 && devices.All(device => IsOnVirtualBus(device.DevicePath));
    }

    private static bool IsOnVirtualBus(string interfacePath)
    {
        try
        {
            for (IPnPDevice? node = PnPDevice.GetDeviceByInterfaceId(interfacePath);
                 node is not null; node = node.Parent)
            {
                var service = node.GetProperty<string>(DevicePropertyKey.Device_Service);
                if (string.Equals(service, "ViGEmBus", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch (ConfigManagerException) { }
        catch (PnPDeviceNotFoundException) { }

        return false;
    }
}
