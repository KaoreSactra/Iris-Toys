namespace IrisToys;

/// <summary>Zona em frações (0 a 1) da área útil do monitor.</summary>
public sealed class Zone
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }

    public Zone() { }
    public Zone(double x, double y, double w, double h) => (X, Y, W, H) = (x, y, w, h);
    public Zone Clone() => new(X, Y, W, H);
}

public sealed class Layout
{
    public string Name { get; set; } = "";
    public List<Zone> Zones { get; set; } = [];

    public Layout Clone(string name) => new() { Name = name, Zones = Zones.Select(z => z.Clone()).ToList() };
}

public static class Templates
{
    public static Layout Columns() => new()
    {
        Name = "Colunas",
        Zones = [new(0, 0, 1 / 3d, 1), new(1 / 3d, 0, 1 / 3d, 1), new(2 / 3d, 0, 1 / 3d, 1)],
    };

    public static Layout Grid() => new()
    {
        Name = "Grade",
        Zones = [new(0, 0, .5, .5), new(.5, 0, .5, .5), new(0, .5, .5, .5), new(.5, .5, .5, .5)],
    };

    public static Layout Focus() => new()
    {
        Name = "Principal e laterais",
        Zones = [new(0, 0, .25, 1), new(.25, 0, .5, 1), new(.75, 0, .25, 1)],
    };

    public static List<Layout> All() => [Focus(), Columns(), Grid()];
}

/// <summary>Retângulo em pixels físicos.</summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

public static class ZoneMath
{
    private const double Epsilon = 0.0005;

    /// <summary>Espaço inteiro nas bordas da tela e metade de cada lado entre zonas vizinhas.</summary>
    public static PixelRect ToPixels(Zone z, PixelRect area, int gap)
    {
        int Edge(double fraction, int start, int size, bool leading)
        {
            var raw = start + (int)Math.Round(fraction * size);
            var onScreenEdge = fraction <= Epsilon || fraction >= 1 - Epsilon;
            var inset = onScreenEdge ? gap : leading ? gap - gap / 2 : gap / 2;
            return leading ? raw + inset : raw - inset;
        }

        return new PixelRect(
            Edge(z.X, area.Left, area.Width, true),
            Edge(z.Y, area.Top, area.Height, true),
            Edge(z.X + z.W, area.Left, area.Width, false),
            Edge(z.Y + z.H, area.Top, area.Height, false));
    }

    /// <summary>Ordem de desenho: as maiores primeiro, para as menores ficarem por cima.</summary>
    public static IEnumerable<int> DrawOrder(Layout layout) =>
        Enumerable.Range(0, layout.Zones.Count).OrderByDescending(i => layout.Zones[i].W * layout.Zones[i].H);

    /// <summary>
    /// Zona sob o ponto; com zonas sobrepostas, vale a menor (a que está por cima).
    /// O vão entre zonas conta para a zona ao lado.
    /// </summary>
    public static int IndexAt(Layout layout, PixelRect area, int x, int y)
    {
        foreach (var i in DrawOrder(layout).Reverse())
            if (ToPixels(layout.Zones[i], area, 0).Contains(x, y))
                return i;
        return -1;
    }
}
