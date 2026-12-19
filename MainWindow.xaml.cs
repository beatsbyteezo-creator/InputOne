using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media.Effects;
using Microsoft.Win32;
using System.Windows.Threading;
using HidSharp;
using Windows.Gaming.Input;

namespace InputOne;

public partial class MainWindow : Window
{
    private const string SettingsKey = @"HKEY_CURRENT_USER\Software\InputOne";
    private ButtonIconMode iconMode;
    private PadRemap[] savedRemaps = [];
    private readonly Dictionary<PadButton, PadRemap> draftRemaps = [];
    private sealed record MappingOption(PadButton Button, string Label)
    {
        public override string ToString() => Label;
    }
    private sealed record MappingRow(PadRemap Rule, string Caption)
    {
        public string RemoveLabel => $"Remover {Caption}";
    }
    private static readonly string[] MappingLabels =
        ["Quadrado", "Cruz", "Círculo", "Triângulo", "L1", "R1", "L2", "R2", "Share", "Options",
         "L3", "R3", "PS", "Clique do touchpad", "Direcional ↑", "Direcional →", "Direcional ↓", "Direcional ←"];
    private static readonly string[] DualShockAxes =
        ["Esquerdo X", "Esquerdo Y", "Direito X", "Direito Y", "Gatilho L2", "Gatilho R2"];
    private static readonly string[] DirectionsByHat =
        ["↑ Cima", "↗ Cima / direita", "→ Direita", "↘ Baixo / direita",
         "↓ Baixo", "↙ Baixo / esquerda", "← Esquerda", "↖ Cima / esquerda", "Centro"];
    private static readonly System.Windows.Media.Brush Active = new SolidColorBrush(Color.FromRgb(164, 237, 207));
    private static readonly System.Windows.Media.Brush ActiveText = new SolidColorBrush(Color.FromRgb(20, 47, 38));
    private static readonly System.Windows.Media.Brush Idle = new SolidColorBrush(Color.FromRgb(17, 20, 34));
    private static readonly System.Windows.Media.Brush TileOutline = new SolidColorBrush(Color.FromRgb(47, 59, 83));
    private static readonly System.Windows.Media.Brush[] PlayStationFaceColors =
        [Brushes.Violet, Brushes.CornflowerBlue, Brushes.LightCoral, Brushes.Aquamarine];
    private static readonly System.Windows.Media.Brush[] XboxFaceColors =
        [Brushes.CornflowerBlue, Brushes.LightGreen, Brushes.LightCoral, Brushes.Khaki];
    private static readonly System.Windows.Media.Brush IdleText = new SolidColorBrush(Color.FromRgb(207, 217, 227));

    private readonly DispatcherTimer sampleTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer deviceTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private List<ControllerEntry> controllers = [];
    private ControllerEntry? selected;
    private DualShockReader? reader;
    private bool ownsReader;
    private ulong? bluetoothAddress;
    private bool disconnecting;
    private bool[] buttonValues = [];
    private GameControllerSwitchPosition[] directionValues = [];
    private double[] axisValues = [];
    private DualShockReading? displayedReading;
    private UpdateInfo? pendingUpdate;
    private CancellationTokenSource? updateCancellation;

    public MainWindow()
    {
        InitializeComponent();
        RestoreOpeningBounds();
        var options = Enum.GetValues<PadButton>()
            .Select(button => new MappingOption(button, MappingLabels[(int)button])).ToArray();
        MapFrom.DisplayMemberPath = nameof(MappingOption.Label);
        MapTo.DisplayMemberPath = nameof(MappingOption.Label);
        MapFrom.ItemsSource = options;
        MapTo.ItemsSource = options.Where(option => option.Button != PadButton.Touchpad).ToArray();
        SourceInitialized += (_, _) =>
        {
            int enabled = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref enabled, sizeof(int));
        };
        iconMode = (int)(Registry.GetValue(SettingsKey, "ButtonIcons", 0) ?? 0) switch
        {
            1 => ButtonIconMode.PlayStation,
            2 => ButtonIconMode.Xbox,
            _ => ButtonIconMode.Automatic
        };
        IconMode.ItemsSource = new[] { "Automático", "PlayStation", "Xbox" };
        IconMode.SelectedIndex = (int)iconMode;
        sampleTimer.Tick += (_, _) => ReadController();
        deviceTimer.Tick += (_, _) => RefreshControllers();
        Loaded += (_, _) =>
        {
            RefreshControllers();
            deviceTimer.Start();
            sampleTimer.Start();
        };
        Closed += (_, _) =>
        {
            updateCancellation?.Cancel();
            deviceTimer.Stop();
            sampleTimer.Stop();
            if (ownsReader)
                reader?.Stop();
        };
    }

    internal void RestoreOpeningBounds()
    {
        const double openingWidth = 1125;
        const double openingHeight = 745;
        var workArea = SystemParameters.WorkArea;
        WindowState = WindowState.Normal;
        Width = Math.Min(openingWidth, workArea.Width);
        Height = Math.Min(openingHeight, workArea.Height);
        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Top + (workArea.Height - Height) / 2;
    }

    private static bool IsDualShock(int vendorId, int productId) =>
        vendorId == 0x054c && productId is 0x05c4 or 0x09cc;

    internal static bool IsDualShockDevice(HidDevice device) =>
        IsDualShock(device.VendorID, device.ProductID) && device.GetMaxInputReportLength() >= 10;

    internal static RawGameController[] GetRawControllers(bool excludeDualShock)
    {
        try
        {
            return RawGameController.RawGameControllers
                .Where(controller => !excludeDualShock
                    || !IsDualShock(controller.HardwareVendorId, controller.HardwareProductId))
                .Where(controller => !VirtualDeviceFilter.IsEmulated(controller))
                .ToArray();
        }
        catch (COMException)
        {
            return [];
        }
    }

    internal void RefreshControllers()
    {
        bool dualShockPaused = ((App)Application.Current).DualShockPausedForSteam;
        var current = dualShockPaused ? new List<ControllerEntry>() : DeviceList.Local.GetHidDevices(0x054c)
            .Where(IsDualShockDevice)
            .OrderBy(device => device.DevicePath, StringComparer.OrdinalIgnoreCase)
            .Select((device, index) => new ControllerEntry(device.DevicePath,
                index == 0 ? "DualShock 4" : $"DualShock 4 · {index + 1}", device, null))
            .ToList();

        current.AddRange(GetRawControllers(excludeDualShock: dualShockPaused)
            .Where(controller => !IsDualShock(controller.HardwareVendorId, controller.HardwareProductId)
                || !current.Any(entry => entry.Hid?.ProductID == controller.HardwareProductId))
            .Select(controller => new ControllerEntry(controller.NonRoamableId, controller.DisplayName, null, controller))
            .ToArray());

        if (!controllers.Select(entry => entry.Id).SequenceEqual(current.Select(entry => entry.Id)))
        {
            var previousId = selected?.Id;
            controllers = current;
            Devices.ItemsSource = controllers;
            Devices.SelectedItem = controllers.FirstOrDefault(entry => entry.Id == previousId)
                ?? controllers.FirstOrDefault();
        }

        Devices.IsEnabled = controllers.Count > 0;
        if (!Devices.IsEnabled)
            SetStatus("Nenhum controle", "Conecte por USB ou Bluetooth.");
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private void IconModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IconMode.SelectedIndex < 0)
            return;

        var choice = (ButtonIconMode)IconMode.SelectedIndex;
        if (choice != iconMode)
        {
            iconMode = choice;
            Registry.SetValue(SettingsKey, "ButtonIcons", (int)iconMode);
        }

        RefreshIcons();
    }

    private void RefreshIcons()
    {
        if (selected?.Hid is not null)
        {
            for (int index = 0; index < FaceButtons.Children.Count; index++)
            {
                var glyph = (TextBlock)((Border)FaceButtons.Children[index]).Child;
                bool playStationIcons = iconMode != ButtonIconMode.Xbox;
                glyph.Text = ButtonIcons.Abxy(index, playStationIcons);
                if (displayedReading is null || (displayedReading.Buttons & (1 << index)) == 0)
                    glyph.Foreground = (playStationIcons ? PlayStationFaceColors : XboxFaceColors)[index];
            }
            string[] shoulderLabels = iconMode == ButtonIconMode.Xbox
                ? ["LB", "RB", "LT", "RT"]
                : ["L1", "R1", "L2", "R2"];
            for (int index = 0; index < ShoulderButtons.Children.Count; index++)
                ((TextBlock)((Border)ShoulderButtons.Children[index]).Child).Text = shoulderLabels[index];
            return;
        }

        if (selected?.Raw is not { } controller)
            return;

        bool playStation = iconMode == ButtonIconMode.PlayStation
            || (iconMode == ButtonIconMode.Automatic && controller.HardwareVendorId == 0x054c);
        for (int index = 0; index < Buttons.Children.Count; index++)
        {
            var label = controller.GetButtonLabel(index);
            var value = (TextBlock)((Border)Buttons.Children[index]).Child;
            value.Text = ButtonIcons.ForRawButton(label, playStation, index);
        }
    }

    private void DeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ownsReader)
            reader?.Stop();
        reader = null;
        ownsReader = false;
        displayedReading = null;
        selected = Devices.SelectedItem as ControllerEntry;
        bluetoothAddress = selected?.Hid is { } hid ? BluetoothDisconnect.FindAddress(hid.DevicePath) : null;
        PowerOff.Visibility = selected?.Hid is null ? Visibility.Collapsed : Visibility.Visible;
        PowerOff.ToolTip = bluetoothAddress.HasValue
            ? "Desconecta o DualShock 4 do Bluetooth."
            : "Disponível quando o DualShock 4 está conectado por Bluetooth.";
        PowerOff.IsEnabled = bluetoothAddress.HasValue && !disconnecting;
        PowerFeedback.Visibility = Visibility.Collapsed;
        if (MappingOverlay.Visibility == Visibility.Visible)
            CloseMappingEditor();
        RefreshMappingButton();
        Readings.Visibility = Visibility.Collapsed;
        Buttons.Children.Clear();
        FaceButtons.Children.Clear();
        ShoulderButtons.Children.Clear();
        Axes.Children.Clear();
        Directions.Children.Clear();

        var model = GetControllerModel(selected);
        bool hasArtwork = model != ControllerModel.Unknown;
        ControllerDrawing.SetModel(model);
        ControllerDrawing.Visibility = hasArtwork ? Visibility.Visible : Visibility.Collapsed;
        ControllerTitle.Text = model switch
        {
            ControllerModel.DualShock4 => "DualShock 4",
            ControllerModel.DualSense => "DualSense",
            ControllerModel.Xbox => "Xbox Wireless Controller",
            _ => "Botões"
        };
        GenericButtons.Visibility = selected?.Hid is null ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetRow(GenericButtons, hasArtwork ? 2 : 1);
        GenericButtons.MaxHeight = hasArtwork ? 105 : double.PositiveInfinity;
        FaceButtons.Visibility = selected?.Hid is null ? Visibility.Collapsed : Visibility.Visible;
        ShoulderReadings.Visibility = FaceButtons.Visibility;

        if (selected?.Hid is { } device)
        {
            for (int index = 0; index < 4; index++)
            {
                AddButton(FaceButtons, "");
                AddButton(ShoulderButtons, "");
                var tile = (Border)FaceButtons.Children[index];
                tile.Width = 48;
                ((TextBlock)tile.Child).FontSize = 18;
            }

            foreach (string name in DualShockAxes)
                AddAxis(name);
            reader = ((App)Application.Current).FindReader(device.DevicePath);
            ownsReader = reader is null;
            reader ??= new DualShockReader(device);
        }
        else if (selected?.Raw is { } controller)
        {
            buttonValues = new bool[controller.ButtonCount];
            axisValues = new double[controller.AxisCount];
            directionValues = new GameControllerSwitchPosition[controller.SwitchCount];
            for (var index = 0; index < buttonValues.Length; index++)
                AddButton(Buttons, $"Botão {index + 1}");
            for (var index = 0; index < axisValues.Length; index++)
                AddAxis($"Eixo {index + 1}");
            for (var index = 0; index < directionValues.Length; index++)
                AddButton(Directions, $"Direcional {index + 1}");
        }

        RefreshIcons();
        ReadController();
    }

    private void RefreshMappingButton()
    {
        var device = selected?.Hid;
        savedRemaps = device is null ? [] : PadRemap.Load(device.DevicePath);
        OpenMapping.Visibility = device is null ? Visibility.Collapsed : Visibility.Visible;
        OpenMapping.Content = savedRemaps.Length == 0 ? "Remapeamento" : $"Remapeamento · {savedRemaps.Length}";
    }

    private void OpenMappingClicked(object sender, RoutedEventArgs e)
    {
        if (selected?.Hid is null)
            return;

        draftRemaps.Clear();
        foreach (var rule in savedRemaps)
            draftRemaps.Add(rule.Source, rule);

        Dashboard.IsEnabled = false;
        Dashboard.Effect = new BlurEffect { Radius = 9 };
        MappingOverlay.Visibility = Visibility.Visible;
        MappedDeviceLabel.Text = selected.Label;
        MapFrom.SelectedIndex = -1;
        MapTo.SelectedIndex = -1;
        RefreshDraft();
        MapFrom.Focus();
    }

    private void CloseMappingEditor()
    {
        MappingOverlay.Visibility = Visibility.Collapsed;
        Dashboard.Effect = null;
        Dashboard.IsEnabled = true;
        if (OpenMapping.IsVisible)
            OpenMapping.Focus();
    }

    private void EditorPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && UpdateOverlay.Visibility == Visibility.Visible)
        {
            UpdateLaterClicked(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Escape || MappingOverlay.Visibility != Visibility.Visible
            || MapFrom.IsDropDownOpen || MapTo.IsDropDownOpen)
            return;

        CloseMappingEditor();
        e.Handled = true;
    }

    internal void OfferUpdate(UpdateInfo update)
    {
        if (MappingOverlay.Visibility == Visibility.Visible || UpdateOverlay.Visibility == Visibility.Visible)
            return;
        pendingUpdate = update;
        UpdateTitle.Text = $"InputOne {update.Version}";
        UpdateNotes.Text = update.Notes;
        UpdateStatusText.Text = "Uma nova versão está pronta para instalar.";
        UpdateProgressBar.Visibility = Visibility.Collapsed;
        InstallUpdateButton.IsEnabled = true;
        Dashboard.IsEnabled = false;
        Dashboard.Effect = new BlurEffect { Radius = 9 };
        UpdateOverlay.Visibility = Visibility.Visible;
    }

    private void UpdateLaterClicked(object sender, RoutedEventArgs e)
    {
        updateCancellation?.Cancel();
        UpdateOverlay.Visibility = Visibility.Collapsed;
        Dashboard.Effect = null;
        Dashboard.IsEnabled = true;
        if (pendingUpdate is not null)
            Microsoft.Win32.Registry.SetValue(SettingsKey, "DismissedUpdate", pendingUpdate.Tag);
        pendingUpdate = null;
    }

    private async void InstallUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (pendingUpdate is null || updateCancellation is not null)
            return;
        updateCancellation = new CancellationTokenSource();
        InstallUpdateButton.IsEnabled = false;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressBar.IsIndeterminate = true;
        UpdateStatusText.Text = "Baixando instalador…";
        try
        {
            var progress = new Progress<UpdateProgress>(value =>
            {
                if (value.Total is > 0)
                {
                    UpdateProgressBar.IsIndeterminate = false;
                    UpdateProgressBar.Value = value.Received * 100d / value.Total.Value;
                    UpdateStatusText.Text = $"Baixando… {UpdateProgressBar.Value:0}%";
                }
            });
            string installer = await UpdateService.DownloadInstallerAsync(
                pendingUpdate, progress, updateCancellation.Token);
            ((App)Application.Current).StartUpdate(installer);
        }
        catch (OperationCanceledException)
        {
            UpdateStatusText.Text = "Download cancelado.";
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"Não foi possível atualizar: {ex.Message}";
        }
        finally
        {
            updateCancellation.Dispose();
            updateCancellation = null;
            InstallUpdateButton.IsEnabled = true;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private PadRemap? SelectedMapping() =>
        MapFrom.SelectedItem is MappingOption from
        && MapTo.SelectedItem is MappingOption to
        && from.Button != to.Button
            ? new PadRemap(from.Button, to.Button)
            : null;

    private void MappingSelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshMappingChoice();

    private void RefreshMappingChoice()
    {
        var selectedRule = SelectedMapping();
        bool existing = selectedRule is { } choice && draftRemaps.TryGetValue(choice.Source, out _);
        AddMapping.Content = existing ? "Atualizar regra" : "Adicionar regra";
        AddMapping.IsEnabled = selectedRule is { } rule
            && (!draftRemaps.TryGetValue(rule.Source, out var previous) || previous != rule);
    }

    private void RefreshDraft()
    {
        DraftRules.ItemsSource = draftRemaps.Values.OrderBy(rule => rule.Source)
            .Select(rule => new MappingRow(rule, $"{MappingLabels[(int)rule.Source]} → {MappingLabels[(int)rule.Destination]}"))
            .ToArray();
        EmptyMappings.Visibility = draftRemaps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RestoreMappings.IsEnabled = draftRemaps.Count != 0;
        SaveMapping.IsEnabled = !savedRemaps.OrderBy(rule => rule.Source)
            .SequenceEqual(draftRemaps.Values.OrderBy(rule => rule.Source));
        RefreshMappingChoice();
    }

    private void AddMappingClicked(object sender, RoutedEventArgs e)
    {
        if (SelectedMapping() is not { } rule)
            return;

        draftRemaps[rule.Source] = rule;
        RefreshDraft();
    }

    private void RemoveMappingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: MappingRow row })
        {
            draftRemaps.Remove(row.Rule.Source);
            RefreshDraft();
        }
    }

    private void ClearMappingClicked(object sender, RoutedEventArgs e)
    {
        draftRemaps.Clear();
        RefreshDraft();
    }

    private void CancelMappingClicked(object sender, RoutedEventArgs e) => CloseMappingEditor();

    private void SaveMappingClicked(object sender, RoutedEventArgs e)
    {
        if (selected?.Hid is not { } device)
            return;

        ((App)Application.Current).ApplyRemap(device.DevicePath, draftRemaps.Values.ToArray());
        CloseMappingEditor();
        RefreshMappingButton();
    }
    private async void PowerOffClicked(object sender, RoutedEventArgs e)
    {
        if (bluetoothAddress is not ulong address || disconnecting)
            return;

        var requestedController = selected;
        disconnecting = true;
        PowerOff.IsEnabled = false;
        PowerOff.Content = "Desligando…";
        PowerFeedback.Visibility = Visibility.Collapsed;
        try
        {
            await Task.Run(() => BluetoothDisconnect.Disconnect(address));
        }
        catch (Win32Exception)
        {
            if (ReferenceEquals(requestedController, selected) && reader?.Latest is not null)
            {
                PowerFeedback.Text = "O Windows não conseguiu desconectar o controle.";
                PowerFeedback.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            disconnecting = false;
            PowerOff.Content = "Desligar controle";
            PowerOff.IsEnabled = bluetoothAddress.HasValue;
        }
    }

    private static ControllerModel GetControllerModel(ControllerEntry? entry)
    {
        if (entry?.Hid is not null)
            return ControllerModel.DualShock4;
        if (entry?.Raw is not { } raw)
            return ControllerModel.Unknown;

        if (IsDualShock(raw.HardwareVendorId, raw.HardwareProductId))
            return ControllerModel.DualShock4;
        if (raw.HardwareVendorId == 0x054c && raw.HardwareProductId == 0x0ce6)
            return ControllerModel.DualSense;
        if (raw.HardwareVendorId == 0x045e && Gamepad.FromGameController(raw) is not null)
            return ControllerModel.Xbox;

        return ControllerModel.Unknown;
    }

    private static void AddButton(System.Windows.Controls.Panel panel, string label)
    {
        panel.Children.Add(new Border
        {
            Background = Idle,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 11, 6, 11),
            Margin = new Thickness(0, 0, 8, 8),
            Child = new TextBlock
            {
                Text = label,
                TextAlignment = TextAlignment.Center,
                FontWeight = FontWeights.SemiBold,
                Foreground = IdleText
            }
        });
    }

    private void AddAxis(string label)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var value = new TextBlock { Foreground = IdleText, TextAlignment = TextAlignment.Right };
        DockPanel.SetDock(value, Dock.Right);
        row.Children.Add(value);
        row.Children.Add(new TextBlock { Text = label, Foreground = IdleText });

        var axis = new StackPanel { Margin = new Thickness(0, 0, 0, 13) };
        axis.Children.Add(row);
        axis.Children.Add(new ProgressBar
        {
            Maximum = 1,
            Height = 5,
            Foreground = Active,
            Background = Idle,
            BorderThickness = new Thickness(0)
        });
        System.Windows.Automation.AutomationProperties.SetName(axis.Children[1], label);
        Axes.Children.Add(axis);
    }

    private static void UpdateButton(System.Windows.Controls.Panel panel, int index, bool active, string? label = null,
        System.Windows.Media.Brush? idleText = null)
    {
        var tile = (Border)panel.Children[index];
        var text = (TextBlock)tile.Child;
        tile.Background = active ? Active : Idle;
        text.Foreground = active ? ActiveText : idleText ?? IdleText;
        if (label is not null)
            text.Text = label;
    }

    private void UpdateAxis(int index, double position)
    {
        var axis = (StackPanel)Axes.Children[index];
        var value = (TextBlock)((DockPanel)axis.Children[0]).Children[0];
        var meter = (ProgressBar)axis.Children[1];
        meter.Value = position;
        value.Text = position.ToString("P0");
    }

    internal void SetOutputStatus(string status)
    {
        OutputDetail.Text = status;
        OutputDetail.Foreground = status == "Xbox 360 virtual ativo" ? Active : IdleText;
    }

    private void SetStatus(string title, string detail)
    {
        Status.Text = title;
        StatusDetail.Text = detail;
    }

    private void ShowWaiting()
    {
        Readings.Visibility = Visibility.Collapsed;
        displayedReading = null;
        SetStatus("Aguardando sinal", "Pressione um botão no controle.");
    }

    private void ShowReading(string source)
    {
        Readings.Visibility = Visibility.Visible;
        SetStatus("Leitura ativa", source);
    }

    private void ReadController()
    {
        if (reader is not null)
        {
            var reading = reader.Latest;
            if (reading is null || Environment.TickCount64 - reading.ReceivedAt > 1200)
            {
                ShowWaiting();
                return;
            }

            if (ReferenceEquals(reading, displayedReading))
                return;

            displayedReading = reading;
            ControllerDrawing.Update(reading);
            for (int index = 0; index < 4; index++)
            {
                var palette = iconMode == ButtonIconMode.Xbox ? XboxFaceColors : PlayStationFaceColors;
                UpdateButton(FaceButtons, index, (reading.Buttons & (1 << index)) != 0, idleText: palette[index]);
                UpdateButton(ShoulderButtons, index, (reading.Buttons & (1 << (index + 4))) != 0);
            }
            for (var index = 0; index < DualShockAxes.Length; index++)
                UpdateAxis(index, reading.Axes[index] / 255.0);
            ShowReading("DualShock 4 · HID direto");
        }
        else if (selected?.Raw is { } controller)
        {
            try
            {
                controller.GetCurrentReading(buttonValues, directionValues, axisValues);
            }
            catch (COMException)
            {
                ShowWaiting();
                return;
            }

            for (var index = 0; index < buttonValues.Length; index++)
                UpdateButton(Buttons, index, buttonValues[index]);
            for (var index = 0; index < axisValues.Length; index++)
                UpdateAxis(index, axisValues[index]);
            for (var index = 0; index < directionValues.Length; index++)
            {
                int direction = (int)directionValues[index];
                int hat = direction is >= 1 and <= 8 ? direction - 1 : 8;
                UpdateButton(Directions, index, hat != 8, DirectionsByHat[hat]);
            }
            ShowReading("Entrada pelo Windows");
        }
    }

    private sealed record ControllerEntry(string Id, string Label, HidDevice? Hid, RawGameController? Raw)
    {
        public override string ToString() => Label;
    }
}
















