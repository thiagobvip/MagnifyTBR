using System;
using System.Windows.Threading;
using MagnifyTBR.Models;
using MagnifyTBR.Native;

namespace MagnifyTBR.Services;

internal sealed class MagnifierEngine : IDisposable
{
    private readonly DispatcherTimer _frameTimer;
    private AppSettings _settings;
    private bool _initialized;
    private bool _disposed;

    private float _currentZoom = 1.0f;
    private float _targetZoom = 1.0f;
    private float _zoomBeforePause = 1.0f;
    private bool _isPaused;

    private double _currentX;
    private double _currentY;
    private double _targetX;
    private double _targetY;
    private bool _hasViewportPosition;

    private bool _inputTransformChecked;
    private bool _hasNativeInputTransform;

    private NativeMethods.POINT _lastMousePos;
    private DateTime _lastMouseMoveUtc = DateTime.MinValue;
    private DateTime _lastMouseClickUtc = DateTime.MinValue;
    private (int X, int Y)? _pendingFocusPoint;
    private DateTime _pendingFocusUtc = DateTime.MinValue;

    public Func<DateTime>? GetLastKeyboardActivityUtc { get; set; }

    public float CurrentZoom => _currentZoom;
    public float TargetZoom => _targetZoom;
    public bool IsPaused => _isPaused;
    public bool IsInitialized => _initialized;
    public bool HasNativeInputTransform => _hasNativeInputTransform;
    public bool IsActivelyZoomed => _initialized && !_isPaused && (_targetZoom > 1.001f || _currentZoom > 1.001f);

    public event Action<float, bool>? StateChanged;

    public MagnifierEngine(AppSettings settings)
    {
        _settings = settings;
        _frameTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16) // ~60 FPS
        };
        _frameTimer.Tick += OnFrameTick;
    }

    public bool Initialize()
    {
        if (_initialized) return true;

        _initialized = NativeMethods.MagInitialize();
        if (!_initialized) return false;

        ProbeInputTransformSupport();
        ApplyBitmapSmoothing();
        ApplyColorEffect();

        if (_settings.RestoreLastZoomOnStart && _settings.LastZoom > 1.01f)
        {
            SetTargetZoom(_settings.LastZoom, notify: false);
        }
        else
        {
            ResetTransformImmediate();
        }

        StateChanged?.Invoke(_targetZoom, _isPaused);
        return true;
    }

    private void ProbeInputTransformSupport()
    {
        if (_inputTransformChecked) return;
        _inputTransformChecked = true;
        try
        {
            var (vLeft, vTop, vWidth, vHeight) = GetVirtualScreenBounds();
            var rect = new NativeMethods.RECT
            {
                Left = vLeft,
                Top = vTop,
                Right = vLeft + vWidth,
                Bottom = vTop + vHeight
            };
            _hasNativeInputTransform = NativeMethods.MagSetInputTransform(false, ref rect, ref rect);
        }
        catch
        {
            _hasNativeInputTransform = false;
        }
    }

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _settings.Clamp();

        if (!_initialized) return;

        ApplyBitmapSmoothing();
        ApplyColorEffect();

        if (_targetZoom > _settings.MaxZoom) SetTargetZoom(_settings.MaxZoom);
        if (_targetZoom < _settings.MinZoom) SetTargetZoom(_settings.MinZoom);
    }

    public void ZoomIn()
    {
        if (_isPaused) SetPaused(false);
        SetTargetZoom(_targetZoom + _settings.ZoomStep);
    }

    public void ZoomOut()
    {
        if (_isPaused) SetPaused(false);
        SetTargetZoom(_targetZoom - _settings.ZoomStep);
    }

    public void ResetZoom()
    {
        if (_isPaused) SetPaused(false);
        SetTargetZoom(1.0f);
    }

    public void SetTargetZoom(float zoom, bool notify = true)
    {
        if (!_initialized) return;

        float clamped = Math.Clamp(zoom, _settings.MinZoom, _settings.MaxZoom);
        if (clamped < 1.02f) clamped = 1.0f;

        bool wasIdle = _targetZoom <= 1.001f && _currentZoom <= 1.001f;
        _targetZoom = clamped;
        _settings.LastZoom = clamped;

        if (wasIdle && _targetZoom > 1.001f)
        {
            InitializeViewportAtCursor(_targetZoom);
        }

        EnsureFrameLoopState();
        if (notify)
        {
            StateChanged?.Invoke(_targetZoom, _isPaused);
        }
    }

    public void SetPaused(bool paused)
    {
        if (!_initialized || _isPaused == paused) return;

        _isPaused = paused;
        if (_isPaused)
        {
            _zoomBeforePause = _targetZoom;
            _frameTimer.Stop();
            _currentZoom = 1.0f;
            ResetTransformImmediate();
            var id = ColorMatrixBuilder.Identity;
            NativeMethods.MagSetFullscreenColorEffect(ref id);
        }
        else
        {
            ApplyBitmapSmoothing();
            ApplyColorEffect();
            _targetZoom = Math.Clamp(_zoomBeforePause, _settings.MinZoom, _settings.MaxZoom);
            if (_targetZoom > 1.001f)
            {
                InitializeViewportAtCursor(_targetZoom);
            }
            EnsureFrameLoopState();
        }

        StateChanged?.Invoke(_targetZoom, _isPaused);
    }

    public void TogglePause() => SetPaused(!_isPaused);

    public void ApplyColorEffect()
    {
        if (!_initialized || _isPaused) return;
        var matrix = ColorMatrixBuilder.Build(
            _settings.ColorFilter,
            _settings.Brightness,
            _settings.Contrast,
            _settings.ColorFilterEnabled);
        NativeMethods.MagSetFullscreenColorEffect(ref matrix);
    }

    public void ApplyBitmapSmoothing()
    {
        if (!_initialized) return;
        NativeMethods.MagSetFullscreenUseBitmapSmoothing(_settings.BitmapSmoothing);
    }

    public void NotifyMouseButtonPressed()
    {
        _lastMouseClickUtc = DateTime.UtcNow;
        _pendingFocusPoint = null;

        if (IsActivelyZoomed && !_hasNativeInputTransform && _settings.FollowMouse)
        {
            var (vLeft, vTop, vWidth, vHeight) = GetVirtualScreenBounds();
            var cursor = GetCursorPoint();
            double viewW = vWidth / _currentZoom;
            double viewH = vHeight / _currentZoom;
            ComputeMouseTargetOffset(cursor, vLeft, vTop, vWidth, vHeight, viewW, viewH);
            ClampOffset(ref _targetX, ref _targetY, vLeft, vTop, vWidth, vHeight, viewW, viewH);
            _currentX = _targetX;
            _currentY = _targetY;
            ApplyTransform(_currentZoom, _currentX, _currentY, vLeft, vTop, vWidth, vHeight);
        }
    }

    public void NotifyFocusOrCaretPoint(int screenX, int screenY)
    {
        if (!IsActivelyZoomed) return;

        var now = DateTime.UtcNow;
        DateTime lastKb = GetLastKeyboardActivityUtc?.Invoke() ?? DateTime.MinValue;
        if ((now - lastKb).TotalMilliseconds > 1200) return;
        if ((now - _lastMouseMoveUtc).TotalMilliseconds < 600) return;
        if ((now - _lastMouseClickUtc).TotalMilliseconds < 800) return;

        _pendingFocusPoint = (screenX, screenY);
        _pendingFocusUtc = now;
    }

    private void InitializeViewportAtCursor(float zoom)
    {
        var (vLeft, vTop, vWidth, vHeight) = GetVirtualScreenBounds();
        var cursor = GetCursorPoint();
        _lastMousePos = cursor;

        double viewW = vWidth / zoom;
        double viewH = vHeight / zoom;
        var effectiveMode = _hasNativeInputTransform ? _settings.TrackingMode : TrackingMode.Proportional;
        if (effectiveMode == TrackingMode.Proportional)
        {
            ComputeMouseTargetOffset(cursor, vLeft, vTop, vWidth, vHeight, viewW, viewH);
        }
        else
        {
            _targetX = cursor.X - viewW / 2.0;
            _targetY = cursor.Y - viewH / 2.0;
        }
        ClampOffset(ref _targetX, ref _targetY, vLeft, vTop, vWidth, vHeight, viewW, viewH);

        _currentX = _targetX;
        _currentY = _targetY;
        _hasViewportPosition = true;
    }

    private void EnsureFrameLoopState()
    {
        if (_isPaused)
        {
            _frameTimer.Stop();
            return;
        }

        if (_targetZoom > 1.001f || _currentZoom > 1.001f)
        {
            if (!_frameTimer.IsEnabled) _frameTimer.Start();
        }
        else
        {
            _frameTimer.Stop();
            _currentZoom = 1.0f;
            _hasViewportPosition = false;
            ResetTransformImmediate();
        }
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        if (!_initialized || _isPaused)
        {
            _frameTimer.Stop();
            return;
        }

        double alpha = Math.Clamp(_settings.Smoothness, 0.05, 1.0);
        float zoomAlpha = (float)Math.Clamp(alpha * 1.4, 0.15, 1.0);

        if (MathF.Abs(_targetZoom - _currentZoom) < 0.005f)
        {
            _currentZoom = _targetZoom;
        }
        else
        {
            _currentZoom += (_targetZoom - _currentZoom) * zoomAlpha;
        }

        if (_targetZoom <= 1.001f && _currentZoom <= 1.005f)
        {
            _currentZoom = 1.0f;
            _hasViewportPosition = false;
            ResetTransformImmediate();
            _frameTimer.Stop();
            return;
        }

        var (vLeft, vTop, vWidth, vHeight) = GetVirtualScreenBounds();
        double viewW = vWidth / _currentZoom;
        double viewH = vHeight / _currentZoom;

        var cursor = GetCursorPoint();
        bool mouseMoved = Math.Abs(cursor.X - _lastMousePos.X) > 1 || Math.Abs(cursor.Y - _lastMousePos.Y) > 1;
        if (mouseMoved)
        {
            _lastMousePos = cursor;
            _lastMouseMoveUtc = DateTime.UtcNow;
            _pendingFocusPoint = null;
        }

        if (!_hasViewportPosition)
        {
            InitializeViewportAtCursor(_currentZoom);
        }

        var now = DateTime.UtcNow;
        bool useFocusTarget =
            _pendingFocusPoint.HasValue
            && (now - _lastMouseMoveUtc).TotalMilliseconds > 600
            && (now - _lastMouseClickUtc).TotalMilliseconds > 800
            && (now - _pendingFocusUtc).TotalSeconds < 2.0;

        if (useFocusTarget)
        {
            var fp = _pendingFocusPoint!.Value;
            double safeMarginX = viewW * 0.20;
            double safeMarginY = viewH * 0.20;
            bool outsideSafeZone =
                fp.X < _currentX + safeMarginX ||
                fp.X > _currentX + viewW - safeMarginX ||
                fp.Y < _currentY + safeMarginY ||
                fp.Y > _currentY + viewH - safeMarginY;

            if (outsideSafeZone)
            {
                _targetX = fp.X - viewW / 2.0;
                _targetY = fp.Y - viewH / 2.0;
            }
        }
        else if (_settings.FollowMouse)
        {
            ComputeMouseTargetOffset(cursor, vLeft, vTop, vWidth, vHeight, viewW, viewH);
        }

        ClampOffset(ref _targetX, ref _targetY, vLeft, vTop, vWidth, vHeight, viewW, viewH);

        double panAlpha = (!_hasNativeInputTransform && !useFocusTarget) ? 1.0 : alpha;

        if (panAlpha >= 0.99 || Math.Abs(_targetX - _currentX) < 0.75) _currentX = _targetX;
        else _currentX += (_targetX - _currentX) * panAlpha;

        if (panAlpha >= 0.99 || Math.Abs(_targetY - _currentY) < 0.75) _currentY = _targetY;
        else _currentY += (_targetY - _currentY) * panAlpha;

        ClampOffset(ref _currentX, ref _currentY, vLeft, vTop, vWidth, vHeight, viewW, viewH);
        ApplyTransform(_currentZoom, _currentX, _currentY, vLeft, vTop, vWidth, vHeight);
    }

    private void ApplyTransform(float zoom, double x, double y, int vLeft, int vTop, int vWidth, int vHeight)
    {
        int ix = (int)Math.Round(x);
        int iy = (int)Math.Round(y);
        NativeMethods.MagSetFullscreenTransform(zoom, ix, iy);

        if (_hasNativeInputTransform)
        {
            var src = new NativeMethods.RECT
            {
                Left = ix,
                Top = iy,
                Right = ix + (int)Math.Round(vWidth / zoom),
                Bottom = iy + (int)Math.Round(vHeight / zoom)
            };
            var dst = new NativeMethods.RECT
            {
                Left = vLeft,
                Top = vTop,
                Right = vLeft + vWidth,
                Bottom = vTop + vHeight
            };
            NativeMethods.MagSetInputTransform(true, ref src, ref dst);
        }
    }

    private void ResetTransformImmediate()
    {
        NativeMethods.MagSetFullscreenTransform(1.0f, 0, 0);
        if (_hasNativeInputTransform)
        {
            var (vLeft, vTop, vWidth, vHeight) = GetVirtualScreenBounds();
            var rect = new NativeMethods.RECT
            {
                Left = vLeft,
                Top = vTop,
                Right = vLeft + vWidth,
                Bottom = vTop + vHeight
            };
            NativeMethods.MagSetInputTransform(false, ref rect, ref rect);
        }
    }

    private void ComputeMouseTargetOffset(
        NativeMethods.POINT cursor,
        int vLeft, int vTop, int vWidth, int vHeight,
        double viewW, double viewH)
    {
        var effectiveMode = _hasNativeInputTransform ? _settings.TrackingMode : TrackingMode.Proportional;
        switch (effectiveMode)
        {
            case TrackingMode.Centered:
                _targetX = cursor.X - viewW / 2.0;
                _targetY = cursor.Y - viewH / 2.0;
                break;

            case TrackingMode.EdgePush:
            {
                double marginX = viewW * _settings.EdgeMarginPercent;
                double marginY = viewH * _settings.EdgeMarginPercent;

                if (cursor.X < _targetX + marginX)
                    _targetX = cursor.X - marginX;
                else if (cursor.X > _targetX + viewW - marginX)
                    _targetX = cursor.X - (viewW - marginX);

                if (cursor.Y < _targetY + marginY)
                    _targetY = cursor.Y - marginY;
                else if (cursor.Y > _targetY + viewH - marginY)
                    _targetY = cursor.Y - (viewH - marginY);
                break;
            }

            case TrackingMode.Proportional:
            default:
            {
                double u = Math.Clamp((cursor.X - vLeft) / (double)Math.Max(1, vWidth), 0.0, 1.0);
                double v = Math.Clamp((cursor.Y - vTop) / (double)Math.Max(1, vHeight), 0.0, 1.0);
                _targetX = vLeft + u * Math.Max(0.0, vWidth - viewW);
                _targetY = vTop + v * Math.Max(0.0, vHeight - viewH);
                break;
            }
        }
    }

    private static void ClampOffset(
        ref double x, ref double y,
        int vLeft, int vTop, int vWidth, int vHeight,
        double viewW, double viewH)
    {
        double maxX = vLeft + Math.Max(0.0, vWidth - viewW);
        double maxY = vTop + Math.Max(0.0, vHeight - viewH);
        x = Math.Clamp(x, vLeft, maxX);
        y = Math.Clamp(y, vTop, maxY);
    }

    private static (int Left, int Top, int Width, int Height) GetVirtualScreenBounds()
    {
        int left = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int top = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
        if (width <= 0) width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN);
        if (height <= 0) height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN);
        return (left, top, width, height);
    }

    private static NativeMethods.POINT GetCursorPoint()
    {
        if (NativeMethods.GetPhysicalCursorPos(out var pt)) return pt;
        NativeMethods.GetCursorPos(out pt);
        return pt;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _frameTimer.Stop();

        if (_initialized)
        {
            try
            {
                ResetTransformImmediate();
                var identity = ColorMatrixBuilder.Identity;
                NativeMethods.MagSetFullscreenColorEffect(ref identity);
                NativeMethods.MagUninitialize();
            }
            catch
            {
                // Melhor esforço para restaurar a tela
            }
            _initialized = false;
        }
    }
}
