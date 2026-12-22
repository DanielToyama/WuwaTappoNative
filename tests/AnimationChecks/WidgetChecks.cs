using System.Drawing.Imaging;
using WuwatappoNative.Core;
using WuwatappoNative.Pet;

internal static partial class Program
{
    static void CheckWidgets()
    {
        var cfg = new WidgetConfig { Anchor = "bar", Width = 136, Height = 32 };
        var edge = cfg with { Anchor = "overlay", X = 271, Y = 298, Width = 1, Height = 1 };
        Assert(Enumerable.Range(25, 176).All(percent =>
        {
            int width = (int)Math.Round(PetComposer.WindowW * percent / 100.0);
            float scale = width / (float)PetComposer.WindowW;
            var bar = WidgetLayer.Bounds(cfg, scale);
            return bar.Bottom == Math.Round(PetComposer.CounterRect.Bottom * scale)
                && new Rectangle(0, 0, width, bar.Top).Contains(WidgetLayer.Bounds(edge, scale));
        }), "At every pet size, overlays must fit above the bar and the bar must end at the strip edge.");

        using var image = new Bitmap(102, 24);
        using (var g = Graphics.FromImage(image)) g.Clear(Color.Magenta);
        using var frame = new Bitmap(204, 256, PixelFormat.Format32bppPArgb);
        var frames = new PetFrames();
        var info = new PetComposer.Info { Clicks = 731, BarImage = image };
        PetComposer.ComposeInto(frame, frames, 1, 1, info);
        Assert(frame.GetPixel(70, 235).ToArgb() == Color.Magenta.ToArgb(), "Bar must paint the widget.");
        Assert(frame.GetPixel(18, 224).ToArgb() != Color.Magenta.ToArgb(), "Opaque widgets must respect rounded corners.");
        // 图片、底栏和文字同色时，两种画法只剩边缘可比。
        info.BarColor = info.BarTextColor = Color.Magenta;
        info.BarImage = null;
        using var native = new Bitmap(204, 256, PixelFormat.Format32bppPArgb);
        PetComposer.ComposeInto(native, frames, 1, 1, info);
        info.BarImage = image;
        PetComposer.ComposeInto(frame, frames, 1, 1, info);
        SamePixels(native, frame, "Opaque widgets must keep the smooth edge of the native bar", 2);

        var area = new Rectangle(-1920, 0, 1920, 1040);
        var body = new Rectangle(24, 120, 202, 211);
        var overlay = cfg with { Anchor = "overlay", X = 57, Y = 128 };
        Rectangle Detail(WidgetConfig config, int x, int y, Size size)
        {
            var anchor = WidgetLayer.DetailAnchor(config, 1);
            anchor.Offset(x, y);
            var pet = body;
            pet.Offset(x, y);
            return new Rectangle(WidgetPopup.Position(area, anchor, pet, size, 4), size);
        }
        var covered =
            from config in new[] { cfg, overlay, overlay with { Y = 40 } }
            from detail in new[] { new Size(202, 80), new Size(272, 280) }
            from x in Enumerable.Range(area.Left - 24, area.Width - 201)
            from y in Enumerable.Range(0, 40).Select(i => area.Top - 120 + i * 21)
            let placed = Detail(config, x, y, detail)
            where !area.Contains(placed) || placed.IntersectsWith(new Rectangle(x + 24, y + 120, 202, 211))
            select $"{config.Anchor} {placed} for pet at {x},{y}";
        Assert(covered.FirstOrDefault() is null, "Details must stay on screen without covering the pet: " + covered.FirstOrDefault());
        Assert(Detail(cfg, -900, 300, new Size(202, 80)).Location == new Point(-876, 635)
            && Detail(cfg, -900, 709, new Size(202, 80)).Location == new Point(-876, 745)
            && Detail(overlay, -900, 300, new Size(202, 80)).Location == new Point(-876, 336),
            "Details must line up with the bar and open on the nearest side that has room.");
        Console.WriteLine("PASS: widget bar edges, overlay bounds and popup placement.");
    }
}
