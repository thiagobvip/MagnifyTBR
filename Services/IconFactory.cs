using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace MagnifyTBR.Services;

internal static class IconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    private static Bitmap DrawMagnifierBitmap(bool zoomed)
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(System.Drawing.Color.Transparent);

        var accent = zoomed
            ? System.Drawing.Color.FromArgb(255, 56, 189, 248)
            : System.Drawing.Color.FromArgb(255, 226, 232, 240);
        var fill = zoomed
            ? System.Drawing.Color.FromArgb(95, 56, 189, 248)
            : System.Drawing.Color.FromArgb(45, 226, 232, 240);

        using var brush = new SolidBrush(fill);
        using var pen = new System.Drawing.Pen(accent, 3.2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        g.FillEllipse(brush, 4, 4, 17, 17);
        g.DrawEllipse(pen, 4, 4, 17, 17);
        g.DrawLine(pen, 19, 19, 27, 27);
        return bmp;
    }

    public static Icon CreateMagnifierTrayIcon(bool zoomed)
    {
        using var bmp = DrawMagnifierBitmap(zoomed);
        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static ImageSource CreateWindowIcon()
    {
        using var bmp = DrawMagnifierBitmap(zoomed: true);
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
    }
}

internal sealed class DarkTrayColorTable : Forms.ProfessionalColorTable
{
    public override System.Drawing.Color ToolStripDropDownBackground => System.Drawing.Color.FromArgb(15, 23, 42);
    public override System.Drawing.Color MenuBorder => System.Drawing.Color.FromArgb(51, 65, 85);
    public override System.Drawing.Color MenuItemBorder => System.Drawing.Color.FromArgb(56, 189, 248);
    public override System.Drawing.Color MenuItemSelected => System.Drawing.Color.FromArgb(30, 41, 59);
    public override System.Drawing.Color MenuItemSelectedGradientBegin => System.Drawing.Color.FromArgb(30, 41, 59);
    public override System.Drawing.Color MenuItemSelectedGradientEnd => System.Drawing.Color.FromArgb(30, 41, 59);
    public override System.Drawing.Color ImageMarginGradientBegin => System.Drawing.Color.FromArgb(15, 23, 42);
    public override System.Drawing.Color ImageMarginGradientMiddle => System.Drawing.Color.FromArgb(15, 23, 42);
    public override System.Drawing.Color ImageMarginGradientEnd => System.Drawing.Color.FromArgb(15, 23, 42);
    public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(51, 65, 85);
    public override System.Drawing.Color SeparatorLight => System.Drawing.Color.FromArgb(51, 65, 85);
}

internal sealed class DarkTrayRenderer : Forms.ToolStripProfessionalRenderer
{
    public DarkTrayRenderer() : base(new DarkTrayColorTable()) { }

    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled
            ? System.Drawing.Color.FromArgb(241, 245, 249)
            : System.Drawing.Color.FromArgb(148, 163, 184);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = System.Drawing.Color.FromArgb(148, 163, 184);
        base.OnRenderArrow(e);
    }
}
