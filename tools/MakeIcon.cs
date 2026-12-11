// Build-time helper: draws the Touchpad Booster icon and writes a multi-size .ico file.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

internal static class MakeIcon
{
    private static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = new List<byte[]>();
        foreach (int s in sizes)
        {
            using (var bmp = Render(s))
                images.Add(s >= 256 ? Png(bmp) : Dib(bmp));
        }

        using (var fs = File.Create(args[0]))
        using (var w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) w.Write(img);
        }
        if (args.Length > 1)
            using (var big = Render(256)) big.Save(args[1], ImageFormat.Png);
    }

    private static Bitmap Render(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float k = size / 256f;
            g.ScaleTransform(k, k);

            // Rounded-square background with a blue-to-violet gradient.
            var rect = new RectangleF(8, 8, 240, 240);
            using (var path = RoundRect(rect, 58))
            using (var brush = new LinearGradientBrush(new PointF(8, 8), new PointF(248, 248), Color.FromArgb(37, 99, 235), Color.FromArgb(124, 58, 237)))
                g.FillPath(brush, path);

            // Speed lines.
            float lw = size <= 24 ? 26 : 20;
            using (var pen = new Pen(Color.FromArgb(215, 255, 255, 255), lw))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, 46, 104, 100, 104);
                g.DrawLine(pen, 34, 146, 96, 146);
                if (size > 24) g.DrawLine(pen, 54, 188, 102, 188);
            }

            // Cursor arrow.
            var arrow = new[]
            {
                new PointF(0, 0), new PointF(0, 152), new PointF(38, 116), new PointF(62, 172),
                new PointF(88, 160), new PointF(64, 106), new PointF(114, 106)
            };
            using (var m = new Matrix())
            {
                m.Translate(118, 50);
                m.Scale(0.98f, 0.98f);
                m.TransformPoints(arrow);
            }
            using (var path = new GraphicsPath())
            {
                path.AddPolygon(arrow);
                using (var shadow = new Pen(Color.FromArgb(70, 20, 10, 60), 14)) { shadow.LineJoin = LineJoin.Round; g.DrawPath(shadow, path); }
                g.FillPath(Brushes.White, path);
            }
        }
        return bmp;
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static byte[] Png(Bitmap bmp)
    {
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
    }

    // Classic 32-bit DIB icon entry: header, bottom-up BGRA pixels, then a 1-bit AND mask.
    private static byte[] Dib(Bitmap bmp)
    {
        int n = bmp.Width;
        var data = bmp.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var pixels = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * n * 4, n * 4);
        bmp.UnlockBits(data);

        int maskStride = ((n + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32);
            w.Write(0); w.Write(n * n * 4 + maskStride * n); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = n - 1; y >= 0; y--) w.Write(pixels, y * n * 4, n * 4);
            for (int y = n - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < n; x++)
                    if (pixels[(y * n + x) * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                w.Write(row);
            }
            return ms.ToArray();
        }
    }
}
