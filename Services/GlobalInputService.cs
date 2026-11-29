using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using MagnifyTBR.Models;
using MagnifyTBR.Native;

namespace MagnifyTBR.Services;

internal enum InputAction
{
    ZoomIn,
    ZoomOut,
    ResetZoom,
    ToggleFilter,
    TogglePause,
    ToggleWindow
}

internal sealed class GlobalInputService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly NativeMethods.LowLevelHookProc _mouseProc;
    private readonly NativeMethods.LowLevelHookProc _keyboardProc;

    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _keyboardHook = IntPtr.Zero;
    private AppSettings _settings;
    private bool _disposed;

    public bool IsRecordingHotkey { get; set; }
    public DateTime LastKeyboardActivityUtc { get; private set; } = DateTime.MinValue;
    public DateTime LastMouseClickUtc { get; private set; } = DateTime.MinValue;

    public event Action<InputAction>? ActionTriggered;
    public event Action<HotkeyBinding>? HotkeyRecorded;
    public event Action? MouseButtonPressed;

    public GlobalInputService(Dispatcher dispatcher, AppSettings settings)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _mouseProc = MouseHookCallback;
        _keyboardProc = KeyboardHookCallback;
    }

    public void UpdateSettings(AppSettings settings) => _settings = settings;

    public void Start()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = NativeMethods.GetModuleHandle(curModule?.ModuleName);

        if (_mouseHook == IntPtr.Zero)
        {
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
        }
        if (_keyboardHook == IntPtr.Zero)
        {
            _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
        }
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            if (msg is NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN)
            {
                LastMouseClickUtc = DateTime.UtcNow;
                _dispatcher.BeginInvoke(() => MouseButtonPressed?.Invoke());
            }
            else if (msg == NativeMethods.WM_MOUSEWHEEL && _settings.WheelZoomEnabled && !IsRecordingHotkey)
            {
                if (IsWheelModifierActive(_settings.WheelModifier))
                {
                    var hookStruct = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                    short delta = unchecked((short)((hookStruct.mouseData >> 16) & 0xFFFF));
                    if (delta != 0)
                    {
                        var action = delta > 0 ? InputAction.ZoomIn : InputAction.ZoomOut;
                        _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(action));
                        return (IntPtr)1;
                    }
                }
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (wParam == (IntPtr)NativeMethods.WM_KEYDOWN || wParam == (IntPtr)NativeMethods.WM_SYSKEYDOWN))
        {
            var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            int vk = (int)kb.vkCode;

            bool ctrl = NativeMethods.IsKeyDown(NativeMethods.VK_CONTROL);
            bool alt = NativeMethods.IsKeyDown(NativeMethods.VK_MENU);
            bool shift = NativeMethods.IsKeyDown(NativeMethods.VK_SHIFT);
            bool win = NativeMethods.IsKeyDown(NativeMethods.VK_LWIN) || NativeMethods.IsKeyDown(NativeMethods.VK_RWIN);

            if (IsRecordingHotkey)
            {
                if (!IsModifierKey(vk))
                {
                    if (vk == 0x1B)
                    {
                        IsRecordingHotkey = false;
                        _dispatcher.BeginInvoke(() => HotkeyRecorded?.Invoke(new HotkeyBinding()));
                        return (IntPtr)1;
                    }

                    if (ctrl || alt || win || (vk >= 0x70 && vk <= 0x7B))
                    {
                        IsRecordingHotkey = false;
                        var recorded = new HotkeyBinding(ctrl, alt, shift, win, vk);
                        _dispatcher.BeginInvoke(() => HotkeyRecorded?.Invoke(recorded));
                        return (IntPtr)1;
                    }
                }

                return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
            }

            if (MatchesHotkeyOrNumpad(_settings.HotkeyZoomIn, ctrl, alt, shift, win, vk, altVk: 0x6B, baseVk: 0xBB))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.ZoomIn));
                return (IntPtr)1;
            }
            if (MatchesHotkeyOrNumpad(_settings.HotkeyZoomOut, ctrl, alt, shift, win, vk, altVk: 0x6D, baseVk: 0xBD))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.ZoomOut));
                return (IntPtr)1;
            }
            if (MatchesHotkeyOrNumpad(_settings.HotkeyResetZoom, ctrl, alt, shift, win, vk, altVk: 0x60, baseVk: 0x30))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.ResetZoom));
                return (IntPtr)1;
            }
            if (_settings.HotkeyToggleFilter.Matches(ctrl, alt, shift, win, vk))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.ToggleFilter));
                return (IntPtr)1;
            }
            if (_settings.HotkeyTogglePause.Matches(ctrl, alt, shift, win, vk))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.TogglePause));
                return (IntPtr)1;
            }
            if (_settings.HotkeyToggleWindow.Matches(ctrl, alt, shift, win, vk))
            {
                _dispatcher.BeginInvoke(() => ActionTriggered?.Invoke(InputAction.ToggleWindow));
                return (IntPtr)1;
            }

            if (!IsModifierKey(vk))
            {
                LastKeyboardActivityUtc = DateTime.UtcNow;
            }
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static bool MatchesHotkeyOrNumpad(HotkeyBinding binding, bool ctrl, bool alt, bool shift, bool win, int vk, int altVk, int baseVk)
    {
        if (binding.Matches(ctrl, alt, shift, win, vk)) return true;
        if (binding.VirtualKey == baseVk && vk == altVk
            && binding.Ctrl == ctrl && binding.Alt == alt && binding.Shift == shift && binding.Win == win)
        {
            return true;
        }
        return false;
    }

    private static bool IsWheelModifierActive(WheelModifierMode mode)
    {
        bool ctrl = NativeMethods.IsKeyDown(NativeMethods.VK_CONTROL);
        bool alt = NativeMethods.IsKeyDown(NativeMethods.VK_MENU);
        bool shift = NativeMethods.IsKeyDown(NativeMethods.VK_SHIFT);
        bool win = NativeMethods.IsKeyDown(NativeMethods.VK_LWIN) || NativeMethods.IsKeyDown(NativeMethods.VK_RWIN);

        return mode switch
        {
            WheelModifierMode.CtrlAlt => ctrl && alt && !win,
            WheelModifierMode.Win => win && !ctrl && !alt,
            WheelModifierMode.Alt => alt && !ctrl && !win,
            WheelModifierMode.CtrlShift => ctrl && shift && !alt && !win,
            WheelModifierMode.WinAlt => win && alt,
            _ => false
        };
    }

    private static bool IsModifierKey(int vk) => vk is
        NativeMethods.VK_SHIFT or 0xA0 or 0xA1 or
        NativeMethods.VK_CONTROL or 0xA2 or 0xA3 or
        NativeMethods.VK_MENU or 0xA4 or 0xA5 or
        NativeMethods.VK_LWIN or NativeMethods.VK_RWIN;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
        if (_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
    }
}
