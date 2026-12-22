using System.Windows.Forms;
using Drawing = System.Drawing;

namespace IrisToys;

/// <summary>Menu da bandeja no tema noturno.</summary>
internal sealed class TrayRenderer : ToolStripProfessionalRenderer
{
    private static readonly Drawing.Color Night = Drawing.Color.FromArgb(0x10, 0x0E, 0x26);
    private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(0x3D, 0x24, 0x66);
    private static readonly Drawing.Color Text = Drawing.Color.FromArgb(0xF5, 0xF1, 0xFB);
    private static readonly Drawing.Color Muted = Drawing.Color.FromArgb(0x8E, 0x86, 0xA8);
    private static readonly Drawing.Color Gold = Drawing.Color.FromArgb(0xC7, 0xA2, 0x52);

    public TrayRenderer() : base(new Colors()) => RoundedEdges = false;

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Text : Muted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Text;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        using var brush = new Drawing.SolidBrush(Gold);
        var box = e.ImageRectangle;
        var size = Math.Max(6, box.Height / 3);
        e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillEllipse(brush, box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size);
    }

    private sealed class Colors : ProfessionalColorTable
    {
        public override Drawing.Color ToolStripDropDownBackground => Night;
        public override Drawing.Color ImageMarginGradientBegin => Night;
        public override Drawing.Color ImageMarginGradientMiddle => Night;
        public override Drawing.Color ImageMarginGradientEnd => Night;
        public override Drawing.Color MenuBorder => Hover;
        public override Drawing.Color MenuItemBorder => Hover;
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color SeparatorDark => Hover;
        public override Drawing.Color SeparatorLight => Night;
    }
}
