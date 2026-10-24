using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace KDDDWJ
{
    /// <summary>
    /// 把任意图片转成多尺寸 .ico。
    /// 普通模式保存到数据目录（图标与文件夹分离）；便携模式保存到目标文件夹内部（.kdddwj.ico，隐藏+系统），
    /// 并用相对路径写入 desktop.ini —— 这样整个 U 盘换电脑、换盘符后图标仍然有效。
    /// </summary>
    internal static class IconLibrary
    {
        public const string PortableIconPrefix = ".kdddwj";
        public const string PortableIconName = ".kdddwj.ico";          // 旧版固定名字，仅用于兼容识别
        public const string PortableIconSearchPattern = PortableIconPrefix + "*.ico";

        /// <summary>是否是本工具放在文件夹里的图标文件（.kdddwj*.ico）。</summary>
        public static bool IsPortableIconName(string name)
        {
            return !string.IsNullOrEmpty(name)
                && name.StartsWith(PortableIconPrefix, StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>导入图标，iconResource 返回可直接写入 desktop.ini 的 IconResource 值。</summary>
        public static string ImportIco(string sourceFile, string folderPath, out string iconResource)
        {
            return ImportIco(sourceFile, folderPath, -1, out iconResource);
        }

        /// <summary>导入图标；iconIndex &gt;= 0 表示从 exe / dll 里提取第几个图标。</summary>
        public static string ImportIco(string sourceFile, string folderPath, int iconIndex, out string iconResource)
        {
            if (string.IsNullOrEmpty(sourceFile) || !File.Exists(sourceFile))
            {
                throw new FileNotFoundException("找不到图标文件：" + sourceFile);
            }

            string destination;
            if (AppPaths.IsPortable)
            {
                // 每次都用新的文件名：Windows 会按“图标文件路径”缓存，
                // 覆盖同名文件时资源管理器可能一直显示旧图标；换名字就能立即刷新。
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
                destination = Path.Combine(folderPath, PortableIconPrefix + "_" + stamp + ".ico");
            }
            else
            {
                string key = AppPaths.KeyFor(folderPath);
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
                destination = Path.Combine(AppPaths.IconsDir, key + "_" + stamp + ".ico");
                if (File.Exists(destination))
                {
                    destination = Path.Combine(AppPaths.IconsDir, key + "_" + stamp + "_" + Guid.NewGuid().ToString("N").Substring(0, 4) + ".ico");
                }
            }

            if (iconIndex >= 0)
            {
                using (Bitmap extracted = IconExtractor.Load(sourceFile, iconIndex, 256))
                {
                    if (extracted == null)
                    {
                        throw new InvalidOperationException("无法从这个文件里提取图标。");
                    }
                    IcoWriter.Write(extracted, destination);
                }
            }
            else
            {
                string extension = (Path.GetExtension(sourceFile) ?? string.Empty).ToLowerInvariant();
                if (extension == ".ico")
                {
                    using (Icon test = new Icon(sourceFile))
                    {
                        // 只是为了确认文件是有效的图标
                    }
                    File.Copy(sourceFile, destination, true);
                }
                else
                {
                    using (Image image = Image.FromFile(sourceFile))
                    {
                        IcoWriter.Write(image, destination);
                    }
                }
            }

            if (AppPaths.IsPortable)
            {
                File.SetAttributes(destination, FileAttributes.Hidden | FileAttributes.System);
                iconResource = Path.GetFileName(destination) + ",0";
            }
            else
            {
                iconResource = destination + ",0";
            }
            return destination;
        }

        public static Image LoadPreview(string file, int size)
        {
            return LoadPreview(file, size, -1);
        }

        public static Image LoadPreview(string file, int size, int iconIndex)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            try
            {
                if (iconIndex >= 0)
                {
                    return IconExtractor.Load(file, iconIndex, size);
                }

                string extension = (Path.GetExtension(file) ?? string.Empty).ToLowerInvariant();
                if (extension == ".ico")
                {
                    using (Icon icon = new Icon(file, new Size(size, size)))
                    {
                        return icon.ToBitmap();
                    }
                }

                using (Image source = Image.FromFile(file))
                {
                    Bitmap bitmap = new Bitmap(size, size);
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        graphics.SmoothingMode = SmoothingMode.HighQuality;
                        float scale = Math.Min((float)size / source.Width, (float)size / source.Height);
                        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
                        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
                        graphics.DrawImage(source, new Rectangle((size - width) / 2, (size - height) / 2, width, height));
                    }
                    return bitmap;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// 写标准 ICO 文件：256 用 PNG 压缩，其余尺寸用 32bpp BMP(DIB)，
    /// 这样资源管理器在列表 / 大图标 / 详细信息等视图下都能取到清晰尺寸。
    /// </summary>
    internal static class IcoWriter
    {
        private static readonly int[] Sizes = new int[] { 256, 128, 64, 48, 32, 24, 16 };

        public static void Write(Image source, string path)
        {
            List<byte[]> payloads = new List<byte[]>();
            List<int> dimensions = new List<int>();

            foreach (int size in Sizes)
            {
                using (Bitmap bitmap = Render(source, size))
                {
                    dimensions.Add(size);
                    payloads.Add(size == 256 ? ToPng(bitmap) : ToDib(bitmap));
                }
            }

            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)dimensions.Count);

                int offset = 6 + 16 * dimensions.Count;
                for (int i = 0; i < dimensions.Count; i++)
                {
                    int size = dimensions[i];
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((ushort)1);
                    writer.Write((ushort)32);
                    writer.Write(payloads[i].Length);
                    writer.Write(offset);
                    offset += payloads[i].Length;
                }
                for (int i = 0; i < payloads.Count; i++)
                {
                    writer.Write(payloads[i]);
                }
            }
        }

        private static Bitmap Render(Image source, int size)
        {
            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.SmoothingMode = SmoothingMode.HighQuality;
                graphics.CompositingQuality = CompositingQuality.HighQuality;

                float scale = Math.Min((float)size / source.Width, (float)size / source.Height);
                int width = Math.Max(1, (int)Math.Round(source.Width * scale));
                int height = Math.Max(1, (int)Math.Round(source.Height * scale));
                graphics.DrawImage(source, new Rectangle((size - width) / 2, (size - height) / 2, width, height));
            }
            return bitmap;
        }

        private static byte[] ToPng(Bitmap bitmap)
        {
            using (MemoryStream stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private static byte[] ToDib(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            int maskStride = ((width + 31) / 32) * 4;

            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(40);
                writer.Write(width);
                writer.Write(height * 2);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(0);
                writer.Write(width * height * 4);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);

                BitmapData data = bitmap.LockBits(
                    new Rectangle(0, 0, width, height),
                    ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppArgb);
                try
                {
                    byte[] row = new byte[width * 4];
                    for (int y = height - 1; y >= 0; y--)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                        writer.Write(row);
                    }
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                byte[] maskRow = new byte[maskStride];
                for (int y = 0; y < height; y++)
                {
                    writer.Write(maskRow);
                }
                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
