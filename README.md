# KeycapPet · 键盘桌宠

KeycapPet 把一把会跟着你打字的小键盘放在 Windows 桌面上。按住组合键时，几个键帽会一起下沉，松开后各自回弹。轻量版 1.18.0 自带纯白 **Snow 68**，离线可用。首次启动时，键盘位于当前屏幕工作区右上角，宽度为工作区的 22%。升级会保留已保存的位置和大小。右键托盘图标可选择 **移到当前屏幕右上角** 或调整 **键盘大小**。

Neo108 数字区上方四颗个性键从左到右响应 F13、F14、F15、F16。使用可编程键盘时，请将这四个位置映射为对应的功能键。已下载的 Neo108 桌宠可直接使用。

## 下载与换装

在 [GitHub Releases](https://github.com/chinamark02-beep/KeycapPet-Public/releases/latest) 下载安装包。启动后，左键双击托盘键盘图标，或右键选择 **素材库**。在 **搭配** 中下载并使用成品桌宠，在 **素材** 中查看键盘套件与键帽的独立预览。两个页面分别刷新。

程序预设了 [KeycapPet-Assets 的素材发布页](https://github.com/chinamark02-beep/KeycapPet-Assets/releases/tag/keycappet)，无需填写仓库地址或 GitHub 令牌。首次打开时只读取带预览的公共目录。再次打开会先显示本机缓存，再联网检查更新。

- **单击预览**　单击卡片，背景会虚化。滚动鼠标滚轮缩放，按住左键拖动平移。已安装的搭配有多个机位时，可点底部的机位名称或按左右方向键切换。点空白处、右上角 **×** 或按 Esc 返回。
- **双击安装或应用**　搭配卡片以型号为标题，下方列出配色和键帽。带「云端」标记和虚线边框的搭配尚未安装。双击卡片或点「云端」标记即可安装，进度显示在窗口顶部。装好后再双击，即可应用到桌面。紫色高亮边框标出正在使用的搭配。
- **右键管理**　右键单击搭配卡片可查看 **搭配信息**、收藏、下载更新或从本机移除。要更新或移除正在使用的搭配，请先切换到另一把键盘。
- 点 **筛选** 按型号、配色或功能缩小范围，也可以用 Ctrl+F 直接搜索。点爱心后，在 **收藏** 中查看。
- 要一次装齐，在 **全部** 页点击 **⋯ → 下载全部公共素材** 并确认数量和流量。此操作包含筛选范围外的公共素材，跳过已有的同编号键盘。中途取消会保留已装好的搭配，再点一次即可补齐。
- 下载后可离线使用。连接失败时，可以点击 **刷新** 重试，也可以在发布页下载素材 ZIP，再用 **⋯ → 导入 ZIP** 安装。

## 制作自己的搭配

在 **素材** 页按名称或类别找素材，单击卡片可放大查看。官方 1.18.0 安装包附带 24 套搭配、13 款键盘套件和 53 套键帽的高清预览。套件和键帽的卡片只显示名称。素材仅供展示，刷新不会下载安装模型或切换桌宠。

两页右上角的 **＋** 可打开 [制作说明](CREATE.md) 或复制一段带本机文件路径的指令。把指令和想要的搭配交给能访问本机文件的 AI。程序不会自动调用 AI 或上传作品。创作工具的依赖按需安装，普通浏览和下载无需开发环境。生成的桌宠包可从 **搭配 → ⋯ → 导入 ZIP** 试用。

## 快速试用

在 Windows x64 上准备 Python 3.12、Windows PowerShell 和 .NET Framework 4.8。打开仓库根目录，在 PowerShell 中执行以下命令。

```powershell
py -3.12 build.py --payload-only
.\artifacts\payload-Lite\KeycapPet.exe
```

双击托盘图标可以打开素材库，右键可以调整桌宠或退出。如需连接私库，打开素材库右上角的 **⋯ → 连接私库**。

首次构建默认从 [resvg 的上游发布页](https://github.com/linebender/resvg/releases/tag/v0.51.0) 下载 Windows x64 渲染器，分别校验压缩包和程序的 SHA-256。已有对应版本时，可用下列命令离线构建。

```powershell
py -3.12 build.py --payload-only --resvg .\resvg.exe
```

如需和官方安装包一样预装素材目录及 90 张高清图，将 [showcase-v1.json](https://github.com/chinamark02-beep/KeycapPet-Assets/releases/download/keycappet/showcase-v1.json) 和 [v1.18.0 的 Gallery-HD-1.18.0.zip](https://github.com/chinamark02-beep/KeycapPet-Public/releases/download/v1.18.0/Gallery-HD-1.18.0.zip) 下载到仓库根目录。保留 ZIP 原样，运行以下命令。

```powershell
py -3.12 build.py --payload-only --showcase .\showcase-v1.json --hd-previews .\Gallery-HD-1.18.0.zip
```

`--showcase` 和 `--hd-previews` 都是可选参数，生成安装包时也可使用。构建时会核验所提供文件的 SHA-256。原有的 `--showcase .\showcase-v1.json` 可单独使用，也可从同版本安装目录的 `assets` 中复制该文件。没有嵌入目录且本机没有缓存时，素材页会联网读取目录。没有高清图包时，素材库使用目录图片或本机图集。

在 PowerShell 中运行 `powershell.exe -NoProfile -File .\src\gallery\qa\Test-PublicGallery.ps1` 可离线测试公共目录、取消与补齐、文件校验和私库隔离。测试使用模拟数据和临时目录。

如需测试素材预览和创作入口，请用 `--payload-only --showcase .\showcase-v1.json` 生成便携目录，再运行 `powershell.exe -NoProfile -File .\src\gallery\qa\Test-Showcase.ps1 -Payload .\artifacts\payload-Lite`。如目录名称带有序号，请使用实际生成的路径。

## 构建安装包

```powershell
py -3.12 build.py
```

构建会编译桌宠和素材库，生成 Snow 68，再对 SVG 和 PNG 的透明、深色键隙及原色、琥珀两种按压效果分别自测。安装器使用 Python 3.12 自带的 `msilib`。最后一步读取安装包中的 MSI，逐文件核对内容，无需执行安装。

首次构建的安装包位于 `artifacts/KeycapPet-Setup-1.18.0-Lite.exe`。重复构建会保留旧文件，并在输出名称后追加序号。请以终端最后显示的路径为准。已安装 KeycapPet 的用户可先运行上面的便携目录，安装包沿用同一产品标识。

## 数据与隐私

桌宠用 Windows 键盘钩子接收按键按下和松开事件，用物理键位驱动动画。桌宠的键盘事件处理与素材库的网络访问分属两个进程。内置键盘无需账号。

公共素材通过匿名 HTTPS 请求获取，不发送私库凭据。下载后会校验 ZIP 的大小和 SHA-256。选择连接其他私库时，凭据由 Windows 当前用户的 DPAPI 保护，保存在本地。反馈问题时请勿附上令牌、设备授权码、本机配置或包含个人信息的截图。

## 源码导览

| 目录或文件 | 职责 |
| --- | --- |
| [src/native](src/native) | 键盘事件、透明窗口、显示与动画 |
| [src/gallery](src/gallery) | 素材选择、本地包导入和可选的 GitHub 来源 |
| [src/starter_keyboard.py](src/starter_keyboard.py) | 生成内置 Snow 68 的布局与矢量图集 |
| [src/installer](src/installer) | 生成并校验 Windows 安装包 |

程序源码按 [GNU GPL v3](LICENSE) 发布。上游项目和许可见[第三方说明](THIRD-PARTY.md)。
