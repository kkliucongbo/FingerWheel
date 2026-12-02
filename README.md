# 指尖轮盘

指尖轮盘是一个 Windows 托盘工具。按住鼠标触发键并移动光标，即可通过三圈轮盘运行快捷键或打开常用目标。轮盘共有 48 个扇区，可按前台程序分别设置。

## 下载并运行

以下使用说明对应源码版本 1.9.9。便携版版本以 Releases 页面为准。

1. 在 [GitHub Releases](https://github.com/kkliucongbo/FingerWheel/releases/latest) 下载 Windows x64 便携版 EXE。程序已打包 .NET 运行时。
2. 双击 EXE 运行。左键点击任务栏通知区域里的指尖轮盘图标，即可打开或恢复设置。设置窗口最小化或隐藏时，轮盘仍可触发。
3. 按住鼠标右键并移动光标。将光标移到目标扇区后松开右键，运行该扇区的动作。可在设置中把触发键改为中键或鼠标侧键。

## 编辑轮盘和场景

- 在 **轮盘布局** 中点击扇区，设置动作名称和类型。选 **模拟快捷键** 后点击 **捕获…**，输入键盘快捷键或鼠标按键。选 **打开目标** 可填写程序、文件、文件夹或网址。
- 打开 NAS 时，填写 `\\服务器` 可在资源管理器查看共享列表。填写 `\\服务器\共享名\目录` 可直达共享目录。路径开头多出的反斜杠会自动归并。
- HTTP 和 HTTPS 网址由 Windows 默认浏览器打开。浏览器留在后台时，轮盘会短暂尝试恢复窗口并切到前台。
- 拖动已有动作到空白扇区可移动动作，拖到已有动作的扇区可交换位置。布局预览按 100% 显示，窗口较小时可滚动编辑各个扇区。
- 在 **场景** 中选择 **主轮盘** 编辑通用动作。点击 **添加场景…**，从运行中的程序列表选择应用，或将准星拖到目标窗口，为该程序配置分轮盘。
- 运行时，分轮盘的空白扇区继承主轮盘同一位置的动作。轮盘打开时，滚轮向上切到主轮盘，向下切回当前应用的分轮盘。
- 主轮盘中心留空，分轮盘中心显示对应程序名。指示箭头随鼠标移动，轮盘内使用系统默认箭头光标。
- 在 **轮盘皮肤** 中点击 **选择图片…**，可用 PNG、JPG 或 BMP 替换所有轮盘的背景。预览会居中裁剪图片。点击 **保存** 应用，也可选择 **恢复默认**。
- 拖动 **背景透明度** 滑条可预览 0%–100% 的效果。该设置适用于默认背景和图片皮肤。数值越高，越能看见轮盘下方的内容。
- 关闭 **默认显示最外圈** 后，光标移出中圈时展开外圈。在 **屏蔽程序** 里添加应用，可在该应用位于前台时禁用轮盘。

点击 **保存** 应用设置。直接点击 **关闭** 会放弃本次编辑。可在设置中开启 **开机启动**，也可以通过托盘右键菜单暂停轮盘或重置键盘状态。

## 迁移配置

便携版的 `settings.json` 通常保存在 EXE 同目录，并包含导入的皮肤。安装到 `Program Files` 时，配置保存在 `%LOCALAPPDATA%\FingerWheel\Installed\settings.json`。首次启动优先导入 EXE 同目录已有的配置。其他只读目录的配置保存在 `%LOCALAPPDATA%\FingerWheel\ReadOnly` 下。迁移时，把正在使用的 `settings.json` 和 EXE 一起复制到目标位置。如果目标电脑的程序或文件路径不同，可在设置里重新选择。

## 从源码构建

在 Windows 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，然后在仓库根目录运行以下 PowerShell 命令。

```powershell
dotnet publish .\WheelMenu.csproj -c Release -r win-x64 --self-contained true `
	-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
	-p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
	-o .\dist
```
