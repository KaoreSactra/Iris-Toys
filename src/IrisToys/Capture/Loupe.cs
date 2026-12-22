using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace IrisToys;

/// <summary>Ampliação dos pixels em volta de um ponto da foto, com o pixel central marcado.</summary>
public sealed class Loupe : Grid
{
    private const int Cells = 11;
    private const double CellSize = 14;

    private readonly WriteableBitmap _zoom = new(Cells, Cells, 96, 96, PixelFormats.Bgr32, null);
    private readonly int[] _pixels = new int[Cells * Cells];

    public Loupe()
    {
        Width = Height = Cells * CellSize;
        var image = new Image { Source = _zoom, Width = Width, Height = Height };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var disc = new Grid { Clip = new EllipseGeometry(new Point(Width / 2, Height / 2), Width / 2, Height / 2) };
        disc.Children.Add(image);

        var lines = new GeometryGroup();
        for (var i = 1; i < Cells; i++)
        {
            lines.Children.Add(new LineGeometry(new Point(i * CellSize, 0), new Point(i * CellSize, Height)));
            lines.Children.Add(new LineGeometry(new Point(0, i * CellSize), new Point(Width, i * CellSize)));
        }
        disc.Children.Add(new Path { Data = lines, Stroke = Theme.Brush("#30000000"), StrokeThickness = 1 });
        Children.Add(disc);
        Children.Add(new Ellipse { Stroke = Theme.Brush("#B79AD9"), StrokeThickness = 3 });
        Children.Add(new Rectangle
        {
            Width = CellSize,
            Height = CellSize,
            Stroke = Theme.Brush("#C7A252"),
            StrokeThickness = 2,
        });
    }

    public void Update(ScreenSnapshot snapshot, int x, int y)
    {
        const int half = Cells / 2;
        for (var row = 0; row < Cells; row++)
        for (var col = 0; col < Cells; col++)
        {
            int px = x + col - half, py = y + row - half;
            _pixels[row * Cells + col] =
                px >= 0 && py >= 0 && px < snapshot.Width && py < snapshot.Height ? snapshot.Pixel(px, py) : 0;
        }
        _zoom.WritePixels(new Int32Rect(0, 0, Cells, Cells), _pixels, Cells * 4, 0);
    }
}
