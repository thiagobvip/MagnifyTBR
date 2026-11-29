using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using MagnifyTBR.Models;
using MagnifyTBR.Native;

namespace MagnifyTBR.Services;

internal sealed class FocusTrackerService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _caretPollTimer;
    private readonly int _ownProcessId = Environment.ProcessId;

    private AppSettings _settings;
    private AutomationFocusChangedEventHandler? _focusHandler;
    private bool _uiaRegistered;
    private bool _disposed;
    private NativeMethods.POINT _lastCaretScreenPos;

    public Func<bool>? ShouldTrackPredicate { get; set; }
    public event Action<int, int>? TargetPointDetected;

    public FocusTrackerService(Dispatcher dispatcher, AppSettings settings)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _caretPollTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(110)
        };
        _caretPollTimer.Tick += OnCaretPollTick;
    }

    public void UpdateSettings(AppSettings settings) => _settings = settings;

    public void Start()
    {
        _caretPollTimer.Start();

        Task.Run(() =>
        {
            try
            {
                _focusHandler = OnAutomationFocusChanged;
                Automation.AddAutomationFocusChangedEventHandler(_focusHandler);
                _uiaRegistered = true;
            }
            catch
            {
                // Fallback via GetGUIThreadInfo permanece ativo
            }
        });
    }

    private void OnAutomationFocusChanged(object sender, AutomationFocusChangedEventArgs e)
    {
        if (_disposed || !_settings.FollowKeyboardFocus) return;
        if (ShouldTrackPredicate is not null && !ShouldTrackPredicate()) return;

        try
        {
            if (sender is not AutomationElement element) return;
            if (element.Current.ProcessId == _ownProcessId) return;

            if (_settings.FollowTextCaret && element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObj) && patternObj is TextPattern textPattern)
            {
                var selections = textPattern.GetSelection();
                if (selections is { Length: > 0 })
                {
                    var rects = selections[0].GetBoundingRectangles();
                    if (rects is { Length: > 0 } && IsValidRect(rects[0]))
                    {
                        EmitPoint(rects[0]);
                        return;
                    }
                }
            }

            Rect rect = element.Current.BoundingRectangle;
            if (IsValidRect(rect) && rect.Width <= 500 && rect.Height <= 240)
            {
                EmitPoint(rect);
            }
        }
        catch
        {
            // Elemento pode ter sido destruído
        }
    }

    private void OnCaretPollTick(object? sender, EventArgs e)
    {
        if (_disposed || !_settings.FollowTextCaret) return;
        if (ShouldTrackPredicate is not null && !ShouldTrackPredicate()) return;

        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return;

            uint threadId = NativeMethods.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == (uint)_ownProcessId || threadId == 0) return;

            var info = new NativeMethods.GUITHREADINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
            };

            if (!NativeMethods.GetGUIThreadInfo(threadId, ref info)) return;
            if (info.hwndCaret == IntPtr.Zero) return;

            var pt = new NativeMethods.POINT
            {
                X = (info.rcCaret.Left + info.rcCaret.Right) / 2,
                Y = (info.rcCaret.Top + info.rcCaret.Bottom) / 2
            };

            if (!NativeMethods.ClientToScreen(info.hwndCaret, ref pt)) return;

            if (Math.Abs(pt.X - _lastCaretScreenPos.X) > 3 || Math.Abs(pt.Y - _lastCaretScreenPos.Y) > 3)
            {
                _lastCaretScreenPos = pt;
                TargetPointDetected?.Invoke(pt.X, pt.Y);
            }
        }
        catch
        {
            // Ignora falhas transitórias
        }
    }

    private void EmitPoint(Rect rect)
    {
        int cx = (int)Math.Round(rect.Left + rect.Width / 2.0);
        int cy = (int)Math.Round(rect.Top + rect.Height / 2.0);
        _dispatcher.BeginInvoke(() => TargetPointDetected?.Invoke(cx, cy));
    }

    private static bool IsValidRect(Rect rect) =>
        !rect.IsEmpty
        && !double.IsNaN(rect.Left) && !double.IsInfinity(rect.Left)
        && !double.IsNaN(rect.Top) && !double.IsInfinity(rect.Top)
        && rect.Width > 0 && rect.Height > 0
        && rect.Width < 10000 && rect.Height < 10000;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _caretPollTimer.Stop();

        if (_uiaRegistered && _focusHandler is not null)
        {
            try
            {
                Automation.RemoveAutomationFocusChangedEventHandler(_focusHandler);
            }
            catch
            {
                // Ignora erro de desconexão UIA
            }
            _uiaRegistered = false;
        }
    }
}
