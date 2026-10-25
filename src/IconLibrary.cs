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

            string destination = BuildDestination(folderPath);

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
                // 按文件内容判断，不依赖后缀：很多图片是从网上下载的，后缀五花八门
                int iconType = DetectIconFileType(sourceFile);
                if (iconType != 0)
                {
                    // 不直接复制源文件：很多 .ico 所有尺寸都用 PNG 压缩，
                    // 资源管理器在大图标视图下不认这种帧，会退回默认文件夹图标。
                    // 统一重新编码成“256 用 PNG、其余用 DIB”的标准格式。
                    Bitmap best = WicImage.Load(sourceFile);   // WIC 能正确解 PNG 帧
                    if (best == null)
                    {
                        try
                        {
                            using (Icon icon = new Icon(sourceFile, new Size(256, 256)))
                            {
                                best = icon.ToBitmap();
                            }
                        }
                        catch
                        {
                        }
                    }
                    if (best == null)
                    {
                        throw new InvalidOperationException("无法读取这个图标文件（可能已损坏）。");
                    }

                    using (best)
                    {
                        IcoWriter.Write(best, destination);
                    }
                }
                else
                {
                    // 先用 GDI+，不认的格式（webp / heic / avif 等）再交给 WIC
                    Image image = null;
                    try
                    {
                        image = Image.FromFile(sourceFile);
                    }
                    catch
                    {
                        image = WicImage.Load(sourceFile);
                    }

                    if (image == null)
                    {
                        throw new InvalidOperationException("无法读取这个图片文件（格式不受支持）。");
                    }

                    using (image)
                    {
                        IcoWriter.Write(image, destination);
                    }
                }
            }

            return FinishIcon(destination, out iconResource);
        }

        /// <summary>把内存里画好的图片直接写成文件夹图标（常用图标用）。</summary>
        public static string ImportGenerated(Bitmap source, string folderPath, out string iconResource)
        {
            if (source == null) throw new ArgumentNullException("source");
            string destination = BuildDestination(folderPath);
            IcoWriter.Write(source, destination);
            return FinishIcon(destination, out iconResource);
        }

        private static string BuildDestination(string folderPath)
        {
            if (AppPaths.IsPortable)
            {
                // 每次都用新的文件名：Windows 会按“图标文件路径”缓存，
                // 覆盖同名文件时资源管理器可能一直显示旧图标；换名字就能立即刷新。
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
                return Path.Combine(folderPath, PortableIconPrefix + "_" + stamp + ".ico");
            }

            string key = AppPaths.KeyFor(folderPath);
            string stamp2 = DateTime.Now.ToString("yyyyMMddHHmmssfff");
            string destination = Path.Combine(AppPaths.IconsDir, key + "_" + stamp2 + ".ico");
            if (File.Exists(destination))
            {
                destination = Path.Combine(AppPaths.IconsDir, key + "_" + stamp2 + "_" + Guid.NewGuid().ToString("N").Substring(0, 4) + ".ico");
            }
            return destination;
        }

        private static string FinishIcon(string destination, out string iconResource)
        {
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

                // 图标 / 光标按内容识别，多尺寸时取最清晰的一帧
                if (DetectIconFileType(file) != 0)
                {
                    // WIC 能正确解 PNG 压缩的 .ico；System.Drawing 会读出花屏
                    using (Bitmap viaWic = WicImage.Load(file))
                    {
                        if (viaWic != null) return RenderThumb(viaWic, size);
                    }

                    try
                    {
                        using (Icon icon = new Icon(file, new Size(size, size)))
                        {
                            return icon.ToBitmap();
                        }
                    }
                    catch
                    {
                    }

                    try
                    {
                        using (Icon icon = new Icon(file))
                        {
                            return icon.ToBitmap();
                        }
                    }
                    catch
                    {
                    }
                    return null;
                }

                Image source = null;
                try
                {
                    source = Image.FromFile(file);
                }
                catch
                {
                    source = WicImage.Load(file);
                }

                if (source == null) return null;

                using (source)
                {
                    return RenderThumb(source, size);
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>把任意尺寸的图片等比缩放到 size×size 的透明画布上。</summary>
        private static Bitmap RenderThumb(Image source, int size)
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

        /// <summary>按文件头判断：0=不是图标，1=ico，2=cur。</summary>
        public static int DetectIconFileType(string file)
        {
            try
            {
                using (FileStream stream = File.OpenRead(file))
                {
                    byte[] head = new byte[4];
                    if (stream.Read(head, 0, 4) < 4) return 0;
                    if (head[0] == 0 && head[1] == 0 && head[2] == 1 && head[3] == 0) return 1;
                    if (head[0] == 0 && head[1] == 0 && head[2] == 2 && head[3] == 0) return 2;
                }
            }
            catch
            {
            }
            return 0;
        }

        /// <summary>按文件头判断是不是能处理的图片（不依赖后缀）。</summary>
        public static bool LooksLikeImage(string file)
        {
            try
            {
                using (FileStream stream = File.OpenRead(file))
                {
                    byte[] head = new byte[64];
                    int read = stream.Read(head, 0, head.Length);
                    if (read < 4) return false;

                    // PNG
                    if (head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47) return true;
                    // JPEG
                    if (head[0] == 0xFF && head[1] == 0xD8) return true;
                    // GIF
                    if (head[0] == 0x47 && head[1] == 0x49 && head[2] == 0x46) return true;
                    // BMP
                    if (head[0] == 0x42 && head[1] == 0x4D) return true;
                    // TIFF
                    if (head[0] == 0x49 && head[1] == 0x49 && head[2] == 0x2A) return true;
                    if (head[0] == 0x4D && head[1] == 0x4D && head[2] == 0x00 && head[3] == 0x2A) return true;
                    // ICO / CUR
                    if (head[0] == 0 && head[1] == 0 && (head[2] == 1 || head[2] == 2)) return true;
                    // WMF（可放置）/ EMF
                    if (head[0] == 0xD7 && head[1] == 0xCD && head[2] == 0xC6 && head[3] == 0x9A) return true;
                    if (read >= 44 && head[0] == 0x01 && head[1] == 0x00 && head[2] == 0x00 && head[3] == 0x00
                        && head[40] == 0x20 && head[41] == 0x45 && head[42] == 0x4D && head[43] == 0x46) return true;
                    // WebP / AVIF / HEIC（ftyp）
                    if (head[0] == 0x52 && head[1] == 0x49 && head[2] == 0x46 && head[3] == 0x46
                        && head[8] == 0x57 && head[9] == 0x45 && head[10] == 0x42 && head[11] == 0x50) return true;
                    if (head[4] == 0x66 && head[5] == 0x74 && head[6] == 0x79 && head[7] == 0x70) return true;
                }
            }
            catch
            {
            }
            return false;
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
