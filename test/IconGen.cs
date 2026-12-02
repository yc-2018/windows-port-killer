﻿using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace PortKiller.IconGen
{
    /// <summary>生成多尺寸 ICO（经典 32bpp DIB 格式，csc /win32icon 可用）。</summary>
    internal static class IconGen
    {
        private static int Main(string[] args)
        {
            string outPath = args.Length > 0 ? args[0] : "app.ico";
            int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };

            byte[][] images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++) images[i] = RenderIcoImage(sizes[i]);

            byte[] icoBytes;
            using (MemoryStream ms = new MemoryStream())
            {
                using (BinaryWriter bw = new BinaryWriter(ms))
                {
                    bw.Write((ushort)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)sizes.Length);

                    int offset = 6 + 16 * sizes.Length;
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                        bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                        bw.Write((byte)0);
                        bw.Write((byte)0);
                        bw.Write((ushort)1);
                        bw.Write((ushort)32);
                        bw.Write(images[i].Length);
                        bw.Write(offset);
                        offset += images[i].Length;
                    }
                    for (int i = 0; i < sizes.Length; i++) bw.Write(images[i]);
                    bw.Flush();
                }
                icoBytes = ms.ToArray();
            }

            File.WriteAllBytes(outPath, icoBytes);
            Console.WriteLine("icon written: " + outPath);
            return 0;
        }

        private static byte[] RenderIcoImage(int size)
        {
            using (Bitmap bmp = RenderBitmap(size))
            {
                int xorSize = size * size * 4;
                int maskStride = ((size + 31) / 32) * 4;
                int andSize = maskStride * size;
                byte[] data = new byte[40 + xorSize + andSize];

                WriteInt32(data, 0, 40);                 // biSize
                WriteInt32(data, 4, size);               // biWidth
                WriteInt32(data, 8, size * 2);           // biHeight (XOR + AND)
                WriteInt16(data, 12, 1);                 // biPlanes
                WriteInt16(data, 14, 32);                // biBitCount
                WriteInt32(data, 16, 0);                 // BI_RGB
                WriteInt32(data, 20, xorSize + andSize); // biSizeImage

                // 像素自下而上存储
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        Color c = bmp.GetPixel(x, size - 1 - y);
                        int off = 40 + (y * size + x) * 4;
                        data[off + 0] = c.B;
                        data[off + 1] = c.G;
                        data[off + 2] = c.R;
                        data[off + 3] = c.A;
                    }
                }
                // AND 掩码保持为 0（透明由 alpha 通道表达）
                return data;
            }
        }

        private static Bitmap RenderBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                int pad = Math.Max(1, size / 32);
                Rectangle rect = new Rectangle(pad, pad, size - pad * 2, size - pad * 2);
                int radius = Math.Max(2, size / 6);
                using (GraphicsPath path = RoundRect(rect, radius))
                using (LinearGradientBrush brush = new LinearGradientBrush(
                        rect, Color.FromArgb(0, 140, 220), Color.FromArgb(0, 74, 160), LinearGradientMode.Vertical))
                {
                    g.FillPath(brush, path);
                    using (Pen pen = new Pen(Color.FromArgb(80, 255, 255, 255), Math.Max(1f, size / 64f)))
                        g.DrawPath(pen, path);
                }

                float cx = size / 2f;
                float cy = size / 2f;
                float r = size * 0.27f;
                using (Pen pen = new Pen(Color.White, Math.Max(1.5f, size / 28f)))
                {
                    g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
                    float rr = r * 0.42f;
                    g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2, rr * 2);
                }
            }
            return bmp;
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void WriteInt32(byte[] b, int off, int v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteInt16(byte[] b, int off, int v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
        }
    }
}
