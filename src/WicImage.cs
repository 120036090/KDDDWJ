using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KDDDWJ
{
    /// <summary>
    /// 补充解码通道：GDI+ 不认 WebP / HEIC / AVIF，但系统装了对应扩展后 WIC 可以解。
    /// 这里用 WPF 的 BitmapDecoder（内部就是 WIC）来读，读不出来返回 null。
    /// </summary>
    internal static class WicImage
    {
        public static Bitmap Load(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;

            try
            {
                BitmapDecoder decoder = BitmapDecoder.Create(
                    new Uri(file, UriKind.Absolute),
                    BitmapCreateOptions.IgnoreColorProfile,
                    BitmapCacheOption.OnLoad);

                if (decoder.Frames == null || decoder.Frames.Count == 0) return null;

                BitmapSource source = decoder.Frames[0];
                int width = source.PixelWidth;
                int height = source.PixelHeight;
                if (width <= 0 || height <= 0 || width > 20000 || height > 20000) return null;

                BitmapSource converted = source;
                if (source.Format != PixelFormats.Bgra32)
                {
                    converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                }

                int stride = width * 4;
                byte[] pixels = new byte[stride * height];
                converted.CopyPixels(pixels, stride, 0);

                Bitmap bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                BitmapData data = bitmap.LockBits(
                    new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
                return bitmap;
            }
            catch
            {
                return null;
            }
        }
    }
}
