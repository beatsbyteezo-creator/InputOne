using Windows.Gaming.Input;

namespace InputOne;

internal enum ButtonIconMode
{
    Automatic,
    PlayStation,
    Xbox
}

internal static class ButtonIcons
{
    public static string Abxy(int position, bool playStation) => (position, playStation) switch
    {
        (0, true) => "□",
        (1, true) => "×",
        (2, true) => "○",
        (3, true) => "△",
        (0, false) => "X",
        (1, false) => "A",
        (2, false) => "B",
        (3, false) => "Y",
        _ => ""
    };

    public static string ForRawButton(GameControllerButtonLabel label, bool playStation, int index)
    {
        return label switch
        {
            GameControllerButtonLabel.XboxX or GameControllerButtonLabel.LetterX or GameControllerButtonLabel.Square => Abxy(0, playStation),
            GameControllerButtonLabel.XboxA or GameControllerButtonLabel.LetterA or GameControllerButtonLabel.Cross => Abxy(1, playStation),
            GameControllerButtonLabel.XboxB or GameControllerButtonLabel.LetterB or GameControllerButtonLabel.Circle => Abxy(2, playStation),
            GameControllerButtonLabel.XboxY or GameControllerButtonLabel.LetterY or GameControllerButtonLabel.Triangle => Abxy(3, playStation),
            GameControllerButtonLabel.XboxLeftBumper or GameControllerButtonLabel.LeftBumper or GameControllerButtonLabel.Left1 => playStation ? "L1" : "LB",
            GameControllerButtonLabel.XboxRightBumper or GameControllerButtonLabel.RightBumper or GameControllerButtonLabel.Right1 => playStation ? "R1" : "RB",
            GameControllerButtonLabel.XboxLeftTrigger or GameControllerButtonLabel.LeftTrigger or GameControllerButtonLabel.Left2 => playStation ? "L2" : "LT",
            GameControllerButtonLabel.XboxRightTrigger or GameControllerButtonLabel.RightTrigger or GameControllerButtonLabel.Right2 => playStation ? "R2" : "RT",
            GameControllerButtonLabel.XboxLeftStickButton or GameControllerButtonLabel.LeftStickButton => playStation ? "L3" : "LS",
            GameControllerButtonLabel.XboxRightStickButton or GameControllerButtonLabel.RightStickButton => playStation ? "R3" : "RS",
            GameControllerButtonLabel.XboxUp or GameControllerButtonLabel.Up => "↑",
            GameControllerButtonLabel.XboxDown or GameControllerButtonLabel.Down => "↓",
            GameControllerButtonLabel.XboxLeft or GameControllerButtonLabel.Left => "←",
            GameControllerButtonLabel.XboxRight or GameControllerButtonLabel.Right => "→",
            GameControllerButtonLabel.XboxBack or GameControllerButtonLabel.XboxView
                or GameControllerButtonLabel.Back or GameControllerButtonLabel.View
                or GameControllerButtonLabel.Select or GameControllerButtonLabel.Share => playStation ? "Share" : "◫",
            GameControllerButtonLabel.XboxStart or GameControllerButtonLabel.XboxMenu
                or GameControllerButtonLabel.Start or GameControllerButtonLabel.Options
                or GameControllerButtonLabel.Menu => playStation ? "Options" : "☰",
            _ => $"Botão {index + 1}"
        };
    }
}
