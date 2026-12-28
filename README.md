<div align="center">
  <img src="src/iDeviceStudio/Assets/Studio.png" width="84" alt="iDeviceStudio 图标">
  <h1>iDeviceStudio</h1>
  <p>在电脑上管理 iPhone，查看设备状态、实时投屏、导出文件与备份数据。</p>
  <p><a href="https://github.com/xutongqing/iDeviceStudio/releases">下载预览版</a> · <a href="docs/Gallery.md">浅色与深色预览</a> · <a href="#连接手机">连接手机</a> · <a href="#从源码运行">从源码运行</a> · <a href="https://github.com/xutongqing/iDeviceStudio/actions/workflows/desktop.yml">构建与测试</a></p>
</div>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/Overview-Dark.png">
  <img src="docs/Overview-Light.png" alt="演示设备的概览页面，包括设备信息、存储空间和电池状态">
</picture>

[查看六个页面的浅色与深色对照图](docs/Gallery.md)

## 快速体验

在 [Releases](https://github.com/xutongqing/iDeviceStudio/releases) 选择与电脑匹配的压缩包，完整解压后运行。程序自带 .NET 运行时。没有手机时，点击首页的 **体验演示** 即可浏览示例数据。退出演示后恢复设备检测。左下角可选择浅色、深色或跟随系统，应用会记住你的选择。

| 电脑 | 下载文件 | 启动方式 |
| --- | --- | --- |
| Mac · Apple 芯片 | `iDeviceStudio-osx-arm64.zip` | 使用 macOS 自带的归档实用工具解压，将 `iDeviceStudio.app` 拖到「应用程序」 |
| Windows · x64 | `iDeviceStudio-win-x64.zip` | 打开解压目录中的 `iDeviceStudio.exe` |
| Linux · x64 | `iDeviceStudio-linux-x64.tar.gz` | 解压后在桌面会话中运行 `./iDeviceStudio/iDeviceStudio`，需有中文字体和 X11 或 XWayland |

预览版的 Windows 程序未签名。Mac 程序使用本地签名，未经 Apple 公证。可用同一版本的 `SHA256SUMS.txt` 校验压缩包。跨平台构建和离线测试不覆盖真机兼容性，重要数据请保留独立副本。

## 连接手机

1. 用数据线连接并解锁 iPhone。在 macOS 访达或 Windows 的 Apple 设备应用中确认信任。Linux 请确保 usbmuxd 正在运行并已完成设备配对。
2. 等待概览更新。如果电脑能看到多条连接，点左上角的设备卡片，按连接方式和设备标识末六位选择。使用 Wi-Fi 前请先在电脑上为已配对设备启用 Wi-Fi 同步，并保持两端处于同一网络。
3. 在左侧切换功能。序列号和 UDID 默认遮盖，复制按钮会把完整值写入剪贴板。

| 页面 | 可以做什么 |
| --- | --- |
| 设备概览 | 查看机型、系统、存储和电池。未能读取的数值显示为空或提示。 |
| 实时投屏 | 在可置顶的独立窗口观看，切换页面时继续投屏。可手动保存原格式截图和无声 MP4。 |
| 应用管理 | 按名称或 Bundle ID 查找，区分用户和系统应用，按大小排序。安装签名 IPA、卸载用户应用前需确认。 |
| 文件浏览 | 切换网格与列表，在当前目录搜索。可将 iOS 开放的 AFC 媒体目录中的文件或文件夹导出到电脑。 |
| 本地备份 | 预检可用空间和加密设置，再创建独立的完整备份。沿用手机现有加密状态。当前不提供恢复操作。 |
| 连接帮助 | 搜索连接、投屏、文件和隐私等常见问题。按 Esc 清除搜索。 |

<img src="docs/Mirror-Dark.png" width="49%" alt="深色投屏工作区，显示本地示例画面"> <img src="docs/Apps-Light.png" width="49%" alt="浅色应用管理，使用演示数据">

Windows x64 视频版通过 USB 连接 iOS 27 及以上设备时，优先接收 CoreDevice 的 HEVC 视频流。旧系统 iPhone 可以使用 QuickTime H.264。

1. 在「实时投屏」选择 **开启高清流畅投屏**。程序会显示所选手机的型号和标识末六位。仅检测设备不会修改驱动，也可以直接选择 **使用截图模式**。
2. 先结束同步和备份，点 **安装并投屏**，按 Windows 提示确认管理员权限。程序使用随包提供的 libusb-win32 1.4.0.2，仅在这台电脑上为选中的 iPhone 添加设备过滤驱动，保留 Apple 驱动。若已有不同版本的驱动，程序会停止配置。
3. 保持手机解锁，等待 USB 重连。若出现提示，请拔插这台手机的数据线，程序会在 90 秒内等待同一台设备并自动开始投屏。超时后可重连再点 **开始投屏**。换手机会重新检测，同一台手机通常只需配置一次。

开始投屏后，可以切换到文件浏览或应用管理。在主窗口点 **显示投屏窗口** 可找回最小化的画面。关闭投屏窗口、切换手机或退出程序会结束投屏。

Windows 上的 QuickTime 模式保留 Apple 数据接口。每次启动时需管理员授权，程序会核对所选手机和视频接口，临时将视频子接口切换为系统自带的 WinUSB。投屏时 USB 网络共享暂停。结束后自动恢复原 Apple 驱动，Windows 可能重新生成网卡标识。有自定义网络设置时建议使用截图模式。

**启停投屏时 USB 会短暂断开。** 请在打开或关闭投屏前结束同步、备份和文件传输。若意外拔线，请重新连接同一台手机并解锁。若投屏页提示上次连接中断，请点 **恢复 Apple 驱动**。

两种视频模式的目标上限都是 60 FPS。预览和截图使用长边不超过 1600 像素的 JPEG。投屏窗口底部显示界面每秒更新的画面数，静止时手机可能暂停发送新帧。视频模式不可用时可使用 Instruments 截图模式。

Mac 通过 USB 投屏需要 Xcode 命令行工具，建议只连接目标手机。Wi-Fi 及其他平台使用 Instruments。录像还需要 PATH 中带 libx264 的 FFmpeg。演示模式替换了设备数据与投屏画面，不会对手机执行操作。

使用 Instruments 投屏时，请保持手机解锁。iOS 16 及以上需要开启开发者模式。

- iOS 17 之前，投屏服务返回 `InvalidService` 且手机未挂载开发者镜像时，可选择 **挂载并投屏**。确认后优先使用本地镜像，缺少时由协议库从 [doronz88/DeveloperDiskImage](https://github.com/doronz88/DeveloperDiskImage) 下载对应系统版本的镜像和签名并缓存在电脑上。挂载会启用手机的开发者服务。程序不会替换已挂载的镜像，成功后自动重试一次。
- iOS 17 及以上请提前挂载匹配的个性化开发者镜像。

## 从源码运行

需要 .NET 8 SDK 8.0.400 或更新的 8.0 SDK。在仓库根目录执行以下命令。

```sh
dotnet msbuild scripts/restore.proj
dotnet test -c Release
dotnet run -c Release --project src/iDeviceStudio -- --demo
```

去掉 `-- --demo` 即可检测设备。第一条命令从 [iMobileDevice.Managed 1.0.0-beta.1](https://github.com/xutongqing/imobiledevice-net/releases/tag/v1.0.0-beta.1) 下载 NuGet 包并核对固定的 SHA-256。无需检出协议库或配置 GitHub 令牌。

### Windows 视频版

新版投屏接口尚未包含在 beta.1 包内。将协议库的 `perf/windows-usb-mirroring` 分支检出到与本仓库平级的 `iMobileDevice` 文件夹，构建时会自动引用该项目。其他路径可用环境变量 `StudioManagedProject` 指定新版 `iMobileDevice.Managed.csproj` 的绝对路径。仅使用 beta.1 包构建时仍可使用截图模式。

解码需要支持 HEVC、H.264、MJPEG 和 mpjpeg 的 FFmpeg。程序优先查找应用目录内的 `video/ffmpeg.exe`，再查找 PATH。若要在本机运行或打包时一起复制解码器，将 `ffmpeg.exe` 和配套 `LICENSE.txt` 放在仓库的 `.feed/video` 下，也可以用环境变量 `StudioVideoDir` 指定其他目录。可使用 [BtbN 的 Windows x64 LGPL 构建](https://github.com/BtbN/FFmpeg-Builds/releases)。打包不会自动下载解码器。

在构建前执行 `python scripts/prepare-usb.py`，脚本会下载 [libusb-win32 1.4.0.2](https://github.com/mcuee/libusb-win32/releases/tag/release_1.4.0.2) 并验证固定的 SHA-256，准备 DLL、离线驱动包和许可文件。也可将本地原始 ZIP 的路径作为参数。驱动配置支持 Windows 10 2004 及更新的 x64 系统，限定 Apple USB 复合设备（VID 05AC，PID 12A8）。不安装全局过滤器。仅提供 AMD64 DLL 时仍可使用已配置的设备。

针对已解锁、已配对且只连接一台 USB iPhone 的环境，可设置环境变量 `STUDIO_USB_TEST=1` 后运行 `dotnet test --filter FullyQualifiedName~HardwareTests`。此测试只读设备概况、应用清单和媒体根目录，不执行安装、卸载、投屏或备份。

## 本地打包

使用 Python 3.9 或更高版本，在对应平台执行 `python3 scripts/package.py osx-arm64`、`python scripts/package.py win-x64` 或 `python3 scripts/package.py linux-x64`。在 `artifacts/` 中取出压缩包。Mac 的签名验证会在打包和解压后各执行一次。

界面基于 Avalonia 和 Inter 字体。设备协议来自 [iMobileDevice.Managed](https://github.com/xutongqing/imobiledevice-net/tree/v1.0.0-beta.1/iMobileDevice.Managed)，随包以独立程序集提供。第三方声明见发行包中的 `licenses` 目录，Mac 位于 `Contents/Resources/licenses`。

## 界面检查

参考 [Apple 布局指南](https://developer.apple.com/design/human-interface-guidelines/layout)和[深色模式指南](https://developer.apple.com/design/human-interface-guidelines/dark-mode)，让内容在不同窗口大小和外观下保持清晰。分组间距与状态配色参考微软 Fluent 2 的[布局](https://fluent2.microsoft.design/layout)与[色彩](https://fluent2.microsoft.design/color)规范。

`dotnet test` 会在浅色和深色下检查部分常用文字配色，并在 948 × 640 的紧凑窗口中检查应用按钮的点击范围。辅助文字和主按钮文字采用 4.5∶1 作为对比度下限。主要操作至少占 28 × 28 个逻辑单位，刷新和复制按钮至少 36 × 36。这些检查只覆盖指定配色与控件。参考 [Apple 辅助功能设计指南](https://developer.apple.com/design/human-interface-guidelines/accessibility) 和 [W3C 对比度说明](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)。

设置环境变量 `STUDIO_RENDER_DIR` 为本地绝对路径后运行测试，即可保存演示数据下六个页面在两种外观和两种窗口尺寸下的 24 张截图，以及未连接、设备选择和文件搜索等状态，方便检查换行、遮挡和按钮分组。
