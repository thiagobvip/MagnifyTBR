using System;
using System.Text.Json.Serialization;

namespace MagnifyTBR.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TrackingMode
{
    Proportional,
    Centered,
    EdgePush
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ColorFilterPreset
{
    None,
    Invert,
    Grayscale,
    InvertedGrayscale,
    Protanopia,
    Deuteranopia,
    Tritanopia,
    NightAmber,
    HighContrastWarm
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WheelModifierMode
{
    CtrlAlt,
    Win,
    Alt,
    CtrlShift,
    WinAlt
}

public sealed class HotkeyBinding
{
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public int VirtualKey { get; set; }

    public HotkeyBinding() { }

    public HotkeyBinding(bool ctrl, bool alt, bool shift, bool win, int virtualKey)
    {
        Ctrl = ctrl;
        Alt = alt;
        Shift = shift;
        Win = win;
        VirtualKey = virtualKey;
    }

    public bool Matches(bool ctrl, bool alt, bool shift, bool win, int vk)
    {
        return VirtualKey != 0
            && VirtualKey == vk
            && Ctrl == ctrl
            && Alt == alt
            && Shift == shift
            && Win == win;
    }

    public string ToDisplayString()
    {
        if (VirtualKey == 0) return "Desativado";
        var parts = new System.Collections.Generic.List<string>();
        if (Win) parts.Add("Win");
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(FormatVirtualKey(VirtualKey));
        return string.Join(" + ", parts);
    }

    public static string FormatVirtualKey(int vk) => vk switch
    {
        0xBB => "+",
        0xBD => "-",
        0x6B => "Num +",
        0x6D => "Num -",
        0x30 => "0",
        0x60 => "Num 0",
        >= 0x31 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x7B => $"F{vk - 0x6F}",
        0x1B => "Esc",
        0x20 => "Space",
        _ => $"0x{vk:X2}"
    };
}

public sealed class AppSettings
{
    // Zoom
    public float MinZoom { get; set; } = 1.0f;
    public float MaxZoom { get; set; } = 16.0f;
    public float ZoomStep { get; set; } = 0.25f;
    public bool BitmapSmoothing { get; set; } = true;
    public bool RestoreLastZoomOnStart { get; set; } = false;
    public float LastZoom { get; set; } = 1.0f;

    // Acompanhamento / Pan
    public TrackingMode TrackingMode { get; set; } = TrackingMode.EdgePush;
    public double Smoothness { get; set; } = 0.35; // 0.05 (muito suave) .. 1.0 (instantâneo)
    public double EdgeMarginPercent { get; set; } = 0.15;
    public bool FollowMouse { get; set; } = true;
    public bool FollowKeyboardFocus { get; set; } = true;
    public bool FollowTextCaret { get; set; } = true;

    // Filtros de cor
    public bool ColorFilterEnabled { get; set; } = true;
    public ColorFilterPreset ColorFilter { get; set; } = ColorFilterPreset.None;
    public float Brightness { get; set; } = 0.0f; // -0.5 .. +0.5
    public float Contrast { get; set; } = 1.0f;   // 0.5 .. 2.0

    // Roda do mouse e atalhos
    public bool WheelZoomEnabled { get; set; } = true;
    public WheelModifierMode WheelModifier { get; set; } = WheelModifierMode.CtrlAlt;

    public HotkeyBinding HotkeyZoomIn { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0xBB);       // Ctrl+Alt++
    public HotkeyBinding HotkeyZoomOut { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0xBD);      // Ctrl+Alt+-
    public HotkeyBinding HotkeyResetZoom { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0x30);    // Ctrl+Alt+0
    public HotkeyBinding HotkeyToggleFilter { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0x49); // Ctrl+Alt+I
    public HotkeyBinding HotkeyTogglePause { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0x50);  // Ctrl+Alt+P
    public HotkeyBinding HotkeyToggleWindow { get; set; } = new(ctrl: true, alt: true, shift: false, win: false, virtualKey: 0x4D); // Ctrl+Alt+M

    // Interface / Bandeja
    public bool StartMinimizedToTray { get; set; } = false;
    public bool ShowOsd { get; set; } = true;

    public void Clamp()
    {
        MinZoom = Math.Clamp(MinZoom, 1.0f, 4.0f);
        MaxZoom = Math.Clamp(MaxZoom, Math.Max(MinZoom + 0.5f, 2.0f), 20.0f);
        ZoomStep = Math.Clamp(ZoomStep, 0.05f, 2.0f);
        LastZoom = Math.Clamp(LastZoom, MinZoom, MaxZoom);
        Smoothness = Math.Clamp(Smoothness, 0.05, 1.0);
        EdgeMarginPercent = Math.Clamp(EdgeMarginPercent, 0.05, 0.35);
        Brightness = Math.Clamp(Brightness, -0.5f, 0.5f);
        Contrast = Math.Clamp(Contrast, 0.5f, 2.0f);
    }
}
