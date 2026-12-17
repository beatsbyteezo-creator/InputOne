using System.Buffers.Binary;
using System.IO;
using HidSharp;

namespace InputOne;

internal sealed class DualShockReader
{
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task worker;
    private DualShockReading? latest;
    private long lastReportAt = long.MinValue;

    public event Action<DualShockReader, DualShockReading?>? ReportReceived;

    public DualShockReading? Latest => Volatile.Read(ref latest);
    public long? LastReportAt
    {
        get
        {
            long timestamp = Interlocked.Read(ref lastReportAt);
            return timestamp == long.MinValue ? null : timestamp;
        }
    }

    public DualShockReader(HidDevice device)
    {
        worker = Task.Run(() => Run(device, cancellation.Token));
    }

    public void Stop()
    {
        cancellation.Cancel();
        _ = worker.ContinueWith(_ => cancellation.Dispose(), TaskScheduler.Default);
    }

    private void Run(HidDevice device, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (device.TryOpen(out var stream))
                {
                    using (stream)
                    {
                        stream.ReadTimeout = 1000;
                        var buffer = new byte[device.GetMaxInputReportLength()];
                        while (!token.IsCancellationRequested)
                        {
                            int count = stream.Read(buffer, 0, buffer.Length);
                            if (count == 0)
                                break;

                            long readAt = LatencyTrace.ReadTimestamp();
                            var reading = Parse(buffer.AsSpan(0, count), readAt);
                            if (reading is not null)
                            {
                                Interlocked.Exchange(ref lastReportAt, reading.ReceivedAt);
                                Volatile.Write(ref latest, reading);
                                ReportReceived?.Invoke(this, reading);
                                LatencyTrace.Hid(readAt);
                            }
                        }
                    }
                }
            }
            catch (TimeoutException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            Volatile.Write(ref latest, null);
            ReportReceived?.Invoke(this, null);
            token.WaitHandle.WaitOne(250);
        }
    }

    public static DualShockReading? Parse(ReadOnlySpan<byte> report, long readAt = 0)
    {
        if (report.Length < 10)
            return null;

        // Windows HID reads can pad Bluetooth packets to the largest report size.
        const int bluetoothReportLength = 78;
        int offset;
        switch (report[0])
        {
            case 0x01:
                offset = 1;
                break;
            case 0x11 when report.Length >= bluetoothReportLength && HasValidChecksum(report[..bluetoothReportLength]):
                offset = 3;
                break;
            default:
                return null;
        }

        var state = report[offset..];
        int hat = state[4] & 15;
        if (hat > 8)
            return null;

        int buttons = (state[4] >> 4) | (state[5] << 4) | ((state[6] & 3) << 12);
        return new DualShockReading(buttons, hat,
            [state[0], state[1], state[2], state[3], state[7], state[8]], Environment.TickCount64, readAt);
    }

    private static bool HasValidChecksum(ReadOnlySpan<byte> report)
    {
        uint crc = 0xffffffff;
        crc = AddChecksumByte(crc, 0xa1);
        foreach (byte value in report[..^4])
            crc = AddChecksumByte(crc, value);
        return ~crc == BinaryPrimitives.ReadUInt32LittleEndian(report[^4..]);
    }

    private static uint AddChecksumByte(uint crc, byte value)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        return crc;
    }
}

internal sealed record DualShockReading(int Buttons, int Hat, byte[] Axes, long ReceivedAt, long ReadAt = 0);





