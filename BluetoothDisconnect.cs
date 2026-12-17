using Win32Exception = System.ComponentModel.Win32Exception;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using Nefarius.Utilities.DeviceManagement.Exceptions;
using Nefarius.Utilities.DeviceManagement.PnP;

namespace InputOne;

internal static partial class BluetoothDisconnect
{
    private const uint DisconnectDeviceIoctl = 0x0041000c;

    internal static ulong? FindAddress(string hidPath)
    {
        try
        {
            var hid = PnPDevice.GetDeviceByInterfaceId(hidPath);
            return AddressFromParent(hid?.Parent?.InstanceId);
        }
        catch (ConfigManagerException)
        {
            return null;
        }
        catch (PnPDeviceNotFoundException)
        {
            return null;
        }
    }

    internal static ulong? AddressFromParent(string? parentId)
    {
        if (parentId is null)
            return null;

        var match = BluetoothParent().Match(parentId);
        return match.Success
            && ulong.TryParse(match.Groups[1].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong address)
            && address != 0
            ? address : null;
    }

    [GeneratedRegex(@"^BTHENUM\\[^\\]+\\[^\\]*&([0-9a-f]{12})_[0-9a-f]+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BluetoothParent();

    internal static void Disconnect(ulong address)
    {
        var search = new RadioSearch { Size = (uint)Marshal.SizeOf<RadioSearch>() };
        nint finder = BluetoothFindFirstRadio(ref search, out var radio);
        if (finder == 0)
        {
            int error = Marshal.GetLastWin32Error();
            radio?.Dispose();
            throw new Win32Exception(error);
        }

        try
        {
            int error;
            do
            {
                using (radio)
                {
                    if (DeviceIoControl(radio, DisconnectDeviceIoctl, ref address, sizeof(ulong),
                        0, 0, out _, 0))
                        return;
                    error = Marshal.GetLastWin32Error();
                }
            } while (BluetoothFindNextRadio(finder, out radio));

            radio?.Dispose();
            throw new Win32Exception(error);
        }
        finally
        {
            BluetoothFindRadioClose(finder);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RadioSearch
    {
        public uint Size;
    }

    [DllImport("bthprops.cpl", ExactSpelling = true, SetLastError = true)]
    private static extern nint BluetoothFindFirstRadio(ref RadioSearch search, out SafeFileHandle radio);

    [DllImport("bthprops.cpl", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextRadio(nint finder, out SafeFileHandle radio);

    [DllImport("bthprops.cpl", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindRadioClose(nint finder);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle radio, uint operation, ref ulong address,
        int inputSize, nint output, int outputSize, out uint bytesReturned, nint overlapped);
}

