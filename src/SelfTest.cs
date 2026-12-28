using System;
using System.Collections.Generic;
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

            // 逐级回退：%TEMP% 被安全软件挡住时退到 exe 旁边，再退到另一个临时目录
            string work = null;
            string[] candidates = new string[]
            {
                Path.Combine(root, Guid.NewGuid().ToString("N")),
                Path.Combine(AppPaths.ExeDirectory, "KDDDWJ-selftest", Guid.NewGuid().ToString("N")),
                Path.Combine(Path.GetTempPath(), "kdddwj-selftest", Guid.NewGuid().ToString("N"))
            };
            foreach (string candidate in candidates)
            {
                try
                {
                    Directory.CreateDirectory(candidate);
                    work = candidate;
                    root = Path.GetDirectoryName(candidate);
                    break;
                }
                catch
                {
                }
            }
            if (work == null)
            {
                Console.WriteLine("自检失败：无法创建临时工作目录");
                return 2;
            }

            // 自检的数据目录也放临时目录，绝不碰用户真实的 %LOCALAPPDATA%\FolderIconStudio
            string dataHome = Path.Combine(root, "KDDDWJ-selftest-data");
            Environment.SetEnvironmentVariable("FOLDER_ICON_STUDIO_HOME", dataHome);

            _output.AppendLine("看得懂的文件 自检");
            _output.AppendLine("工作目录: " + work);
            _output.AppendLine("程序目录: " + AppPaths.ExeDirectory);
            _output.AppendLine("运行模式: " + (AppPaths.IsPortable ? "便携（数据放 exe 旁边，图标放目标文件夹内）" : "普通（数据在 %LOCALAPPDATA%）"));
            _output.AppendLine("数据目录: " + AppPaths.Root);
            _output.AppendLine();

            try
            {
                ScenarioVersionAndUi();
                ScenarioLowIntegrityGuard(work);
                ScenarioBasic(work);
                ScenarioExistingIni(work);
                ScenarioApplyRestoreApply(work);
                ScenarioExtractIcon(work);
                ScenarioRenameKeepsIcon(work);
                ScenarioLostRecordRestore(work);
                ScenarioAtNameRejected(work);
                ScenarioBuiltInIcons(work);
                ScenarioIconOnlyKeepsName(work);
                ScenarioBatchCollect(work);
                ScenarioPartialRestore(work);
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
                outputFile = Path.Combine(Path.GetTempPath(), "kdddwj-selftest", "result.log");
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outputFile));
                File.WriteAllText(outputFile, text, new UTF8Encoding(false));
            }
            catch { }

            return _failures == 0 ? 0 : 1;
        }

        private static void ScenarioVersionAndUi()
        {
            Section("场景 0：带版本后缀的程序名与界面版本号");
            string expected = Program.VersionText;
            string exeName = Path.GetFileName(Application.ExecutablePath);
            Check("程序文件名带对应版本后缀",
                string.Equals(exeName, "KDDDWJ_v" + expected + ".exe", StringComparison.OrdinalIgnoreCase),
                "实际=" + exeName + " 版本=" + expected);

            using (MainForm form = new MainForm(null))
            {
                Check("窗口标题带对应版本后缀",
                    form.Text == "看得懂的文件 v" + expected, "实际=" + form.Text);
                Check("界面右下角显示对应版本号",
                    form.DisplayedVersionText == "v" + expected, "实际=" + form.DisplayedVersionText);
            }

            using (FolderImagePickerForm picker = new FolderImagePickerForm())
            {
                Check("选图标窗口默认置顶", picker.TopMost, "TopMost=" + picker.TopMost);
            }
        }

        private static void ScenarioLowIntegrityGuard(string work)
        {
            Section("场景 0.5：低完整性文件夹检测、拒绝静默写入和显式修复");
            string target = Path.Combine(work, "LowIntegrityFolder");
            Directory.CreateDirectory(target);

            FolderIntegrityInfo normal = FolderIntegrity.Inspect(target);
            Check("普通新目录不是低完整性", normal.IsKnown && !normal.IsLow,
                FolderIntegrity.LevelName(normal.Level) + (normal.Error == null ? "" : " " + normal.Error));

            string error;
            if (!FolderIntegrity.TrySetLowForTest(target, out error))
            {
                _output.AppendLine("  [跳过] 当前环境不能设置低完整性测试标签：" + (error ?? "未知错误"));
                return;
            }

            FolderIntegrityInfo low = FolderIntegrity.Inspect(target);
            Check("检测到 Low 完整性标签", low.IsLow && low.Level == FolderIntegrityLevel.Low,
                FolderIntegrity.LevelName(low.Level) + " RID=0x" + low.Rid.ToString("X"));

            OpResult blocked = FolderCustomizer.Apply(target, null, "不应被写入");
            Check("核心写入函数拒绝低完整性目录", !blocked.Ok && blocked.Message.Contains("低完整性"), blocked.Message);
            Check("拒绝时没有写入 desktop.ini", !File.Exists(Path.Combine(target, "desktop.ini")), "");
            FolderIntegrityInfo stillLow = FolderIntegrity.Inspect(target);
            Check("拒绝时没有偷偷修改完整性标签", stillLow.IsLow, FolderIntegrity.LevelName(stillLow.Level));

            string repairError;
            bool repaired = FolderIntegrity.TryRestoreToMedium(target, out repairError);
            Check("用户同意后可显式恢复为 Medium", repaired, repairError ?? "");
            FolderIntegrityInfo afterRepair = FolderIntegrity.Inspect(target);
            Check("修复后检测结果不再是低完整性", afterRepair.IsKnown && !afterRepair.IsLow,
                FolderIntegrity.LevelName(afterRepair.Level) + " RID=0x" + afterRepair.Rid.ToString("X"));

            OpResult applied = FolderCustomizer.Apply(target, null, "修复后显示名");
            Check("修复后可以正常应用", applied.Ok, applied.Message);
            Check("修复后 desktop.ini 已写入", File.Exists(Path.Combine(target, "desktop.ini")), "");
            CheckSoft("修复后 Shell 能读出自定义显示名",
                (ShellProbe.GetDisplayName(target) ?? "") == "修复后显示名",
                "Shell 返回=" + (ShellProbe.GetDisplayName(target) ?? "(null)"));
            FolderCustomizer.Restore(target);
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
            CheckSoft("Shell 解析出的显示名称为中文名", shellName == "中文显示名", "Shell 返回=" + (shellName ?? "(null)"));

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
            CheckSoft("再次应用后 Shell 解析出的名称正确",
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

        private static void ScenarioRenameKeepsIcon(string work)
        {
            Section("场景 5：只改显示名，原图标必须保留");

            string target = Path.Combine(work, "RenameKeepsIcon");
            Directory.CreateDirectory(target);
            string png = Path.Combine(work, "rename.png");
            using (Bitmap bitmap = new Bitmap(64, 64))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Green);
                bitmap.Save(png, ImageFormat.Png);
            }

            string iconResource;
            string ico = IconLibrary.ImportIco(png, target, out iconResource);
            OpResult result = FolderCustomizer.Apply(target, iconResource, "原名");
            Check("首次应用成功", result.Ok, result.Message);

            FolderState state = FolderCustomizer.GetState(target);
            Check("重新选中文件夹时能取回图标资源", !string.IsNullOrEmpty(state.IconResource), state.IconResource ?? "(空)");
            Check("重新选中文件夹时能找到图标文件",
                !string.IsNullOrEmpty(state.StoredIconPath) && File.Exists(state.StoredIconPath),
                state.StoredIconPath ?? "(空)");

            // 模拟界面：只改名字时带上重新取回的 IconResource
            result = FolderCustomizer.Apply(target, state.IconResource, "新名字");
            Check("只改名字成功", result.Ok, result.Message);

            IniDocument document = IniDocument.Load(Path.Combine(target, "desktop.ini"));
            Check("只改名字后 IconResource 仍然存在",
                document.Get(".ShellClassInfo", "IconResource") == iconResource,
                document.Get(".ShellClassInfo", "IconResource") ?? "(空)");
            Check("只改名字后图标文件没被删掉", File.Exists(ico), ico);
            Check("只改名字后显示名已更新",
                document.Get(".ShellClassInfo", "LocalizedResourceName") == "新名字",
                document.Get(".ShellClassInfo", "LocalizedResourceName") ?? "(空)");

            FolderCustomizer.Restore(target);
        }

        private static void ScenarioLostRecordRestore(string work)
        {
            Section("场景 6：数据目录丢失（换电脑）后还原，不留隐藏图标");

            string target = Path.Combine(work, "LostRecord");
            Directory.CreateDirectory(target);
            string png = Path.Combine(work, "lost.png");
            using (Bitmap bitmap = new Bitmap(40, 40))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Orange);
                bitmap.Save(png, ImageFormat.Png);
            }

            string iconResource;
            IconLibrary.ImportIco(png, target, out iconResource);
            OpResult result = FolderCustomizer.Apply(target, iconResource, "会丢记录");
            Check("应用成功", result.Ok, result.Message);

            // 清空记录 = 换了一台电脑 / 数据目录丢了
            foreach (string file in Directory.GetFiles(AppPaths.MetaDir, "*.txt"))
            {
                try { File.Delete(file); } catch { }
            }
            Check("记录已清空（模拟换电脑）", FolderRecord.Load(target) == null, "");

            result = FolderCustomizer.Restore(target);
            Check("没有记录时还原成功", result.Ok, result.Message);
            Check("便携图标文件已清理",
                Directory.GetFiles(target, IconLibrary.PortableIconSearchPattern).Length == 0, "");
            Check("desktop.ini 已删除", !File.Exists(Path.Combine(target, "desktop.ini")), "");
            Check("文件夹“系统”属性已清除",
                (File.GetAttributes(target) & FileAttributes.System) == 0,
                File.GetAttributes(target).ToString());
        }

        private static void ScenarioAtNameRejected(string work)
        {
            Section("场景 7：显示名以 @ 开头会被拒绝");

            string target = Path.Combine(work, "AtName");
            Directory.CreateDirectory(target);

            OpResult result = FolderCustomizer.Apply(target, null, "@资源字符串");
            Check("以 @ 开头的显示名被拒绝", !result.Ok, result.Message);
            Check("被拒绝时没有写入 desktop.ini", !File.Exists(Path.Combine(target, "desktop.ini")), "");
        }

        private static void ScenarioBuiltInIcons(string work)
        {
            Section("场景 8：常用图标（程序现画）");

            BuiltInIcon icon = BuiltInIcons.All[0];
            using (Bitmap bitmap = BuiltInIcons.Render(icon, 256))
            {
                Check("常用图标能画出来", bitmap != null && bitmap.Width == 256 && bitmap.Height == 256,
                    bitmap == null ? "(null)" : bitmap.Width + "x" + bitmap.Height);
            }

            string target = Path.Combine(work, "BuiltInIcon");
            Directory.CreateDirectory(target);

            string generated;
            string ico;
            using (Bitmap bitmap = BuiltInIcons.Render(icon, 256))
            {
                ico = IconLibrary.ImportGenerated(bitmap, target, out generated);
            }
            Check("常用图标能写成 .ico", File.Exists(ico), ico);

            OpResult result = FolderCustomizer.Apply(target, generated, "常用图标测试");
            Check("常用图标能应用到文件夹", result.Ok, result.Message);

            IniDocument document = IniDocument.Load(Path.Combine(target, "desktop.ini"));
            Check("IconResource 指向生成的图标",
                document.Get(".ShellClassInfo", "IconResource") == generated,
                document.Get(".ShellClassInfo", "IconResource") ?? "(空)");

            FolderCustomizer.Restore(target);
        }

        private static void ScenarioIconOnlyKeepsName(string work)
        {
            Section("场景 9：批量改图标时保留各自显示名");

            string one = Path.Combine(work, "BatchOne");
            string two = Path.Combine(work, "BatchTwo");
            Directory.CreateDirectory(one);
            Directory.CreateDirectory(two);

            string png = Path.Combine(work, "batch.png");
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Purple);
                bitmap.Save(png, ImageFormat.Png);
            }

            string resourceOne;
            string icoOne = IconLibrary.ImportIco(png, one, out resourceOne);
            OpResult result = FolderCustomizer.Apply(one, resourceOne, "第一个名字");
            Check("文件夹一应用成功", result.Ok, result.Message);

            string resourceTwo;
            string icoTwo = IconLibrary.ImportIco(png, two, out resourceTwo);
            result = FolderCustomizer.Apply(two, resourceTwo, "第二个名字");
            Check("文件夹二应用成功", result.Ok, result.Message);

            BuiltInIcon icon = BuiltInIcons.Find("code");
            foreach (string folder in new string[] { one, two })
            {
                string generated;
                string ico;
                using (Bitmap bitmap = BuiltInIcons.Render(icon, 256))
                {
                    ico = IconLibrary.ImportGenerated(bitmap, folder, out generated);
                }
                result = FolderCustomizer.ApplyIconOnly(folder, generated);
                Check("只换图标成功：" + Path.GetFileName(folder), result.Ok, result.Message);
            }

            Check("文件夹一的显示名保留",
                IniDocument.Load(Path.Combine(one, "desktop.ini")).Get(".ShellClassInfo", "LocalizedResourceName") == "第一个名字",
                "");
            Check("文件夹二的显示名保留",
                IniDocument.Load(Path.Combine(two, "desktop.ini")).Get(".ShellClassInfo", "LocalizedResourceName") == "第二个名字",
                "");
            Check("文件夹一的图标已换",
                IniDocument.Load(Path.Combine(one, "desktop.ini")).Get(".ShellClassInfo", "IconResource") != resourceOne,
                "");
            FolderRecord record = FolderRecord.Load(one);
            Check("批量改图标后记录里的显示名没丢",
                record != null && record.DisplayName == "第一个名字",
                record == null ? "(无记录)" : record.DisplayName ?? "(空)");

            FolderCustomizer.Restore(one);
            FolderCustomizer.Restore(two);
        }

        private static void ScenarioBatchCollect(string work)
        {
            Section("场景 10：批量应用的范围（直接子文件夹 / 递归）");

            string root = Path.Combine(work, "BatchTree");
            string a = Path.Combine(root, "A");
            string b = Path.Combine(a, "B");
            string c = Path.Combine(root, "C");
            Directory.CreateDirectory(b);
            Directory.CreateDirectory(c);

            List<string> oneLevel = BatchApplyForm.CollectFolders(root, false, 100);
            Check("非递归只列直接子文件夹", oneLevel.Count == 2, "数量=" + oneLevel.Count);

            List<string> all = BatchApplyForm.CollectFolders(root, true, 100);
            Check("递归能列到孙子文件夹", all.Count == 3, "数量=" + all.Count);
        }

        private static void ScenarioPartialRestore(string work)
        {
            Section("场景 11：只还原名字 / 只还原图标");

            string target = Path.Combine(work, "PartialRestore");
            Directory.CreateDirectory(target);
            string png = Path.Combine(work, "partial.png");
            using (Bitmap bitmap = new Bitmap(40, 40))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap)) graphics.Clear(Color.Teal);
                bitmap.Save(png, ImageFormat.Png);
            }

            string resource;
            string ico = IconLibrary.ImportIco(png, target, out resource);
            OpResult result = FolderCustomizer.Apply(target, resource, "部分还原");
            Check("应用图标和名字成功", result.Ok, result.Message);

            // 先只还原图标：名字要留着
            result = FolderCustomizer.RestoreIconOnly(target);
            Check("只还原图标成功", result.Ok, result.Message);
            IniDocument document = IniDocument.Load(Path.Combine(target, "desktop.ini"));
            Check("只还原图标后显示名还在",
                document.Get(".ShellClassInfo", "LocalizedResourceName") == "部分还原",
                document.Get(".ShellClassInfo", "LocalizedResourceName") ?? "(空)");
            Check("只还原图标后 IconResource 已清掉",
                string.IsNullOrEmpty(document.Get(".ShellClassInfo", "IconResource")),
                document.Get(".ShellClassInfo", "IconResource") ?? "(空)");
            Check("只还原图标后图标文件已删", !File.Exists(ico), ico);

            // 再只还原名字：图标已经没了，名字也要清掉
            result = FolderCustomizer.RestoreDisplayNameOnly(target);
            Check("只还原名字成功", result.Ok, result.Message);
            string iniFile = Path.Combine(target, "desktop.ini");
            Check("只还原名字后显示名已清掉",
                !File.Exists(iniFile) || string.IsNullOrEmpty(IniDocument.Load(iniFile).Get(".ShellClassInfo", "LocalizedResourceName")),
                "");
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

        /// <summary>软检查：Shell 解析结果受系统缓存/环境影作，读不到只提示，不算失败。</summary>
        private static void CheckSoft(string name, bool passed, string detail)
        {
            _output.AppendLine(passed
                ? "  [通过] " + name + (string.IsNullOrEmpty(detail) ? "" : "  → " + detail)
                : "  [提示] " + name + "（不影响判定，desktop.ini 内容和属性已单独验证）" + (string.IsNullOrEmpty(detail) ? "" : "  → " + detail));
        }

        private static void Fail(string name, string detail)
        {
            _failures++;
            _output.AppendLine("  [失败] " + name + "  → " + detail);
        }
    }
}
