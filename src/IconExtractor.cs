using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace KDDDWJ
{
    /// <summary>
    /// 从 exe / dll 等文件里提取图标（支持多图标与 256px 高分辨率）。
    /// </summary>
    internal static class IconExtractor
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHDefExtractIcon(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIconSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint istep, IntPtr hbrFlickerFreeDraw, uint diFlags);

        public static bool CanExtract(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            string ext = (Path.GetExtension(path) ?? string.Empty).ToLowerInvariant();
            return ext == ".exe" || ext == ".dll" || ext == ".ocx" || ext == ".cpl" || ext == ".scr" || ext == ".icl";
        }

        /// <summary>文件里包含多少个图标（-1 表示查询）。</summary>
        public static int CountIcons(string path)
        {
            try
            {
                uint count = ExtractIconEx(path, -1, null, null, 0);
                return (int)count;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>提取指定序号的图标，返回 size×size 的 32 位位图（带透明通道）。</summary>
        public static Bitmap Load(string path, int index, int size)
        {
            if (index < 0) index = 0;
            if (size < 1) size = 32;
            if (size > 256) size = 256;

            IntPtr hLarge = IntPtr.Zero;
            IntPtr hSmall = IntPtr.Zero;
            try
            {
                uint iconSize = (uint)((size & 0xFFFF) | ((size & 0xFFFF) << 16));
                SHDefExtractIcon(path, index, 0, out hLarge, out hSmall, iconSize);

                IntPtr hIcon = hLarge != IntPtr.Zero ? hLarge : hSmall;
                if (hIcon == IntPtr.Zero)
                {
                    IntPtr[] large = new IntPtr[1];
                    IntPtr[] small = new IntPtr[1];
                    uint got = ExtractIconEx(path, index, large, small, 1);
                    if (got == 0) return null;
                    hLarge = large[0];
                    hSmall = small[0];
                    hIcon = hLarge != IntPtr.Zero ? hLarge : hSmall;
                }
                if (hIcon == IntPtr.Zero) return null;

                return Render(hIcon, size);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hLarge != IntPtr.Zero) DestroyIcon(hLarge);
                if (hSmall != IntPtr.Zero) DestroyIcon(hSmall);
            }
        }

        private static Bitmap Render(IntPtr hIcon, int size)
        {
            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    IntPtr hdc = graphics.GetHdc();
                    try
                    {
                        DrawIconEx(hdc, 0, 0, hIcon, size, size, 0, IntPtr.Zero, 3);
                    }
                    finally
                    {
                        graphics.ReleaseHdc(hdc);
                    }
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
    }
}
