using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WuwatappoNative.Pet;

/// <summary>
/// 预渲染圆角阴影：先画到透明位图并做一次 Alpha 盒式模糊，绘制热路径只做 DrawImage。
/// 底板/底栏共用，尺寸或颜色变化时才重建。
/// </summary>
internal static class PreRenderedShadow
{
    internal static Bitmap BuildRounded(int width, int height, int radius, int blur, Color color)
    {
        int pad = blur * 2;
        var bitmap = new Bitmap(width + pad * 2, height + pad * 2, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = PetComposer.Rounded(new RectangleF(pad, pad, width, height), radius);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }
        BlurAlpha(bitmap, blur, color);
        return bitmap;
    }

    /// <summary>只模糊 Alpha 通道；透明像素的 RGB 是 0，必须统一写回阴影色，否则边缘会发黑。</summary>
    static void BlurAlpha(Bitmap bitmap, int radius, Color color)
    {
        if (radius <= 0) return;
        int w = bitmap.Width, h = bitmap.Height;
        if (w <= 0 || h <= 0) return;
        var rect = new Rectangle(0, 0, w, h);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int stride = data.Stride;
        byte[] source = new byte[stride * h];
        byte[] horizontal = new byte[source.Length];
        byte[] result = new byte[source.Length];
        try
        {
            Marshal.Copy(data.Scan0, source, 0, source.Length);
            Buffer.BlockCopy(source, 0, horizontal, 0, source.Length);
            Buffer.BlockCopy(source, 0, result, 0, source.Length);
            int window = radius * 2 + 1;

            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int sum = 0;
                    for (int dx = -radius; dx <= radius; dx++)
                        sum += source[row + Math.Clamp(x + dx, 0, w - 1) * 4 + 3];
                    horizontal[row + x * 4 + 3] = (byte)(sum / window);
                }
            }

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int sum = 0;
                    for (int dy = -radius; dy <= radius; dy++)
                        sum += horizontal[Math.Clamp(y + dy, 0, h - 1) * stride + x * 4 + 3];
                    int at = y * stride + x * 4;
                    result[at] = color.R;
                    result[at + 1] = color.G;
                    result[at + 2] = color.B;
                    result[at + 3] = (byte)(sum / window);
                }
            }

            Marshal.Copy(result, 0, data.Scan0, result.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
