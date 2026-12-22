using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using MagnifyTBR.Models;
using MagnifyTBR.Native;
using MagnifyTBR.Services;

namespace MagnifyTBR;

public partial class MainWindow : Window
{
    private readonly App _app;
    private bool _loading = true;
    private string? _recordingTarget;

    private sealed record ComboOption<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    public MainWindow(App app)
    {
        _app = app;
        _loading = true;
        InitializeComponent();
        Icon = IconFactory.CreateWindowIcon();
        EnableLuaCommandBox.Text = "Set-ItemProperty -Path \"HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System\" -Name \"EnableLUA\" -Value 1";
        PopulateCombos();
        LoadFromSettings();
        UpdateLiveStatus();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int dark = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    private void PopulateCombos()
    {
        _loading = true;

        TrackingModeCombo.ItemsSource = new List<ComboOption<TrackingMode>>
        {
            new(TrackingMode.Proportional, "Proporcional (1:1 — cliques precisos)"),
            new(TrackingMode.Centered, "Centralizado (cursor sempre no centro)"),
            new(TrackingMode.EdgePush, "Bordas (move ao encostar nas bordas)")
        };

        var presets = new List<ComboOption<ColorFilterPreset>>();
        foreach (ColorFilterPreset preset in Enum.GetValues<ColorFilterPreset>())
        {
            presets.Add(new ComboOption<ColorFilterPreset>(preset, ColorMatrixBuilder.GetPresetDisplayName(preset)));
        }
        ColorPresetCombo.ItemsSource = presets;

        WheelModifierCombo.ItemsSource = new List<ComboOption<WheelModifierMode>>
        {
            new(WheelModifierMode.CtrlAlt, "Ctrl + Alt + Roda do Mouse"),
            new(WheelModifierMode.Win, "Win + Roda do Mouse"),
            new(WheelModifierMode.Alt, "Alt + Roda do Mouse"),
            new(WheelModifierMode.CtrlShift, "Ctrl + Shift + Roda do Mouse"),
            new(WheelModifierMode.WinAlt, "Win + Alt + Roda do Mouse")
        };

        _loading = false;
    }

    public void LoadFromSettings()
    {
        _loading = true;
        var s = _app.Settings;

        ZoomStepSlider.Value = Math.Round(s.ZoomStep * 100);
        MaxZoomSlider.Value = Math.Round(s.MaxZoom * 100);
        SmoothingCheck.IsChecked = s.BitmapSmoothing;

        SelectComboValue(TrackingModeCombo, s.TrackingMode);
        SmoothnessSlider.Value = Math.Round(s.Smoothness * 100);
        EdgeMarginSlider.Value = Math.Round(s.EdgeMarginPercent * 100);
        FollowMouseCheck.IsChecked = s.FollowMouse;
        FollowFocusCheck.IsChecked = s.FollowKeyboardFocus;
        FollowCaretCheck.IsChecked = s.FollowTextCaret;

        FilterEnabledCheck.IsChecked = s.ColorFilterEnabled;
        SelectComboValue(ColorPresetCombo, s.ColorFilter);
        BrightnessSlider.Value = Math.Round(s.Brightness * 100);
        ContrastSlider.Value = Math.Round(s.Contrast * 100);

        WheelZoomCheck.IsChecked = s.WheelZoomEnabled;
        SelectComboValue(WheelModifierCombo, s.WheelModifier);

        StartWithWindowsCheck.IsChecked = StartupService.IsEnabled();
        StartMinimizedCheck.IsChecked = s.StartMinimizedToTray;
        ShowOsdCheck.IsChecked = s.ShowOsd;
        RestoreZoomCheck.IsChecked = s.RestoreLastZoomOnStart;
        SettingsPathText.Text = $"Arquivo de configurações: {_app.SettingsPath}";

        RefreshSliderLabels();
        RefreshHotkeyButtons();
        _loading = false;
    }

    public void UpdateLiveStatus()
    {
        int pct = (int)Math.Round(_app.CurrentTargetZoom * 100);
        string filterLabel = _app.Settings.ColorFilterEnabled
            ? ColorMatrixBuilder.GetPresetDisplayName(_app.Settings.ColorFilter)
            : "Desativado";
        string pausedLabel = _app.IsPaused ? " · PAUSADO" : "";
        string uiAccessLabel = _app.HasNativeInputTransform ? " · UIAccess ativo" : "";

        LiveStatusText.Text = $"Zoom: {pct}% · Filtro: {filterLabel}{pausedLabel}{uiAccessLabel}";
        PauseButton.Content = _app.IsPaused ? "Retomar" : "Pausar";
        UpdateTrackingWarning();
        UpdateUIAccessTab();
    }

    private void UpdateUIAccessTab()
    {
        if (UiAccessStatusBadge is null) return;

        if (_app.HasNativeInputTransform)
        {
            UiAccessStatusBadge.Text = "● UIAccess ativo — modos Bordas e Centralizado liberados";
            UiAccessStatusBadge.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99));
        }
        else
        {
            string diag = NativeMethods.GetUIAccessDiagnostic();
            UiAccessStatusBadge.Text = $"● UIAccess inativo ({diag})";
            UiAccessStatusBadge.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFB, 0xBF, 0x24));
        }

        bool inProtectedDir = NativeMethods.IsInstalledInProtectedDir();
        string exePath = Environment.ProcessPath ?? "desconhecido";
        UiAccessPathStatus.Text = inProtectedDir
            ? $"✓ Local protegido: {exePath}"
            : $"✗ Fora de Program Files: {exePath}";

        int? lua = NativeMethods.GetEnableLuaValue();
        UiAccessLuaStatus.Text = lua switch
        {
            1 => "✓ Registro EnableLUA = 1 (UAC habilitado)",
            0 => "✗ Registro EnableLUA = 0 (UAC desativado — bloqueia UIAccess)",
            _ => "? Registro EnableLUA não pôde ser lido"
        };
    }

    private void OnCopyEnableLuaClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(EnableLuaCommandBox.Text);
            CopyEnableLuaButton.Content = "Copiado!";
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1500)
            };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                CopyEnableLuaButton.Content = "Copiar comando";
            };
            timer.Start();
        }
        catch { }
    }

    private void OnOpenUacSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("UserAccountControlSettings.exe")
            {
                UseShellExecute = true
            });
        }
        catch { }
    }

    private void UpdateTrackingWarning()
    {
        if (!_app.HasNativeInputTransform && _app.Settings.TrackingMode != TrackingMode.Proportional)
        {
            string diag = NativeMethods.GetUIAccessDiagnostic();
            TrackingWarningText.Text = $"Sem UIAccess ({diag}), o Windows bloqueia MagSetInputTransform. O MagnifyTBR está usando o alinhamento Proporcional 1:1 automaticamente para manter cliques precisos.";
            TrackingWarningText.Visibility = Visibility.Visible;
        }
        else
        {
            TrackingWarningText.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshSliderLabels()
    {
        ZoomStepValue.Text = $"{(int)ZoomStepSlider.Value}%";
        MaxZoomValue.Text = $"{(int)MaxZoomSlider.Value}%";
        SmoothnessValue.Text = $"{(int)SmoothnessSlider.Value}%";
        EdgeMarginValue.Text = $"{(int)EdgeMarginSlider.Value}%";
        BrightnessValue.Text = $"{(int)BrightnessSlider.Value:+#;-#;0}%";
        ContrastValue.Text = $"{(int)ContrastSlider.Value}%";
    }

    private void RefreshHotkeyButtons()
    {
        var s = _app.Settings;
        BtnHotkeyZoomIn.Content = _recordingTarget == "ZoomIn" ? "Pressione o atalho..." : s.HotkeyZoomIn.ToDisplayString();
        BtnHotkeyZoomOut.Content = _recordingTarget == "ZoomOut" ? "Pressione o atalho..." : s.HotkeyZoomOut.ToDisplayString();
        BtnHotkeyReset.Content = _recordingTarget == "ResetZoom" ? "Pressione o atalho..." : s.HotkeyResetZoom.ToDisplayString();
        BtnHotkeyFilter.Content = _recordingTarget == "ToggleFilter" ? "Pressione o atalho..." : s.HotkeyToggleFilter.ToDisplayString();
        BtnHotkeyPause.Content = _recordingTarget == "TogglePause" ? "Pressione o atalho..." : s.HotkeyTogglePause.ToDisplayString();
        BtnHotkeyWindow.Content = _recordingTarget == "ToggleWindow" ? "Pressione o atalho..." : s.HotkeyToggleWindow.ToDisplayString();
    }

    private void OnZoomSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _app.Settings;
        s.ZoomStep = (float)(ZoomStepSlider.Value / 100.0);
        s.MaxZoom = (float)(MaxZoomSlider.Value / 100.0);
        s.BitmapSmoothing = SmoothingCheck.IsChecked == true;
        if (TrackingModeCombo.SelectedItem is ComboOption<TrackingMode> tm) s.TrackingMode = tm.Value;
        s.Smoothness = SmoothnessSlider.Value / 100.0;
        s.EdgeMarginPercent = EdgeMarginSlider.Value / 100.0;
        s.FollowMouse = FollowMouseCheck.IsChecked == true;
        s.FollowKeyboardFocus = FollowFocusCheck.IsChecked == true;
        s.FollowTextCaret = FollowCaretCheck.IsChecked == true;

        RefreshSliderLabels();
        _app.ApplyAndSaveSettings();
        UpdateTrackingWarning();
    }

    private void OnColorSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _app.Settings;
        s.ColorFilterEnabled = FilterEnabledCheck.IsChecked == true;
        if (ColorPresetCombo.SelectedItem is ComboOption<ColorFilterPreset> preset) s.ColorFilter = preset.Value;
        s.Brightness = (float)(BrightnessSlider.Value / 100.0);
        s.Contrast = (float)(ContrastSlider.Value / 100.0);

        RefreshSliderLabels();
        _app.ApplyAndSaveSettings();
        UpdateLiveStatus();
    }

    private void OnResetColorClick(object sender, RoutedEventArgs e)
    {
        var s = _app.Settings;
        s.ColorFilterEnabled = true;
        s.ColorFilter = ColorFilterPreset.None;
        s.Brightness = 0.0f;
        s.Contrast = 1.0f;
        LoadFromSettings();
        _app.ApplyAndSaveSettings();
        UpdateLiveStatus();
    }

    private void OnInputSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _app.Settings;
        s.WheelZoomEnabled = WheelZoomCheck.IsChecked == true;
        if (WheelModifierCombo.SelectedItem is ComboOption<WheelModifierMode> mod) s.WheelModifier = mod.Value;
        _app.ApplyAndSaveSettings();
    }

    private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool desired = StartWithWindowsCheck.IsChecked == true;
        if (!StartupService.SetEnabled(desired))
        {
            _loading = true;
            StartWithWindowsCheck.IsChecked = StartupService.IsEnabled();
            _loading = false;
        }
    }

    private void OnGeneralSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var s = _app.Settings;
        s.StartMinimizedToTray = StartMinimizedCheck.IsChecked == true;
        s.ShowOsd = ShowOsdCheck.IsChecked == true;
        s.RestoreLastZoomOnStart = RestoreZoomCheck.IsChecked == true;
        _app.ApplyAndSaveSettings();
    }

    private void OnRecordHotkeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string target) return;
        _recordingTarget = target;
        RefreshHotkeyButtons();
        _app.BeginRecordHotkey(binding =>
        {
            var s = _app.Settings;
            switch (_recordingTarget)
            {
                case "ZoomIn": s.HotkeyZoomIn = binding; break;
                case "ZoomOut": s.HotkeyZoomOut = binding; break;
                case "ResetZoom": s.HotkeyResetZoom = binding; break;
                case "ToggleFilter": s.HotkeyToggleFilter = binding; break;
                case "TogglePause": s.HotkeyTogglePause = binding; break;
                case "ToggleWindow": s.HotkeyToggleWindow = binding; break;
            }
            _recordingTarget = null;
            RefreshHotkeyButtons();
            _app.ApplyAndSaveSettings();
        });
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e) => _app.TriggerAction(InputAction.ZoomIn);
    private void OnZoomOutClick(object sender, RoutedEventArgs e) => _app.TriggerAction(InputAction.ZoomOut);
    private void OnResetZoomClick(object sender, RoutedEventArgs e) => _app.TriggerAction(InputAction.ResetZoom);
    private void OnTogglePauseClick(object sender, RoutedEventArgs e) => _app.TriggerAction(InputAction.TogglePause);
    private void OnMinimizeToTrayClick(object sender, RoutedEventArgs e) => Hide();
    private void OnExitAppClick(object sender, RoutedEventArgs e) => _app.ExitApplication();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_app.IsExiting)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private static void SelectComboValue<T>(System.Windows.Controls.ComboBox combo, T value)
    {
        if (combo.ItemsSource is not System.Collections.IEnumerable items) return;
        foreach (var item in items)
        {
            if (item is ComboOption<T> opt && EqualityComparer<T>.Default.Equals(opt.Value, value))
            {
                combo.SelectedItem = opt;
                return;
            }
        }
    }
}
