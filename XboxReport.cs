namespace InputOne;

internal readonly record struct XboxReport(ushort Buttons, short LeftX, short LeftY, short RightX,
    short RightY, byte LeftTrigger, byte RightTrigger)
{
    private static readonly ushort[] HatFlags = [1, 9, 8, 10, 2, 6, 4, 5, 0];

    public static XboxReport FromDualShock(DualShockReading reading)
    {
        ushort buttons = HatFlags[reading.Hat];
        for (int index = 0; index <= (int)PadButton.Touchpad; index++)
        {
            if ((reading.Buttons & (1 << index)) != 0)
                buttons |= PadRemap.XboxFlags[index];
        }

        var axes = reading.Axes;
        return new XboxReport(buttons, ConvertStick(axes[0]), ConvertStick(axes[1], invert: true),
            ConvertStick(axes[2]), ConvertStick(axes[3], invert: true),
            ConvertTrigger(axes[4]), ConvertTrigger(axes[5]));
    }

    private static short ConvertStick(byte value, bool invert = false)
    {
        const int center = 128;
        const int deadzone = 4;
        int distance = value - center;
        if (Math.Abs(distance) <= deadzone)
            return 0;

        int range = (distance < 0 ? center : byte.MaxValue - center) - deadzone;
        int magnitude = (Math.Abs(distance) - deadzone) * short.MaxValue / range;
        return (short)((distance < 0 ^ invert) ? -magnitude : magnitude);
    }

    private static byte ConvertTrigger(byte value) => value <= 4 ? (byte)0 : value;
}


