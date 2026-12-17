using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace InputOne;

internal static class LatencyTrace
{
    private readonly record struct Sample(char Stage, long Start, long End, int Value);
    private static readonly ConcurrentQueue<Sample> Samples = new();
    private static volatile bool enabled;

    public static void Start()
    {
        var path = Path.Combine(Path.GetTempPath(), $"InputOne-latency-{Environment.ProcessId}.csv");

        File.WriteAllText(path, $"Stage,Start,End,Value\nF,0,{Stopwatch.Frequency},0\n");
        enabled = true;
        new Thread(ObserveXInput) { IsBackground = true, Name = "XInput latency sampler" }.Start();
        _ = Task.Run(async () =>
        {
            var timer = Stopwatch.StartNew();
            do
            {
                await Task.Delay(500);
                enabled = timer.Elapsed < TimeSpan.FromSeconds(90);
                using var writer = File.AppendText(path);
                while (Samples.TryDequeue(out var row))
                    writer.WriteLine($"{row.Stage},{row.Start},{row.End},{row.Value}");
            } while (enabled || !Samples.IsEmpty);
        });
    }

    public static long ReadTimestamp() => enabled ? Stopwatch.GetTimestamp() : 0;

    public static void Hid(long now)
    {
        if (enabled && now != 0)
            Samples.Enqueue(new Sample('H', now, now, 0));
    }

    public static void Output(long read, long submitted, ushort buttons)
    {
        if (enabled)
            Samples.Enqueue(new Sample('S', read, submitted, buttons));
    }

    private static void ObserveXInput()
    {
        var last = new int[] { -1, -1, -1, -1 };
        var lastPoll = new long[4];
        bool precise = timeBeginPeriod(1) == 0;
        try
        {
            while (enabled)
            {
                for (uint slot = 0; slot < last.Length; slot++)
                {
                    long before = Stopwatch.GetTimestamp();
                    int buttons = XInputGetState(slot, out var report) == 0 ? report.Buttons : -1;
                    long after = Stopwatch.GetTimestamp();
                    if (buttons != last[slot])
                    {
                        Samples.Enqueue(new Sample('X', lastPoll[slot] == 0 ? before : lastPoll[slot], after, buttons));
                        last[slot] = buttons;
                    }
                    lastPoll[slot] = after;
                }
                Thread.Sleep(1);
            }
        }
        finally
        {
            if (precise)
                timeEndPeriod(1);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint slot, out State state);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint period);
}


