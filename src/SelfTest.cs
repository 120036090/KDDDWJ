using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace KDDDWJ
{
    /// <summary>
    /// 命令行自检：在临时目录里真实执行一次“应用 + 还原”，校验 desktop.ini 内容、文件属性与 Shell 解析结果。
    /// 用法：KDDDWJ.exe --selftest
    /// 环境变量：FIS_SELFTEST_ROOT 指定临时目录；FIS_SELFTEST_OUT 指定结果输出文件。
    /// </summary>
    internal static class SelfTest
    {
        private static StringBuilder _output;
        private static int _failures;

        public static int Run()
        {
            _output = new StringBuilder();
            _failures = 0;

            string root = Environment.GetEnvironmentVariable("FIS_SELFTEST_ROOT");
            if (string.IsNullOrEmpty(root))
            {
                root = Path.Combine(Path.GetTempPath(), "KDDDWJSelfTest");
            }
            string work = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);

            _output.AppendLine("看得懂的文件 自检");
            _output.AppendLine("工作目录: " + work);
            _output.AppendLine("程序目录: " + AppPaths.ExeDirectory);
            _output.AppendLine("运行模式: " + (AppPaths.IsPortable ? "便携（数据放 exe 旁边，图标放目标文件夹内）" : "普通（数据在 %LOCALAPPDATA%）"));
            _output.AppendLine("数据目录: " + AppPaths.Root);
            _output.AppendLine();

            try
            {
                ScenarioBasic(work);
                ScenarioExistingIni(work);
                ScenarioApplyRestoreApply(work);
                ScenarioExtractIcon(work);
            }
            catch (Exception ex)
            {
                Fail("自检过程中出现未捕获异常", ex.ToString());
            }
            finally
            {
                try { Directory.Delete(work, true); }
                catch { }
            }

            _output.AppendLine();
            _output.AppendLine(_failures == 0 ? "结果：全部通过" : "结果：失败 " + _failures + " 项");

            string text = _output.ToString();
            try { Console.WriteLine(text); }
            catch { }

            string outputFile = Environment.GetEnvironmentVariable("FIS_SELFTEST_OUT");
            if (string.IsNullOrEmpty(outputFile))
            {
                outputFile = Path.Combine(root, "selftest.log");
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputFile));
                File.WriteAllText(outputFile, text, new UTF8Encoding(false));
            }
            catch { }

            return _failures == 0 ? 0 : 1;
        }

        private static void ScenarioBasic(string work)
        {
            Section("场景 1：全新文件夹 + 中文显示名 + 自定义图标");

            string target = Path.Combine(work, "PlainFolder");
            Directory.CreateDirectory(target);

            string sourceImage = Path.Combine(work, "source.png");
            using (Bitmap bitmap = new Bitmap(512, 512))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                using (SolidBrush circle = new SolidBrush(Color.FromArgb(255, 0, 120, 215)))
                using (SolidBrush square = new SolidBrush(Color.White))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.FillEllipse(circle, 32, 32, 448, 448);
                    graphics.FillRectangle(square, 160, 176, 192, 160);
                }
                bitmap.Save(sourceImage, ImageFormat.Png);
            }

            string iconResource;
            string ico = IconLibrary.ImportIco(sourceImage, target, out iconResource);
            Check("生成的 .ico 存在", File.Exists(ico), ico);
            byte[] icoBytes = File.ReadAllBytes(ico);
            Check("ICO 文件头正确",
                icoBytes.Length > 6 && icoBytes[0] == 0 && icoBytes[1] == 0 && icoBytes[2] == 1 && icoBytes[3] == 0,
                "大小 " + icoBytes.Length + " 字节");
            Check("ICO 内含 7 个尺寸", icoBytes.Length > 6 && icoBytes[4] == 7, "count=" + icoBytes[4]);

            OpResult result = FolderCustomizer.Apply(target, iconResource, "中文显示名");
            Check("应用成功", result.Ok, result.Message);

            string ini = Path.Combine(target, "desktop.ini");
            Check("desktop.ini 已生成", File.Exists(ini), ini);

            if (File.Exists(ini))
            {
                FileAttributes iniAttributes = File.GetAttributes(ini);
                Check("desktop.ini 为 隐藏+系统 属性",
                    (iniAttributes & FileAttributes.Hidden) != 0 && (iniAttributes & FileAttributes.System) != 0,
                    iniAttributes.ToString());

                byte[] head = new byte[2];
                using (FileStream stream = File.OpenRead(ini)) stream.Read(head, 0, 2);
                Check("desktop.ini 使用 Unicode(带 BOM) 编码",
                    head[0] == 0xFF && head[1] == 0xFE,
                    "BOM=" + head[0].ToString("x2") + head[1].ToString("x2"));

                IniDocument document = IniDocument.Load(ini);
                string name = document.Get(".ShellClassInfo", "LocalizedResourceName");
                string icon = document.Get(".ShellClassInfo", "IconResource");
                string resolved = FolderCustomizer.IconResourceToFile(icon, target);
                Check("LocalizedResourceName 写入正确", name == "中文显示名", "实际=" + (name ?? "(空)"));
                Check("IconResource 写入正确", icon == iconResource, "实际=" + (icon ?? "(空)"));
                Check("IconResource 能解析到真实图标文件",
                    resolved != null && File.Exists(resolved),
                    "解析为 " + (resolved ?? "(空)"));
                Check("便携模式下图标放在文件夹内（相对路径）",
                    !AppPaths.IsPortable || (icon != null && IconLibrary.IsPortableIconName(icon.Split(',')[0])),
                    "模式=" + (AppPaths.IsPortable ? "便携" : "普通") + " IconResource=" + (icon ?? "(空)"));
            }

            FileAttributes folderAttributes = File.GetAttributes(target);
            Check("文件夹已设置“系统”属性（资源管理器据此读取 desktop.ini）",
                (folderAttributes & FileAttributes.System) != 0, folderAttributes.ToString());
            Check("真实文件夹名未改变", Directory.Exists(target) && Path.GetFileName(target) == "PlainFolder", target);

            string shellName = ShellProbe.GetDisplayName(target);
            Check("Shell 解析出的显示名称为中文名", shellName == "中文显示名", "Shell 返回=" + (shellName ?? "(null)"));

            result = FolderCustomizer.Restore(target);
            Check("还原成功", result.Ok, result.Message);
            Check("desktop.ini 已删除", !File.Exists(ini), "");
            Check("还原后图标文件也已清理（文件夹内不留东西）",
                Directory.GetFiles(target, IconLibrary.PortableIconSearchPattern).Length == 0,
                "");
            folderAttributes = File.GetAttributes(target);
            Check("文件夹“系统”属性已清除", (folderAttributes & FileAttributes.System) == 0, folderAttributes.ToString());
            Check("还原后文件夹仍然存在", Directory.Exists(target), target);
            Check("还原后显示名恢复为真实名称",
                (ShellProbe.GetDisplayName(target) ?? "") == "PlainFolder",
                "Shell 返回=" + (ShellProbe.GetDisplayName(target) ?? "(null)"));
        }

        private static void ScenarioExistingIni(string work)
        {
            Section("场景 2：文件夹已有 desktop.ini，验证“只追加、可完整还原”");

            string target = Path.Combine(work, "ExistingIni");
            Directory.CreateDirectory(target);
            string ini = Path.Combine(target, "desktop.ini");

            string original = "[ViewState]\r\nMode=\r\nFolderType=Pictures\r\n\r\n[.ShellClassInfo]\r\nInfoTip=原有提示\r\n";
            File.WriteAllText(ini, original, Encoding.Default);
            File.SetAttributes(ini, FileAttributes.Hidden | FileAttributes.System);
            File.SetAttributes(target, FileAttributes.System);

            OpResult result = FolderCustomizer.Apply(target, null, "仅改名称");
            Check("应用成功", result.Ok, result.Message);

            IniDocument document = IniDocument.Load(ini);
            Check("原有 [ViewState] 段落保留",
                document.Get("ViewState", "FolderType") == "Pictures",
                "实际=" + (document.Get("ViewState", "FolderType") ?? "(空)"));
            Check("无关的 InfoTip 键未被改动",
                document.Get(".ShellClassInfo", "InfoTip") == "原有提示",
                "实际=" + (document.Get(".ShellClassInfo", "InfoTip") ?? "(空)"));
            Check("新的显示名称写入",
                document.Get(".ShellClassInfo", "LocalizedResourceName") == "仅改名称",
                "实际=" + (document.Get(".ShellClassInfo", "LocalizedResourceName") ?? "(空)"));

            OpResult again = FolderCustomizer.Apply(target, null, "再次应用");
            Check("对已有【隐藏+系统】desktop.ini 的文件夹再次应用成功", again.Ok, again.Message);
            IniDocument edited = IniDocument.Load(ini);
            Check("再次应用后显示名称已更新",
                edited.Get(".ShellClassInfo", "LocalizedResourceName") == "再次应用",
                "实际=" + (edited.Get(".ShellClassInfo", "LocalizedResourceName") ?? "(空)"));
            Check("再次应用后 desktop.ini 仍为 隐藏+系统 属性",
                (File.GetAttributes(ini) & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System),
                File.GetAttributes(ini).ToString());

            result = FolderCustomizer.Restore(target);
            Check("还原成功", result.Ok, result.Message);

            string after = Encoding.Default.GetString(File.ReadAllBytes(ini));
            Check("desktop.ini 完整还原为应用前的原始内容", after == original, "实际长度=" + after.Length);
            Check("原本就存在的“系统”属性被保留",
                (File.GetAttributes(target) & FileAttributes.System) != 0,
                File.GetAttributes(target).ToString());
        }

        private static void ScenarioApplyRestoreApply(string work)
        {
            Section("场景 3：应用 → 还原 → 再次应用");

            string target = Path.Combine(work, "AgainAfterRestore");
            Directory.CreateDirectory(target);
            string ini = Path.Combine(target, "desktop.ini");

            OpResult result = FolderCustomizer.Apply(target, null, "第一次");
            Check("第一次应用成功", result.Ok, result.Message);

            result = FolderCustomizer.Restore(target);
            Check("还原成功", result.Ok, result.Message);
            Check("还原后 desktop.ini 已删除", !File.Exists(ini), "");
            Check("还原后文件夹属性已清理",
                (File.GetAttributes(target) & FileAttributes.System) == 0,
                File.GetAttributes(target).ToString());

            result = FolderCustomizer.Apply(target, null, "第二次");
            Check("还原后再次应用成功", result.Ok, result.Message);
            Check("再次应用后 desktop.ini 重新生成", File.Exists(ini), "");
            IniDocument document = IniDocument.Load(ini);
            Check("再次应用后显示名称正确",
                document.Get(".ShellClassInfo", "LocalizedResourceName") == "第二次",
                "实际=" + (document.Get(".ShellClassInfo", "LocalizedResourceName") ?? "(空)"));
            Check("再次应用后文件夹“系统”属性已恢复",
                (File.GetAttributes(target) & FileAttributes.System) != 0,
                File.GetAttributes(target).ToString());
            Check("再次应用后 Shell 解析出的名称正确",
                (ShellProbe.GetDisplayName(target) ?? "") == "第二次",
                "Shell 返回=" + (ShellProbe.GetDisplayName(target) ?? "(null)"));

            FolderCustomizer.Restore(target);
        }

        private static void ScenarioExtractIcon(string work)
        {
            Section("场景 4：从 exe / dll 提取图标");

            string exe = Application.ExecutablePath;
            int count = IconExtractor.CountIcons(exe);
            Check("程序文件里能数出图标", count > 0, "数量=" + count + " 文件=" + exe);

            using (Image image = IconExtractor.Load(exe, 0, 64))
            {
                Check("能提取出 64x64 图标",
                    image != null && image.Width == 64 && image.Height == 64,
                    image == null ? "(null)" : image.Width + "x" + image.Height);
            }

            string dll = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "system32\\shell32.dll");
            if (File.Exists(dll))
            {
                int dllCount = IconExtractor.CountIcons(dll);
                Check("系统 dll 里能数出多个图标", dllCount > 10, "数量=" + dllCount);
                using (Image image = IconExtractor.Load(dll, 3, 48))
                {
                    Check("能从 dll 提取指定序号的图标",
                        image != null && image.Width == 48 && image.Height == 48,
                        image == null ? "(null)" : image.Width + "x" + image.Height);
                }
            }

            string target = Path.Combine(work, "FromExe");
            Directory.CreateDirectory(target);
            string iconResource;
            string ico = IconLibrary.ImportIco(exe, target, 0, out iconResource);
            Check("提取的图标能转换成 .ico", File.Exists(ico), ico);

            string resolved = FolderCustomizer.IconResourceToFile(iconResource, target);
            Check("图标资源能解析到文件", resolved != null && File.Exists(resolved), iconResource ?? "(空)");

            OpResult result = FolderCustomizer.Apply(target, iconResource, "来自程序的图标");
            Check("用提取的图标应用成功", result.Ok, result.Message);
            FolderCustomizer.Restore(target);
        }

        private static void Section(string title)
        {
            _output.AppendLine("── " + title + " ──");
        }

        private static void Check(string name, bool passed, string detail)
        {
            if (passed)
            {
                _output.AppendLine("  [通过] " + name + (string.IsNullOrEmpty(detail) ? "" : "  → " + detail));
                return;
            }
            _failures++;
            _output.AppendLine("  [失败] " + name + (string.IsNullOrEmpty(detail) ? "" : "  → " + detail));
        }

        private static void Fail(string name, string detail)
        {
            _failures++;
            _output.AppendLine("  [失败] " + name + "  → " + detail);
        }
    }
}
