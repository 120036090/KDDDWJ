using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace KDDDWJ
{
    /// <summary>
    /// 轻量 INI 编辑器：保留文件中其它段落与键值（例如 [ViewState]），只改动我们关心的项。
    /// 写回时：文件原本是 Unicode 或内容含非 ASCII 字符时，使用 UTF-16LE + BOM（与记事本“Unicode”一致，
    /// 资源管理器能正确读取中文），否则使用无 BOM 的 UTF-8（等价于 ANSI）。
    /// </summary>
    internal sealed class IniDocument
    {
        private readonly List<string> _lines = new List<string>();

        public bool FileExisted;
        public bool WasUnicode;

        private IniDocument()
        {
        }

        public static IniDocument Load(string path)
        {
            IniDocument document = new IniDocument();
            if (!File.Exists(path)) return document;

            document.FileExisted = true;
            byte[] bytes = File.ReadAllBytes(path);

            Encoding encoding;
            int offset = 0;

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                encoding = new UnicodeEncoding(false, false);
                offset = 2;
                document.WasUnicode = true;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                encoding = new UnicodeEncoding(true, false);
                offset = 2;
                document.WasUnicode = true;
            }
            else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                encoding = new UTF8Encoding(false);
                offset = 3;
            }
            else if (LooksLikeUtf16Le(bytes))
            {
                encoding = new UnicodeEncoding(false, false);
                document.WasUnicode = true;
            }
            else
            {
                encoding = LooksLikeUtf8(bytes) ? new UTF8Encoding(false) : Encoding.Default;
            }

            string text = encoding.GetString(bytes, offset, bytes.Length - offset);
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');

            string[] parts = text.Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i == parts.Length - 1 && parts[i].Length == 0) continue;
                document._lines.Add(parts[i]);
            }
            return document;
        }

        /// <summary>没有 BOM 的 UTF-16LE（少数工具会这么写 desktop.ini）：ASCII 字符的高字节是 0。</summary>
        private static bool LooksLikeUtf16Le(byte[] bytes)
        {
            int length = Math.Min(bytes.Length, 512);
            length -= length & 1;
            if (length < 8) return false;

            int pairs = length / 2;
            int zerosOnOdd = 0;
            int zerosOnEven = 0;
            for (int i = 0; i < length; i += 2)
            {
                if (bytes[i] == 0) zerosOnEven++;
                if (bytes[i + 1] == 0) zerosOnOdd++;
            }
            return zerosOnOdd > pairs / 4 && zerosOnEven < pairs / 8;
        }

        private static bool LooksLikeUtf8(byte[] bytes)
        {
            if (bytes.Length == 0) return true;
            try
            {
                new UTF8Encoding(false, true).GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        public string Get(string section, string key)
        {
            int header = FindSection(section);
            if (header < 0) return null;

            int end = SectionEnd(header);
            for (int i = header + 1; i < end; i++)
            {
                string line = _lines[i];
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim();
                if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(eq + 1).Trim();
                }
            }
            return null;
        }

        public void Set(string section, string key, string value)
        {
            value = Sanitize(value);

            int header = FindSection(section);
            if (header < 0)
            {
                AddSection(section);
                header = _lines.Count - 1;
            }

            int end = SectionEnd(header);
            for (int i = header + 1; i < end; i++)
            {
                string line = _lines[i];
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim();
                if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                {
                    _lines[i] = key + "=" + value;
                    return;
                }
            }
            _lines.Insert(end, key + "=" + value);
        }

        public bool Remove(string section, string key)
        {
            int header = FindSection(section);
            if (header < 0) return false;

            int end = SectionEnd(header);
            bool removed = false;
            for (int i = end - 1; i > header; i--)
            {
                string line = _lines[i];
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim();
                if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                {
                    _lines.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        public bool RemoveSectionIfEmpty(string section)
        {
            int header = FindSection(section);
            if (header < 0) return false;

            int end = SectionEnd(header);
            for (int i = header + 1; i < end; i++)
            {
                if (_lines[i].Trim().Length > 0) return false;
            }
            for (int i = end - 1; i >= header; i--)
            {
                _lines.RemoveAt(i);
            }
            while (_lines.Count > 0 && _lines[_lines.Count - 1].Trim().Length == 0)
            {
                _lines.RemoveAt(_lines.Count - 1);
            }
            return true;
        }

        public bool HasContent()
        {
            foreach (string line in _lines)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith(";", StringComparison.Ordinal)) continue;
                return true;
            }
            return false;
        }

        public void Save(string path)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string line in _lines)
            {
                sb.Append(line).Append("\r\n");
            }
            string text = sb.ToString();

            Encoding encoding;
            if (NeedsUnicode())
            {
                encoding = new UnicodeEncoding(false, true);
            }
            else
            {
                encoding = new UTF8Encoding(false);
            }

            byte[] preamble = encoding.GetPreamble();
            byte[] body = encoding.GetBytes(text);
            byte[] content = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, content, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, content, preamble.Length, body.Length);

            WriteAllBytes(path, content);
        }

        /// <summary>
        /// 安全写入：带“隐藏 / 系统”属性的文件无法用 FileMode.Create(CREATE_ALWAYS) 打开，
        /// 这里改用 OpenOrCreate + SetLength(0)，可在任何属性状态下覆盖写入。
        /// </summary>
        public static void WriteAllBytes(string path, byte[] content)
        {
            // 资源管理器有时会短暂占用 desktop.ini，失败时重试几次
            Exception last = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                    {
                        stream.SetLength(0);
                        if (content.Length > 0)
                        {
                            stream.Write(content, 0, content.Length);
                        }
                    }
                    return;
                }
                catch (IOException ex)
                {
                    last = ex;
                }
                catch (UnauthorizedAccessException ex)
                {
                    last = ex;
                }
                System.Threading.Thread.Sleep(150);
            }
            throw last;
        }

        private bool NeedsUnicode()
        {
            if (WasUnicode) return true;
            foreach (string line in _lines)
            {
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] > 127) return true;
                }
            }
            return false;
        }

        private void AddSection(string section)
        {
            if (_lines.Count > 0 && _lines[_lines.Count - 1].Trim().Length > 0)
            {
                _lines.Add(string.Empty);
            }
            _lines.Add("[" + section + "]");
        }

        private int FindSection(string section)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                if (IsSectionLine(_lines[i], section)) return i;
            }
            return -1;
        }

        private int SectionEnd(int headerIndex)
        {
            for (int i = headerIndex + 1; i < _lines.Count; i++)
            {
                if (IsAnySectionLine(_lines[i])) return i;
            }
            return _lines.Count;
        }

        private static bool IsSectionLine(string line, string section)
        {
            string trimmed = line.Trim();
            if (trimmed.Length < 2) return false;
            if (trimmed[0] != '[' || trimmed[trimmed.Length - 1] != ']') return false;
            string name = trimmed.Substring(1, trimmed.Length - 2).Trim();
            return string.Equals(name, section, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAnySectionLine(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length < 2) return false;
            return trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']';
        }

        private static string Sanitize(string value)
        {
            if (value == null) return string.Empty;
            value = value.Replace("\r", " ").Replace("\n", " ");
            return value.Trim();
        }
    }
}
