using System.Windows.Media;

namespace DiskLens.Views;

public static class SunburstPalette
{
    private static readonly double[] BaseHues =
    {
        0.56, // Electric Blue / Cyan
        0.95, // Coral Rose
        0.09, // Warm Amber / Orange
        0.42, // Emerald Mint
        0.74, // Vivid Violet
        0.14, // Golden Yellow
        0.50, // Teal
        0.84, // Magenta Orchid
        0.63, // Cobalt Indigo
        0.30  // Lime Leaf
    };

    public static double TopLevelHue(int index)
    {
        double baseHue = BaseHues[index % BaseHues.Length];
        int cycle = index / BaseHues.Length;
        double offset = cycle * 0.037;
        return (baseHue + offset) % 1.0;
    }

    public static Color GetColor(double hue, int depth, int siblingIndex, bool isDirectory)
    {
        double hueShift = ((siblingIndex % 5) - 2.0) * 0.012;
        double finalHue = (hue + hueShift + 1.0) % 1.0;

        double depthFactor = Math.Max(0, depth - 1);
        double baseSat = isDirectory ? 0.78 : 0.52;
        double sat = Math.Max(0.32, baseSat - depthFactor * 0.07);

        double baseBri = isDirectory ? 0.90 : 0.80;
        double bri = Math.Max(0.48, baseBri - depthFactor * 0.065);

        return FromHsb(finalHue, sat, bri);
    }

    public static Color TopLevelColor(int index, bool isDirectory)
    {
        return GetColor(TopLevelHue(index), 1, 0, isDirectory);
    }

    private static Color FromHsb(double h, double s, double v)
    {
        double hh = (h % 1.0) * 6.0;
        int sector = (int)Math.Floor(hh);
        double f = hh - sector;
        double p = v * (1.0 - s);
        double q = v * (1.0 - f * s);
        double t = v * (1.0 - (1.0 - f) * s);

        (double r, double g, double b) = sector switch
        {
            0 => (v, t, p),
            1 => (q, v, p),
            2 => (p, v, t),
            3 => (p, q, v),
            4 => (t, p, v),
            _ => (v, p, q)
        };

        return Color.FromRgb(
            (byte)Math.Clamp((int)Math.Round(r * 255), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g * 255), 0, 255),
            (byte)Math.Clamp((int)Math.Round(b * 255), 0, 255)
        );
    }
}
