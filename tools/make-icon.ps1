# Generates the original NotepadPro application icon (multi-size .ico, PNG entries).
# Light, modern style: a softly tinted rounded tile with a white code page,
# folded corner and blue syntax lines.
# The drawing code is C# via Add-Type (C# 5 compatible for Windows PowerShell 5.1).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools/make-icon.ps1
$ErrorActionPreference = 'Stop'

$src = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public static class IconGen
{
    public static void Generate(string outPath)
    {
        int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
        Dictionary<int, byte[]> pngs = new Dictionary<int, byte[]>();
        foreach (int sz in sizes) pngs[sz] = Render((float)sz);

        MemoryStream ms = new MemoryStream();
        BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8, true);
        bw.Write((ushort)0);                 // reserved
        bw.Write((ushort)1);                 // type: icon
        bw.Write((ushort)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        foreach (int sz in sizes)
        {
            byte[] data = pngs[sz];
            int dim = sz >= 256 ? 0 : sz;
            bw.Write((byte)dim);
            bw.Write((byte)dim);
            bw.Write((byte)0);               // palette
            bw.Write((byte)0);               // reserved
            bw.Write((ushort)1);             // planes
            bw.Write((ushort)32);            // bpp
            bw.Write((uint)data.Length);
            bw.Write((uint)offset);
            offset += data.Length;
        }
        foreach (int sz in sizes) bw.Write(pngs[sz]);
        bw.Flush();
        bw.Dispose();

        string full = Path.GetFullPath(outPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllBytes(full, ms.ToArray());
        ms.Dispose();
    }

    private static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        GraphicsPath path = new GraphicsPath();
        if (r <= 0.01f)
        {
            path.AddRectangle(rect);
            return path;
        }
        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    // Page silhouette with a cut top-right corner for the folded dog-ear.
    private static GraphicsPath PagePath(float x, float y, float w, float h, float radius, float cut)
    {
        float r = Math.Min(radius, Math.Min(w, h) / 2f);
        float d = r * 2f;
        GraphicsPath path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180f, 90f);
        path.AddLine(x + r, y, x + w - cut, y);
        path.AddLine(x + w - cut, y, x + w, y + cut);
        path.AddLine(x + w, y + cut, x + w, y + h - r);
        path.AddArc(x + w - d, y + h - d, d, d, 0f, 90f);
        path.AddArc(x, y + h - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    private static byte[] Render(float size)
    {
        float s = size / 256f;
        int px = (int)size;
        Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
        Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.Clear(Color.Transparent);

        // Soft multi-layer ambient shadow under the rounded tile.
        int[] shadowAlpha = new int[] { 7, 11, 14, 12 };
        for (int i = 4; i >= 1; i--)
        {
            float grow = i * 2.2f * s;
            float dy = i * 1.7f * s;
            RectangleF sr = new RectangleF(
                24f * s - grow, 24f * s - grow + dy,
                208f * s + grow * 2f, 208f * s + grow * 2f);
            using (GraphicsPath sp = RoundedRect(sr, 52f * s + grow))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(shadowAlpha[i - 1], 36, 72, 120)))
                g.FillPath(sb, sp);
        }

        // Light rounded tile with a pale blue diagonal gradient and crisp rim.
        RectangleF tile = new RectangleF(24f * s, 24f * s, 208f * s, 208f * s);
        using (GraphicsPath tp = RoundedRect(tile, 52f * s))
        {
            using (LinearGradientBrush tb = new LinearGradientBrush(
                tile, Color.FromArgb(255, 253, 254, 255), Color.FromArgb(255, 226, 239, 255),
                LinearGradientMode.ForwardDiagonal))
                g.FillPath(tb, tp);

            float bw = Math.Max(1f, 2.6f * s);
            RectangleF rim = new RectangleF(
                tile.X + bw / 2f, tile.Y + bw / 2f,
                tile.Width - bw, tile.Height - bw);
            using (GraphicsPath rp = RoundedRect(rim, Math.Max(1f, 52f * s - bw / 2f)))
            using (Pen pen = new Pen(Color.FromArgb(255, 188, 211, 241), bw))
                g.DrawPath(pen, rp);
        }

        // Subtle top gloss for a polished, modern surface.
        RectangleF gloss = new RectangleF(35f * s, 30f * s, 186f * s, 48f * s);
        using (GraphicsPath gp = RoundedRect(gloss, 25f * s))
        using (LinearGradientBrush gb = new LinearGradientBrush(
            gloss, Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
            g.FillPath(gb, gp);

        // White code page with a soft drop shadow.
        float pl = 72f * s, pt = 54f * s, pr = 188f * s, pb = 206f * s;
        float pageR = 20f * s, cut = 32f * s;
        using (GraphicsPath shp = PagePath(pl + 2f * s, pt + 5f * s, pr - pl, pb - pt, pageR, cut))
        using (SolidBrush shb = new SolidBrush(Color.FromArgb(30, 35, 80, 140)))
            g.FillPath(shb, shp);

        using (GraphicsPath pp = PagePath(pl, pt, pr - pl, pb - pt, pageR, cut))
        {
            using (LinearGradientBrush pbBrush = new LinearGradientBrush(
                new RectangleF(pl, pt, pr - pl, pb - pt),
                Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 244, 249, 255), 90f))
                g.FillPath(pbBrush, pp);
            float pw = Math.Max(1f, 2.2f * s);
            using (Pen ppen = new Pen(Color.FromArgb(255, 200, 221, 246), pw))
            {
                ppen.LineJoin = LineJoin.Round;
                g.DrawPath(ppen, pp);
            }
        }

        // Folded top-right dog-ear in pale blue.
        using (SolidBrush flapBrush = new SolidBrush(Color.FromArgb(255, 196, 222, 255)))
            g.FillPolygon(flapBrush, new PointF[]
            {
                new PointF(pr - cut, pt),
                new PointF(pr - cut, pt + cut),
                new PointF(pr, pt + cut)
            });
        using (Pen flapPen = new Pen(Color.FromArgb(255, 163, 199, 244), Math.Max(1f, 1.8f * s)))
        {
            flapPen.LineJoin = LineJoin.Round;
            g.DrawLines(flapPen, new PointF[]
            {
                new PointF(pr - cut, pt),
                new PointF(pr - cut, pt + cut),
                new PointF(pr, pt + cut)
            });
        }

        // Syntax-highlight style lines and a small teal accent dot.
        float lx = 92f * s;
        float lh = Math.Max(1f, 12f * s);
        float lr = lh / 2f;
        RectangleF l1 = new RectangleF(lx, 92f * s, 66f * s, lh);
        using (GraphicsPath p1 = RoundedRect(l1, lr))
        using (LinearGradientBrush b1 = new LinearGradientBrush(
            l1, Color.FromArgb(255, 60, 136, 255), Color.FromArgb(255, 43, 104, 230), 0f))
            g.FillPath(b1, p1);

        RectangleF l2 = new RectangleF(lx, 120f * s, 42f * s, lh);
        using (GraphicsPath p2 = RoundedRect(l2, lr))
        using (SolidBrush b2 = new SolidBrush(Color.FromArgb(255, 126, 177, 250)))
            g.FillPath(b2, p2);

        RectangleF l3 = new RectangleF(lx, 148f * s, 54f * s, lh);
        using (GraphicsPath p3 = RoundedRect(l3, lr))
        using (SolidBrush b3 = new SolidBrush(Color.FromArgb(255, 158, 197, 250)))
            g.FillPath(b3, p3);

        RectangleF dot = new RectangleF(lx + 63f * s, 148f * s, lh, lh);
        using (SolidBrush bd = new SolidBrush(Color.FromArgb(255, 34, 184, 162)))
            g.FillEllipse(bd, dot);

        g.Dispose();

        MemoryStream outMs = new MemoryStream();
        bmp.Save(outMs, ImageFormat.Png);
        bmp.Dispose();
        return outMs.ToArray();
    }
}
'@

Add-Type -TypeDefinition $src -ReferencedAssemblies @('System.Drawing')
$root = Split-Path -Parent $PSScriptRoot
$outPath = Join-Path $root "src\NotepadPro\Resources\notepadpro.ico"
[IconGen]::Generate($outPath)
Write-Host "Icon written to $outPath ($((Get-Item $outPath).Length) bytes)"
