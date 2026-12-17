using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace InputOne;

internal enum ControllerModel
{
    Unknown,
    DualShock4,
    DualSense,
    Xbox
}

public partial class ControllerArtwork : System.Windows.Controls.UserControl
{
    private static readonly System.Windows.Media.Brush Highlight = new SolidColorBrush(Color.FromRgb(117, 255, 223));
    private readonly Dictionary<int, Ellipse> buttons = [];
    private readonly List<Ellipse> directions = [];
    private ControllerModel model;

    public ControllerArtwork()
    {
        InitializeComponent();
    }

    internal void SetModel(ControllerModel next)
    {
        if (next == model)
        {
            foreach (var indicator in buttons.Values.Concat(directions))
                indicator.Opacity = 0;
            return;
        }

        model = next;
        foreach (var indicator in buttons.Values.Concat(directions))
            Surface.Children.Remove(indicator);
        buttons.Clear();
        directions.Clear();

        if (next == ControllerModel.Unknown)
        {
            Artwork.Source = null;
            return;
        }

        var (asset, name) = next switch
        {
            ControllerModel.DualShock4 => ("dualshock4", "DualShock 4"),
            ControllerModel.DualSense => ("dualsense", "DualSense"),
            ControllerModel.Xbox => ("xbox", "Xbox Wireless Controller"),
            _ => throw new ArgumentOutOfRangeException(nameof(next))
        };

        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/InputOne;component/Assets/Controllers/{asset}.png");
        image.DecodePixelWidth = 1320;
        image.EndInit();
        Artwork.Source = image;
        AutomationProperties.SetName(Artwork, $"Ilustração do {name}");

        if (next == ControllerModel.DualShock4)
        {
            // Shoulder buttons are shown separately because the front art hides them.
            buttons.Add(0, AddIndicator(1129, 321, 102)); // Quadrado
            buttons.Add(1, AddIndicator(1226, 421, 102)); // Cruz
            buttons.Add(2, AddIndicator(1319, 320, 102)); // Círculo
            buttons.Add(3, AddIndicator(1225, 220, 102)); // Triângulo
            buttons.Add(8, AddIndicator(490, 198, 62)); // Share
            buttons.Add(9, AddIndicator(1044, 198, 62)); // Options
            buttons.Add(10, AddIndicator(538, 535, 172)); // L3
            buttons.Add(11, AddIndicator(995, 535, 172)); // R3
            buttons.Add(12, AddIndicator(769, 537, 80)); // PS
            buttons.Add(13, AddIndicator(769, 248, 122)); // Touchpad
            directions.Add(AddIndicator(316, 245, 66)); // Cima
            directions.Add(AddIndicator(401, 325, 66)); // Direita
            directions.Add(AddIndicator(316, 404, 66)); // Baixo
            directions.Add(AddIndicator(233, 325, 66)); // Esquerda
        }
    }

    internal void Update(DualShockReading reading)
    {
        if (model != ControllerModel.DualShock4)
            return;

        foreach (var (bit, indicator) in buttons)
            indicator.Opacity = (reading.Buttons & (1 << bit)) != 0 ? 1 : 0;

        for (int index = 0; index < directions.Count; index++)
        {
            int distance = (reading.Hat - index * 2 + 8) % 8;
            directions[index].Opacity = reading.Hat != 8 && distance is 0 or 1 or 7 ? 1 : 0;
        }
    }

    private Ellipse AddIndicator(double x, double y, double diameter)
    {
        var indicator = new Ellipse
        {
            Stroke = Highlight,
            StrokeThickness = 7,
            Width = diameter,
            Height = diameter,
            Opacity = 0,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(indicator, x - diameter / 2);
        Canvas.SetTop(indicator, y - diameter / 2);
        Surface.Children.Add(indicator);
        return indicator;
    }
}

