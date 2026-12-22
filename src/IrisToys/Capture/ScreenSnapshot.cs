using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace IrisToys;

/// <summary>Foto de um monitor, em pixels físicos.</summary>
public sealed class ScreenSnapshot
{
    private readonly int[] _pixels;

    public PixelRect Bounds { get; }
    public BitmapSource Image { get; }
    public int Width => Bounds.Width;
    public int Height => Bounds.Height;

    private ScreenSnapshot(PixelRect bounds, int[] pixels)
    {
        Bounds = bounds;
        _pixels = pixels;
        Image = BitmapSource.Create(bounds.Width, bounds.Height, 96, 96, PixelFormats.Bgr32, null,
            pixels, bounds.Width * 4);
        Image.Freeze();
    }

    /// <summary>Cor como 0xRRGGBB. Coordenadas relativas ao monitor.</summary>
    public int Pixel(int x, int y) => _pixels[y * Width + x] & 0xFFFFFF;

    public static ScreenSnapshot Capture(PixelRect bounds)
    {
        using var bitmap = new Drawing.Bitmap(bounds.Width, bounds.Height, Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size);

        var data = bitmap.LockBits(new Drawing.Rectangle(0, 0, bounds.Width, bounds.Height),
            Drawing.Imaging.ImageLockMode.ReadOnly, bitmap.PixelFormat);
        var pixels = new int[bounds.Width * bounds.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); // 32 bpp: sem sobra no fim das linhas
        bitmap.UnlockBits(data);

        return new ScreenSnapshot(bounds, pixels);
    }
}
