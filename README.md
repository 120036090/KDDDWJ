# 看得懂的文件（KDDDWJ）

给文件夹换自定义图标、并让它在**资源管理器里显示中文名字**的小工具。
只改文件夹里的 `desktop.ini` 和一个属性位：**不移动、不重命名、不改动任何文件内容与位置**。

```
显示名称：看得懂的文件
文件名  ：KDDDWJ.exe        ← 英文名保留，路径 / 命令行都用它
```

单个 exe，免安装，依赖系统自带的 .NET Framework 4.x，不联网、不需要管理员权限。

## 文件名说明

Windows 不允许给「单个文件」设置显示名（`desktop.ini` 的显示名只对**文件夹**生效），所以：

- 程序本体始终是 **`KDDDWJ.exe`**，双击即可运行；
- 发行包（zip）解压出来的**文件夹**叫「看得懂的文件」，图标也是程序图标；
- 不再附带快捷方式——需要桌面图标的话，右键 `KDDDWJ.exe` → 发送到 → 桌面快捷方式，再重命名为「看得懂的文件」即可。

## 便携性（放 U 盘 / 换电脑）

程序是单个 exe、免安装、不写注册表、不需要管理员权限，复制到 U 盘即可双击运行。

**运行环境**：依赖 Windows 自带的 .NET Framework 4.x（Win10 / Win11 默认自带 4.8；Win7 / Win8 若没有 4.x 需先安装）。
**下载到别的电脑**：未签名的 exe 首次打开会被“打开文件 - 安全警告”拦一次（来自网络的标记），右键「解除锁定」即可；
要彻底没有提示需要代码签名（见下面的签名一节）。

**便携模式（自动识别）**：满足任一条件即启用——

- exe 位于**可移动磁盘**上；
- exe 旁边放一个 `portable.txt`（普通硬盘上也能强制便携）。

> `dist\` 目录里已经带了一个空的 `portable.txt`，所以**把整个 dist 文件夹拷到 U 盘就是便携版**；
> 只拷 `KDDDWJ.exe` 也行——大多数 U 盘会被识别为“可移动磁盘”，同样自动启用便携模式。

便携模式下的行为：

- 记录、备份、日志写到 `<exe 目录>\KDDDWJ-data`，跟着 U 盘走，不落到别人电脑上；
- 图标写进**目标文件夹内部**（`.kdddwj_<时间戳>.ico`，隐藏 + 系统属性），`desktop.ini` 里用**相对路径** `IconResource=.kdddwj_<时间戳>.ico,0`；每次应用都用新文件名，避免被 Windows 的图标缓存卡住；
- 好处：换电脑、换盘符（E: 变 F:）图标都不失效；拔掉 U 盘，已设置的文件夹也没问题；「还原」会把 `.kdddwj.ico` 一起清掉。

普通模式（装在电脑上用）仍把图标放在数据目录，目标文件夹里只多一个隐藏的 `desktop.ini`。

## 界面

![主界面](screenshots/app.png)

窗口可以随意拉大：下面的「已应用的文件夹」列表会跟着变高，「文件夹」列自动加宽，路径能看全。

窗口背景用的是 `assets/background.jpg`，编译时**嵌入 exe**，所以单文件便携版不需要额外的图片资源。

![资源管理器里：真实名 DemoFolder，显示为“旅行照片”](screenshots/explorer.png)

## 使用

第一次用？点右上角 **「不会用就点」**，会在每个功能旁浮现一条带箭头的小提示（渐显，不挡住界面、也不影响点击）；再点一次「收起提示」就收起：

![使用提示](screenshots/help-open.png)

1. 双击 `dist\KDDDWJ.exe`（首次运行如遇 SmartScreen，选“仍要运行”）。
2. 选文件夹：点「浏览…」，或把文件夹拖进窗口，或 `KDDDWJ.exe "D:\某个文件夹"`。
3. 点「选择图标…」：
   - 选 `png / jpg / bmp / gif / ico` 图片，程序自动转成多尺寸 `.ico`（16~256）；
   - 也可以直接选 **`.exe` / `.dll`**，程序会把文件里的图标列出来让你挑（见下图），
     想用别的软件的图标就不必自己找图标文件了。

   更快的做法：把图片/程序**直接拖到「未设置图标」那个方框上**（或拖到旁边的文字上），
   松手即自动识别——图片直接当图标，程序会自动列出里面的图标让你挑。
4. 在输入框填显示名称（留空则只改图标）。
5. 点「应用」。状态栏显示“已应用”即写入成功；不会弹出任何窗口。

「还原」= 回到应用前：删掉本工具写入的项；原本就有 `desktop.ini` 的文件夹会**原样恢复备份**。
下方「已应用的文件夹」列表可以随时还原其中任意一项。

## 从程序里提取图标

选「选择图标…」时直接把筛选框切到“程序或库文件”，选一个 `.exe` / `.dll` 即可：

![从 shell32.dll 里选图标](screenshots/picker.png)

- 每个图标显示 48px 预览，标号与系统“更改图标”对话框一致；
- 图标超过 120 个时只列前 120 个（避免卡顿）；
- 选中后按最高 256px 重新提取，再生成 16~256 的多尺寸 `.ico`；
- 支持 `.exe`、`.dll`、`.ocx`、`.cpl`、`.scr`、`.icl`。

## 程序图标

- 程序图标来自 `assets/icon.png`（已去黑底、透明背景），打包成多尺寸 `assets/app.ico`（16/24/32/48/64/128/256）。
- 想换图：把新的透明 PNG 放到 `assets/icon.png`，重新生成 `assets/app.ico` 后编译即可。
  参考脚本 `tools\make_icon.py`（黑底转透明 + 生成 ico，需要 Pillow/numpy）。

## 原理（与资源管理器自带的“属性 → 自定义 → 更改图标”同一套机制）

| 项目 | 做法 |
| --- | --- |
| 图标 | `[.ShellClassInfo]` 段写入 `IconResource=<路径>,0`：普通模式是绝对路径，便携模式是文件夹内的相对路径 `.kdddwj_<时间戳>.ico,0`（每次换新文件名，绕开图标缓存） |
| 显示名称 | 同段写入 `LocalizedResourceName=名称`（只影响显示，不改真实名字） |
| `desktop.ini` | 设为 **隐藏 + 系统** 属性 |
| 文件夹 | 加 **系统（System）** 属性 —— 资源管理器读取 `desktop.ini` 的前提 |
| 刷新 | `SHChangeNotify` 通知 Shell（已打开的窗口可能仍需关掉重开） |

- `desktop.ini` 以 **UTF-16LE + BOM** 写入（等同记事本“Unicode”），中文才能被正确读取。
- 增量 INI 编辑：**保留**文件里其它段落和键值（如 `[ViewState]`、别人写的 `InfoTip`），不整段覆盖。
- 文件夹的“系统”属性只在本工具新加时才会移除；原本就有的属性会保留。
- 图标路径支持相对路径（已实测），便携模式正是利用这一点让图标跟着文件夹走。

## 安全性

- 不移动、重命名、复制、删除任何文件；不改文件内容、不改权限（ACL）。
- 普通模式只写三样东西：目标文件夹的 `desktop.ini`、文件夹的 System 属性、本工具的数据目录；
  便携模式会在目标文件夹里多放一个隐藏的 `.kdddwj_<时间戳>.ico`（图标本体，随文件夹走，还原时删除；重新应用会换新名字并清掉旧的）。
- 首次修改前**备份原有 `desktop.ini`** 并记录文件夹原始属性；每次操作追加一行审计日志。
- 全程本地运行，不联网、不写注册表、不装服务、不设开机启动。
- 数据目录（普通模式，整体删除即等于清除记录）：
  - `%LOCALAPPDATA%\FolderIconStudio\meta` —— 应用记录与原始属性
  - `%LOCALAPPDATA%\FolderIconStudio\backups` —— 原始 `desktop.ini` 备份
  - `%LOCALAPPDATA%\FolderIconStudio\icons` —— 转换后的 `.ico`
  - `%LOCALAPPDATA%\FolderIconStudio\operations.log` —— 操作日志
- 便携模式：同样结构，但位于 `<exe 目录>\KDDDWJ-data`。

> 数据目录沿用改名前的 `FolderIconStudio`：这样之前已经设置过图标的文件夹，其记录和图标路径仍然有效。
> 备份记录的是“本工具第一次修改前”的状态；若之后手动改过 `desktop.ini`，还原会回到最初状态。

## 关于“改了没反应 / 还原后再改没用”

这是 Windows 资源管理器自身的视图缓存：**已经打开的窗口会把文件夹的显示名缓存住，不会重新读取 `desktop.ini`**。
在本机上实测，`SHChangeNotify`、F5、甚至官方 `SHGetSetFolderCustomSettings` 都无法让旧窗口重新读取，只有新窗口才会。

所以：程序不再自动弹窗口。改完想立刻看到效果，把那个资源管理器窗口关掉重新打开（或打开它的上一级文件夹）即可。
程序本身已经写入成功——`应用` 后状态栏显示“已应用”就代表 `desktop.ini` 和属性都写好了。

如果某个文件夹明明设置正确、却还显示默认图标（资源管理器按路径缓存了旧图标），点界面上的 **「刷新图标」**：
它会重启资源管理器（**所有文件夹窗口会被关闭**），让图标重新读取。
仍然不生效时：**重新点一次「应用」**（每次应用都会换一个新的图标文件名，绕开缓存），或者把那个文件夹改名再改回来、重启电脑。

## 关于“未知发布者 / 打开文件 - 安全警告”

这不是杀毒报警，来自两层机制：

1. **来自网络的标记（MOTW）**：文件从聊天、网盘、浏览器传过来时会被打上 `Zone.Identifier`（ZoneId=3），
   Windows 在打开前弹出「打开文件 - 安全警告」。
   - 本机解决：右键文件 → 属性 → 勾选「解除锁定」→ 确定；或执行 `Unblock-File .\KDDDWJ.exe`。
2. **没有数字签名**：所以显示「发行商：未知发布者」，底部提示“没有包含有效的数字签名”。

想让程序带上发布者：

- 个人自用（免费，只在这台电脑有效）：
  ```powershell
  .\tools\make-cert.ps1 -Trust      # 生成并信任一张自签名代码签名证书，记下 Thumbprint
  .\tools\sign.ps1 -Thumbprint <上一步的指纹>
  ```
  之后 `Get-AuthenticodeSignature .\dist\KDDDWJ.exe` 应为 `Valid`，发布者显示为 `CN=KDDDWJ`。
  其它电脑需要导入 `assets\KDDDWJ-selfsigned.cer` 才会信任。
- 对外分发：购买商用代码签名证书（OV / EV，EV 对 SmartScreen 更友好），再
  ```powershell
  .\tools\sign.ps1 -PfxPath D:\cert.pfx -PfxPassword 你的密码
  ```

> 签名不会去掉 MOTW 的“打开文件”提示，只是把“未知发布者”换成你的名字；把文件「解除锁定」后提示才会完全消失。

## 已知限制

1. **只在资源管理器里生效**：第三方文件管理器、命令行、复制路径仍是真实名称。
2. 显示名只是“显示层”，真实文件名与路径不变 —— 这是本工具的承诺。
3. 不支持磁盘根目录与网络共享根（直接拒绝），避免影响整个磁盘。
4. 系统保护目录（如 `C:\Windows`）可能权限不足；错误会显示在窗口底部，必要时以管理员身份运行。
5. OneDrive / 部分同步盘、网络盘上效果不保证（同步客户端可能改写属性）。
6. 应用后不要直接按 `F2` 改名，先「还原」再改名。
7. 个别安全软件对“写系统属性 + 隐藏文件”敏感，如被拦截请放行（程序无网络行为）。

## 重新编译

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

产物是 `dist\KDDDWJ.exe`。只用系统自带的 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，不需要 SDK。
源码在 `src\`：`MainForm`（界面）、`FolderCustomizer`（核心）、`IniDocument`（INI 编辑）、
`IconLibrary`（图标转换）、`Native`（Shell 接口）、`Storage`（记录/备份）、`SelfTest`（自检）。

## 打包成 zip

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\pack.ps1
# 默认输出 dist\看得懂的文件.zip，可用 -Output 指定（例如放到桌面）
```

zip 里是一个「看得懂的文件」文件夹：`KDDDWJ.exe`、`portable.txt`、`使用说明.txt`。
**解压后直接双击 exe 即可使用**（解压出来的目录本身就是便携版，数据写在同目录的 `KDDDWJ-data`）。

## 自检

```powershell
$env:FOLDER_ICON_STUDIO_HOME = "$PWD\.testdata"   # 可选：把数据目录放到指定位置
.\dist\KDDDWJ.exe --selftest
```

在临时目录真实执行并校验：`desktop.ini` 的编码与键值、隐藏/系统属性、文件夹 System 属性、
真实名称是否改变、Shell 解析出的显示名、原有 `desktop.ini` 是否完整保留与还原、
**「应用 → 还原 → 再次应用」** 这条曾经出问题的路径，以及便携模式下的相对图标与清理。

## 验证情况（本机实测）

- 环境：Windows 11（10.0.26200）、.NET Framework 4.8。
- `--selftest`：4 个场景、**46 项检查全部通过**（普通模式与便携模式各跑一遍均通过）。
- 界面实测：应用 → 还原 → 再次应用，文件状态全部正确；应用/还原后不会再弹出资源管理器窗口。
- 便携模式实测：图标写成 `IconResource=.kdddwj_<时间戳>.ico,0`，资源管理器能正常显示，文件夹内只多隐藏文件。
- 程序图标：从 exe 提取 32×32 正常，窗口标题栏 / 任务栏显示正常，透明背景无黑框。

`tools\verify.exe` 是开发期命令行验证器（与界面走同一套 `IconLibrary` + `FolderCustomizer`），日常不需要。

## 仓库结构

```
src/           C# 源码（C# 5，兼容系统自带 csc）
tools/         构建 / 打包 / 资源生成 / 测试工具
assets/        图标与背景图
screenshots/   README 截图
docs/          制作流程、更新日志
releases/      各版本发布 zip
build.ps1      一键编译
```

- 制作流程：[docs/制作流程.md](docs/制作流程.md)
- 更新日志：[docs/CHANGELOG.md](docs/CHANGELOG.md)

> `dist/` 是编译产物，不提交；直接下载 `releases/` 里的 zip 解压即可使用。