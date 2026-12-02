# 指尖轮盘

指尖轮盘是一个 Windows 托盘工具。按住鼠标触发键并移动光标，即可通过三圈轮盘运行快捷键或打开常用目标。轮盘共有 48 个扇区，可按前台程序分别设置。

## 下载并运行

以下使用说明对应源码版本 1.9.5。便携版版本以 Releases 页面为准。

1. 在 [GitHub Releases](https://github.com/kkliucongbo/FingerWheel/releases/latest) 下载 Windows x64 便携版 EXE。程序已打包 .NET 运行时。
2. 将 EXE 放在有写入权限的文件夹中并双击运行。左键点击任务栏通知区域里的指尖轮盘图标，即可打开设置。
3. 按住鼠标右键并移动光标。将光标移到目标扇区后松开右键，运行该扇区的动作。可在设置中把触发键改为中键或鼠标侧键。

## 编辑轮盘和场景

- 在 **轮盘布局** 中点击扇区，设置动作名称和类型。选 **模拟快捷键** 后点击 **捕获…**，输入键盘快捷键或鼠标按键。选 **打开目标** 可填写程序、文件、文件夹或网址。
- 打开 NAS 时，填写 `\\服务器` 可在资源管理器查看共享列表。填写 `\\服务器\共享名\目录` 可直达共享目录。路径开头多出的反斜杠会自动归并。
- HTTP 和 HTTPS 网址由 Windows 默认浏览器打开。浏览器留在后台时，轮盘会短暂尝试恢复窗口并切到前台。
- 拖动已有动作到空白扇区可移动动作，拖到已有动作的扇区可交换位置。布局预览按 100% 显示，窗口较小时可滚动编辑各个扇区。
- 在 **场景** 中选择 **主轮盘** 编辑通用动作。点击 **添加场景…**，从运行中的程序列表选择应用，或将准星拖到目标窗口，为该程序配置分轮盘。
- 运行时，分轮盘的空白扇区继承主轮盘同一位置的动作。轮盘打开时，滚轮向上切到主轮盘，向下切回当前应用的分轮盘。
- 主轮盘中心留空，分轮盘中心显示对应程序名。指示箭头随鼠标移动，轮盘内使用系统默认箭头光标。
- 关闭 **默认显示最外圈** 后，光标移出中圈时展开外圈。在 **屏蔽程序** 里添加应用，可在该应用位于前台时禁用轮盘。

点击 **保存** 应用设置。直接点击 **关闭** 会放弃本次编辑。可在设置中开启 **开机启动**，也可以通过托盘右键菜单暂停轮盘或重置键盘状态。

## 迁移配置

配置文件 `settings.json` 保存在 EXE 所在文件夹。迁移时一起复制这两个文件。如果目标电脑的程序或文件路径不同，可在设置里重新选择。

## 从源码构建

在 Windows 上安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，然后在仓库根目录运行以下 PowerShell 命令。

```powershell
dotnet publish .\WheelMenu.csproj -c Release -r win-x64 --self-contained true `
	-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
	-p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
	-o .\dist
```

构建完成后，程序位于 `dist\指尖轮盘.exe`。

## GitHub 自动构建和发布

推送到 `main` 分支，或打开、更新面向 `main` 的拉取请求时，GitHub Actions 会构建 Windows x64 便携版。也可以在 [Build Windows 工作流](https://github.com/kkliucongbo/FingerWheel/actions/workflows/build-windows.yml) 中选择 **Run workflow** 手动构建。

构建成功后，在运行详情页的 **Artifacts** 区域下载带版本号的压缩包。解压后会得到同名 EXE，例如 `FingerWheel-win-x64-v1.9.5.exe`。

`main` 分支的推送构建和手动构建成功后，工作流会读取 `WheelMenu.csproj` 中的版本号，创建对应的标签，并将 EXE 上传到 [GitHub Releases](https://github.com/kkliucongbo/FingerWheel/releases)。每个版本发布一次。发布新版本前，在项目文件中更新版本号。

## 本地 Git 忽略规则

`.gitignore` 和 `AGENTS.md` 在本机维护。新克隆仓库后，可以把 `/bin/`、`/obj/` 和 `/dist/` 逐行加到 `.git/info/exclude`，让构建产物和便携版的个人配置留在本地。

本机也忽略 `.github/` 中尚未跟踪的文件。GitHub Actions 使用仓库中已跟踪的工作流。
