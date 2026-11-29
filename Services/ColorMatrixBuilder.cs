using MagnifyTBR.Models;
using MagnifyTBR.Native;

namespace MagnifyTBR.Services;

internal static class ColorMatrixBuilder
{
    public static NativeMethods.MAGCOLOREFFECT Identity => NativeMethods.MAGCOLOREFFECT.FromArray(IdentityArray());

    public static NativeMethods.MAGCOLOREFFECT Build(ColorFilterPreset preset, float brightness, float contrast, bool enabled)
    {
        if (!enabled)
        {
            return Identity;
        }

        float[] baseMatrix = preset switch
        {
            ColorFilterPreset.None => IdentityArray(),
            ColorFilterPreset.Invert => new float[]
            {
                -1f,  0f,  0f, 0f, 0f,
                 0f, -1f,  0f, 0f, 0f,
                 0f,  0f, -1f, 0f, 0f,
                 0f,  0f,  0f, 1f, 0f,
                 1f,  1f,  1f, 0f, 1f
            },
            ColorFilterPreset.Grayscale => new float[]
            {
                0.2126f, 0.2126f, 0.2126f, 0f, 0f,
                0.7152f, 0.7152f, 0.7152f, 0f, 0f,
                0.0722f, 0.0722f, 0.0722f, 0f, 0f,
                0f,      0f,      0f,      1f, 0f,
                0f,      0f,      0f,      0f, 1f
            },
            ColorFilterPreset.InvertedGrayscale => new float[]
            {
                -0.2126f, -0.2126f, -0.2126f, 0f, 0f,
                -0.7152f, -0.7152f, -0.7152f, 0f, 0f,
                -0.0722f, -0.0722f, -0.0722f, 0f, 0f,
                 0f,       0f,       0f,      1f, 0f,
                 1f,       1f,       1f,      0f, 1f
            },
            ColorFilterPreset.Protanopia => new float[]
            {
                0.80f,  0.20f, 0.00f, 0f, 0f,
                0.258f, 0.742f,0.00f, 0f, 0f,
                0.00f,  0.142f,0.858f,0f, 0f,
                0f,     0f,    0f,    1f, 0f,
                0f,     0f,    0f,    0f, 1f
            },
            ColorFilterPreset.Deuteranopia => new float[]
            {
                0.80f,  0.20f, 0.00f, 0f, 0f,
                0.258f, 0.742f,0.00f, 0f, 0f,
                0.00f, -0.15f, 1.15f, 0f, 0f,
                0f,     0f,    0f,    1f, 0f,
                0f,     0f,    0f,    0f, 1f
            },
            ColorFilterPreset.Tritanopia => new float[]
            {
                0.95f,  0.05f, 0.00f, 0f, 0f,
                0.00f,  0.80f, 0.20f, 0f, 0f,
                0.00f,  0.433f,0.567f,0f, 0f,
                0f,     0f,    0f,    1f, 0f,
                0f,     0f,    0f,    0f, 1f
            },
            ColorFilterPreset.NightAmber => new float[]
            {
                1.00f, 0.00f, 0.00f, 0f, 0f,
                0.00f, 0.82f, 0.00f, 0f, 0f,
                0.00f, 0.00f, 0.52f, 0f, 0f,
                0f,    0f,    0f,    1f, 0f,
                0f,    0f,    0f,    0f, 1f
            },
            ColorFilterPreset.HighContrastWarm => new float[]
            {
                1.25f, 0.00f, 0.00f, 0f, 0f,
                0.00f, 1.15f, 0.00f, 0f, 0f,
                0.00f, 0.00f, 0.90f, 0f, 0f,
                0f,    0f,    0f,    1f, 0f,
               -0.08f,-0.08f,-0.08f, 0f, 1f
            },
            _ => IdentityArray()
        };

        float t = 0.5f * (1.0f - contrast) + brightness;
        float[] bcMatrix =
        {
            contrast, 0f,       0f,       0f, 0f,
            0f,       contrast, 0f,       0f, 0f,
            0f,       0f,       contrast, 0f, 0f,
            0f,       0f,       0f,       1f, 0f,
            t,        t,        t,        0f, 1f
        };

        float[] combined = Multiply5x5(baseMatrix, bcMatrix);
        return NativeMethods.MAGCOLOREFFECT.FromArray(combined);
    }

    public static string GetPresetDisplayName(ColorFilterPreset preset) => preset switch
    {
        ColorFilterPreset.None => "Normal (Sem filtro)",
        ColorFilterPreset.Invert => "Cores Invertidas",
        ColorFilterPreset.Grayscale => "Escala de Cinza",
        ColorFilterPreset.InvertedGrayscale => "Cinza Invertido",
        ColorFilterPreset.Protanopia => "Daltonismo (Protanopia)",
        ColorFilterPreset.Deuteranopia => "Daltonismo (Deuteranopia)",
        ColorFilterPreset.Tritanopia => "Daltonismo (Tritanopia)",
        ColorFilterPreset.NightAmber => "Modo Noturno (Âmbar)",
        ColorFilterPreset.HighContrastWarm => "Alto Contraste Quente",
        _ => preset.ToString()
    };

    private static float[] IdentityArray() => new float[]
    {
        1f, 0f, 0f, 0f, 0f,
        0f, 1f, 0f, 0f, 0f,
        0f, 0f, 1f, 0f, 0f,
        0f, 0f, 0f, 1f, 0f,
        0f, 0f, 0f, 0f, 1f
    };

    private static float[] Multiply5x5(float[] a, float[] b)
    {
        var result = new float[25];
        for (int row = 0; row < 5; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                float sum = 0f;
                for (int k = 0; k < 5; k++)
                {
                    sum += a[row * 5 + k] * b[k * 5 + col];
                }
                result[row * 5 + col] = sum;
            }
        }
        return result;
    }
}
