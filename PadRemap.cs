using Microsoft.Win32;

namespace InputOne;

internal enum PadButton
{
    Square, Cross, Circle, Triangle, L1, R1, L2, R2,
    Share, Options, L3, R3, PS, Touchpad, Up, Right, Down, Left
}

internal readonly record struct PadRemap(PadButton Source, PadButton Destination)
{
    private const string SettingsKey = @"HKEY_CURRENT_USER\Software\InputOne\Remap";

    // The first 14 indexes follow the physical DS4 button bits.
    internal static readonly ushort[] XboxFlags =
        [0x4000, 0x1000, 0x2000, 0x8000, 0x0100, 0x0200, 0, 0,
         0x0020, 0x0010, 0x0040, 0x0080, 0x0400, 0, 1, 8, 2, 4];

    public static PadRemap[] Load(string devicePath)
    {
        var saved = Registry.GetValue(SettingsKey, devicePath, "") as string ?? "";
        var rules = new Dictionary<PadButton, PadRemap>();
        foreach (var item in saved.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (item.Split(':') is [var from, var to]
                && Enum.TryParse<PadButton>(from, out var source) && Enum.IsDefined(source)
                && Enum.TryParse<PadButton>(to, out var destination) && Enum.IsDefined(destination)
                && source != destination && destination != PadButton.Touchpad)
                rules[source] = new PadRemap(source, destination);
        }
        return rules.Values.ToArray();
    }

    public static void Save(string devicePath, IReadOnlyList<PadRemap> rules) =>
        Registry.SetValue(SettingsKey, devicePath, string.Join(';', rules.Select(rule => $"{rule.Source}:{rule.Destination}")));

    public static XboxReport ApplyAll(XboxReport input, bool touchpadPressed, ReadOnlySpan<PadRemap> rules, ref uint pressed)
    {
        if (rules.IsEmpty)
            return input;

        // Clear all mapped sources first. Every rule then reads the same physical report,
        // so swapping two buttons cannot chain or consume another rule's output.
        var output = input;
        foreach (var rule in rules)
        {
            output = rule.Source switch
            {
                PadButton.L2 => output with { LeftTrigger = 0 },
                PadButton.R2 => output with { RightTrigger = 0 },
                _ => output with { Buttons = (ushort)(output.Buttons & ~XboxFlags[(int)rule.Source]) }
            };
        }

        foreach (var rule in rules)
        {
            byte amount = rule.Source switch
            {
                PadButton.L2 => input.LeftTrigger,
                PadButton.R2 => input.RightTrigger,
                PadButton.Touchpad => touchpadPressed ? byte.MaxValue : (byte)0,
                _ => (input.Buttons & XboxFlags[(int)rule.Source]) != 0 ? byte.MaxValue : (byte)0
            };

            if (rule.Destination == PadButton.L2)
            {
                output = output with { LeftTrigger = Math.Max(output.LeftTrigger, amount) };
            }
            else if (rule.Destination == PadButton.R2)
            {
                output = output with { RightTrigger = Math.Max(output.RightTrigger, amount) };
            }
            else
            {
                uint bit = 1u << (int)rule.Source;
                // Hysteresis prevents a trigger held near the threshold from chattering.
                if (amount >= ((pressed & bit) != 0 ? 64 : 96))
                {
                    pressed |= bit;
                    output = output with { Buttons = (ushort)(output.Buttons | XboxFlags[(int)rule.Destination]) };
                }
                else
                {
                    pressed &= ~bit;
                }
            }
        }

        ushort buttons = output.Buttons;
        if ((buttons & 3) == 3)
            buttons &= 0xfffc;
        if ((buttons & 12) == 12)
            buttons &= 0xfff3;
        return output with { Buttons = buttons };
    }
}
