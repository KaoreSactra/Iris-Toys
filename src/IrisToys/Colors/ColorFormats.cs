using System.IO;
using System.Text.Json;

namespace IrisToys;

public enum ColorFormat { Hex, Rgb, Hsl, Hsv, Cmyk }

/// <summary>Cores como 0xRRGGBB.</summary>
public static class ColorText
{
    public static string Format(int rgb, ColorFormat format)
    {
        var (r, g, b) = Channels(rgb);
        var (h, s, l) = ToHsl(rgb);
        double max = Math.Max(r, Math.Max(g, b)) / 255d, min = Math.Min(r, Math.Min(g, b)) / 255d;

        switch (format)
        {
            case ColorFormat.Rgb:
                return $"rgb({r}, {g}, {b})";
            case ColorFormat.Hsl:
                return FormattableString.Invariant($"hsl({h:0}, {s * 100:0}%, {l * 100:0}%)");
            case ColorFormat.Hsv:
                var saturation = max == 0 ? 0 : (max - min) / max;
                return FormattableString.Invariant($"hsv({h:0}, {saturation * 100:0}%, {max * 100:0}%)");
            case ColorFormat.Cmyk:
                var k = 1 - max;
                double Ink(int channel) => max == 0 ? 0 : (1 - channel / 255d - k) / max * 100;
                return FormattableString.Invariant(
                    $"cmyk({Ink(r):0}%, {Ink(g):0}%, {Ink(b):0}%, {k * 100:0}%)");
            default:
                return $"#{rgb:X6}";
        }
    }

    /// <summary>Do mais claro ao mais escuro, com a própria cor no meio.</summary>
    public static IEnumerable<int> Shades(int rgb)
    {
        for (var step = 4; step >= -4; step--)
            yield return Mix(rgb, step > 0 ? 0xFFFFFF : 0x000000, Math.Abs(step) * 0.2);
    }

    /// <summary>Complementar, análogas e tríade, girando o matiz.</summary>
    public static IEnumerable<(string Name, int Rgb)> Harmonies(int rgb)
    {
        var (h, s, l) = ToHsl(rgb);
        yield return ("Complementar", FromHsl(h + 180, s, l));
        yield return ("Análoga −30°", FromHsl(h - 30, s, l));
        yield return ("Análoga +30°", FromHsl(h + 30, s, l));
        yield return ("Tríade +120°", FromHsl(h + 120, s, l));
        yield return ("Tríade +240°", FromHsl(h + 240, s, l));
    }

    private static (int R, int G, int B) Channels(int rgb) => (rgb >> 16 & 0xFF, rgb >> 8 & 0xFF, rgb & 0xFF);

    private static int Mix(int from, int to, double amount)
    {
        var a = Channels(from);
        var b = Channels(to);
        int Lerp(int x, int y) => (int)Math.Round(x + (y - x) * amount);
        return Lerp(a.R, b.R) << 16 | Lerp(a.G, b.G) << 8 | Lerp(a.B, b.B);
    }

    private static (double H, double S, double L) ToHsl(int rgb)
    {
        var (r, g, b) = Channels(rgb);
        var c = System.Drawing.Color.FromArgb(r, g, b);
        return (c.GetHue(), c.GetSaturation(), c.GetBrightness());
    }

    private static int FromHsl(double h, double s, double l)
    {
        h = (h % 360 + 360) % 360;
        var chroma = (1 - Math.Abs(2 * l - 1)) * s;
        var second = chroma * (1 - Math.Abs(h / 60 % 2 - 1));
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (chroma, second, 0d),
            1 => (second, chroma, 0d),
            2 => (0d, chroma, second),
            3 => (0d, second, chroma),
            4 => (second, 0d, chroma),
            _ => (chroma, 0d, second),
        };
        var lift = l - chroma / 2;
        int Byte(double v) => Math.Clamp((int)Math.Round((v + lift) * 255), 0, 255);
        return Byte(r) << 16 | Byte(g) << 8 | Byte(b);
    }
}

public sealed class Palette
{
    public string Name { get; set; } = "";
    public List<int> Colors { get; set; } = [];
}

/// <summary>Formato preferido, histórico e paletas salvas (colors.json).</summary>
public sealed class ColorSettings
{
    private const int MaxHistory = 24;

    public ColorFormat Format { get; set; } = ColorFormat.Hex;
    public List<int> History { get; set; } = [];
    public List<Palette> Palettes { get; set; } = [];

    private static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IrisToys", "colors.json");

    public static ColorSettings Load()
    {
        if (!File.Exists(FilePath)) return new ColorSettings();
        try
        {
            var loaded = JsonSerializer.Deserialize<ColorSettings>(File.ReadAllText(FilePath)) ?? new ColorSettings();
            loaded.Sanitize();
            return loaded;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Guarda o arquivo ilegível antes que o próximo salvamento apague as paletas.
            try { File.Copy(FilePath, FilePath + ".bak", true); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new ColorSettings();
        }
    }

    public void Remember(int rgb)
    {
        History.Remove(rgb);
        History.Insert(0, rgb);
        if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
        Save();
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void Sanitize()
    {
        static bool Valid(int c) => c is >= 0 and <= 0xFFFFFF;

        if (!Enum.IsDefined(Format)) Format = ColorFormat.Hex;
        History = (History ?? []).Where(Valid).Take(MaxHistory).ToList();
        Palettes = (Palettes ?? []).Where(p => p is not null).ToList();
        foreach (var palette in Palettes)
        {
            palette.Name = string.IsNullOrWhiteSpace(palette.Name) ? "Paleta" : palette.Name;
            palette.Colors = (palette.Colors ?? []).Where(Valid).ToList();
        }
    }
}
