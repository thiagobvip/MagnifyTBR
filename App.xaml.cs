using System;
using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using MagnifyTBR.Models;
using MagnifyTBR.Services;
using Forms = System.Windows.Forms;
using WpfApp = System.Windows.Application;
using WpfMessageBox = System.Windows.MessageBox;

namespace MagnifyTBR;

public partial class App : WpfApp
{
    private Mutex? _singleInstanceMutex;
    private SettingsService _settingsService = null!;
    private MagnifierEngine _engine = null!;
    private GlobalInputService _inputService = null!;
    private FocusTrackerService _focusTracker = null!;
    private Forms.NotifyIcon? _trayIcon;
    private Icon? _idleIcon;
    private Icon? _activeIcon;
    private Forms.ToolStripMenuItem? _trayStatusItem;
    private Forms.ToolStripMenuItem? _trayPauseItem;
    private MainWindow? _mainWindow;
    private OsdWindow? _osdWindow;
    private Action<HotkeyBinding>? _pendingHotkeyCallback;

    public AppSettings Settings { get; private set; } = new();
    public string SettingsPath => _settingsService.SettingsPath;
    public float CurrentTargetZoom => _engine?.TargetZoom ?? 1.0f;
    public bool IsPaused => _engine?.IsPaused ?? false;
    public bool HasNativeInputTransform => _engine?.HasNativeInputTransform ?? false;
    public bool IsExiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        Native.NativeMethods.SetProcessDpiAwarenessContext(Native.NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Local\MagnifyTBR_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            WpfMessageBox.Show(
                "O MagnifyTBR já está em execução na bandeja do sistema.",
                "MagnifyTBR",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => SafeCleanup();
        DispatcherUnhandledException += OnUnhandledException;

        _settingsService = new SettingsService();
        Settings = _settingsService.Load();

        _engine = new MagnifierEngine(Settings);
        if (!_engine.Initialize())
        {
            WpfMessageBox.Show(
                "Não foi possível inicializar a Windows Magnification API (Magnification.dll).",
                "MagnifyTBR — Erro",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }
        _engine.StateChanged += OnEngineStateChanged;

        _inputService = new GlobalInputService(Dispatcher, Settings);
        _inputService.ActionTriggered += TriggerAction;
        _inputService.HotkeyRecorded += OnHotkeyRecorded;
        _inputService.MouseButtonPressed += () => _engine.NotifyMouseButtonPressed();
        _engine.GetLastKeyboardActivityUtc = () => _inputService.LastKeyboardActivityUtc;
        _inputService.Start();

        _focusTracker = new FocusTrackerService(Dispatcher, Settings)
        {
            ShouldTrackPredicate = () => _engine.IsActivelyZoomed
        };
        _focusTracker.TargetPointDetected += (x, y) => _engine.NotifyFocusOrCaretPoint(x, y);
        _focusTracker.Start();

        _mainWindow = new MainWindow(this);
        MainWindow = _mainWindow;
        _osdWindow = new OsdWindow();
        InitializeTrayIcon();

        if (!Settings.StartMinimizedToTray)
        {
            _mainWindow.Show();
            _mainWindow.Activate();
        }
    }

    private void InitializeTrayIcon()
    {
        _idleIcon = IconFactory.CreateMagnifierTrayIcon(zoomed: false);
        _activeIcon = IconFactory.CreateMagnifierTrayIcon(zoomed: true);

        var menu = new Forms.ContextMenuStrip
        {
            Renderer = new DarkTrayRenderer(),
            BackColor = System.Drawing.Color.FromArgb(15, 23, 42),
            ForeColor = System.Drawing.Color.FromArgb(241, 245, 249)
        };
        _trayStatusItem = new Forms.ToolStripMenuItem("Zoom: 100%") { Enabled = false };
        menu.Items.Add(_trayStatusItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        menu.Items.Add("Aumentar Zoom (+)", null, (_, _) => TriggerAction(InputAction.ZoomIn));
        menu.Items.Add("Diminuir Zoom (−)", null, (_, _) => TriggerAction(InputAction.ZoomOut));
        menu.Items.Add("Resetar para 100%", null, (_, _) => TriggerAction(InputAction.ResetZoom));
        menu.Items.Add(new Forms.ToolStripSeparator());

        var filtersMenu = new Forms.ToolStripMenuItem("Filtros de Cor");
        foreach (ColorFilterPreset preset in Enum.GetValues<ColorFilterPreset>())
        {
            var captured = preset;
            filtersMenu.DropDownItems.Add(ColorMatrixBuilder.GetPresetDisplayName(preset), null, (_, _) =>
            {
                Settings.ColorFilter = captured;
                Settings.ColorFilterEnabled = true;
                ApplyAndSaveSettings();
                _mainWindow?.LoadFromSettings();
                _mainWindow?.UpdateLiveStatus();
                ShowOsd($"Filtro: {ColorMatrixBuilder.GetPresetDisplayName(captured)}");
            });
        }
        menu.Items.Add(filtersMenu);

        _trayPauseItem = new Forms.ToolStripMenuItem("Pausar MagnifyTBR", null, (_, _) => TriggerAction(InputAction.TogglePause));
        menu.Items.Add(_trayPauseItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        menu.Items.Add("Configurações...", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Sair do MagnifyTBR", null, (_, _) => ExitApplication());

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _idleIcon,
            Text = "MagnifyTBR (100%)",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    internal void TriggerAction(InputAction action)
    {
        switch (action)
        {
            case InputAction.ZoomIn:
                _engine.ZoomIn();
                _settingsService.Save(Settings);
                ShowOsd($"Zoom {(int)Math.Round(_engine.TargetZoom * 100)}%");
                break;

            case InputAction.ZoomOut:
                _engine.ZoomOut();
                _settingsService.Save(Settings);
                ShowOsd($"Zoom {(int)Math.Round(_engine.TargetZoom * 100)}%");
                break;

            case InputAction.ResetZoom:
                _engine.ResetZoom();
                _settingsService.Save(Settings);
                ShowOsd("Zoom 100%");
                break;

            case InputAction.ToggleFilter:
                if (Settings.ColorFilter == ColorFilterPreset.None)
                {
                    Settings.ColorFilter = ColorFilterPreset.Invert;
                    Settings.ColorFilterEnabled = true;
                }
                else
                {
                    Settings.ColorFilterEnabled = !Settings.ColorFilterEnabled;
                }
                ApplyAndSaveSettings();
                _mainWindow?.LoadFromSettings();
                _mainWindow?.UpdateLiveStatus();
                string label = Settings.ColorFilterEnabled
                    ? ColorMatrixBuilder.GetPresetDisplayName(Settings.ColorFilter)
                    : "Desativado";
                ShowOsd($"Filtro: {label}");
                break;

            case InputAction.TogglePause:
                _engine.TogglePause();
                ShowOsd(_engine.IsPaused ? "MagnifyTBR pausado" : $"MagnifyTBR ativo ({(int)Math.Round(_engine.TargetZoom * 100)}%)");
                break;

            case InputAction.ToggleWindow:
                if (_mainWindow is not null && _mainWindow.IsVisible)
                    _mainWindow.Hide();
                else
                    ShowMainWindow();
                break;
        }
    }

    internal void BeginRecordHotkey(Action<HotkeyBinding> callback)
    {
        _pendingHotkeyCallback = callback;
        _inputService.IsRecordingHotkey = true;
    }

    private void OnHotkeyRecorded(HotkeyBinding binding)
    {
        var cb = _pendingHotkeyCallback;
        _pendingHotkeyCallback = null;
        cb?.Invoke(binding);
    }

    internal void ApplyAndSaveSettings()
    {
        Settings.Clamp();
        _engine.UpdateSettings(Settings);
        _inputService.UpdateSettings(Settings);
        _focusTracker.UpdateSettings(Settings);
        _settingsService.Save(Settings);
    }

    private void OnEngineStateChanged(float targetZoom, bool isPaused)
    {
        int pct = (int)Math.Round(targetZoom * 100);
        if (_trayStatusItem is not null)
        {
            _trayStatusItem.Text = isPaused ? "MagnifyTBR pausado" : $"Zoom: {pct}%";
        }
        if (_trayPauseItem is not null)
        {
            _trayPauseItem.Text = isPaused ? "Retomar MagnifyTBR" : "Pausar MagnifyTBR";
        }
        if (_trayIcon is not null)
        {
            _trayIcon.Text = isPaused ? "MagnifyTBR (Pausado)" : $"MagnifyTBR ({pct}%)";
            _trayIcon.Icon = (!isPaused && targetZoom > 1.01f) ? _activeIcon : _idleIcon;
        }
        _mainWindow?.UpdateLiveStatus();
    }

    private void ShowOsd(string text)
    {
        if (Settings.ShowOsd)
        {
            _osdWindow?.ShowMessage(text);
        }
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.LoadFromSettings();
        _mainWindow.UpdateLiveStatus();
        if (!_mainWindow.IsVisible) _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    public void ExitApplication()
    {
        IsExiting = true;
        SafeCleanup();
        Shutdown();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(_settingsService?.SettingsPath ?? string.Empty);
            if (!string.IsNullOrEmpty(dir))
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(dir, "crash.log"),
                    $"{DateTime.Now:O}{Environment.NewLine}{e.Exception}");
            }
        }
        catch { }

        SafeCleanup();
        WpfMessageBox.Show(
            $"Ocorreu um erro inesperado no MagnifyTBR:\n\n{e.Exception.Message}",
            "MagnifyTBR — Erro",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private void SafeCleanup()
    {
        try { _focusTracker?.Dispose(); } catch { }
        try { _inputService?.Dispose(); } catch { }
        try { _engine?.Dispose(); } catch { }
        try
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }
        catch { }
        try { _idleIcon?.Dispose(); } catch { }
        try { _activeIcon?.Dispose(); } catch { }
        try { _osdWindow?.Close(); } catch { }
        try { _singleInstanceMutex?.ReleaseMutex(); _singleInstanceMutex?.Dispose(); } catch { }
    }
}
