# KeycapPet · 键盘桌宠

KeycapPet 把一把会跟着你打字的小键盘放在 Windows 桌面上。按住组合键时，几个键帽会一起下沉，松开后各自回弹。轻量版 1.16.2 自带 **Mint 68**，首次运行就能离线使用。

## 下载与换装

在 [GitHub Releases](https://github.com/chinamark02-beep/KeycapPet-Public/releases/latest) 下载安装包。启动后右键点击托盘图标，打开 **素材库 → 公共素材**，选中喜欢的搭配，依次点击 **下载并安装** 和 **应用到桌面**。

程序预设了 [KeycapPet-Assets 的素材发布页](https://github.com/chinamark02-beep/KeycapPet-Assets/releases/tag/keycappet)。首次进入素材库会读取带预览的目录，只下载你选中的键盘。无需填写仓库地址或 GitHub 令牌，下载后可以离线使用。遇到网络问题时可以点「刷新」，也可以在上述发布页单独下载素材 ZIP，再用「导入 ZIP」安装。

## 快速试用

在 Windows x64 上准备 Python 3.12、Windows PowerShell 和 .NET Framework 4.8。打开仓库根目录，在 PowerShell 中执行以下命令。

```powershell
py -3.12 build.py --payload-only
.\artifacts\payload-Lite\KeycapPet.exe
```

右键单击托盘图标可以打开素材库、调整桌宠或退出。「我的私库」供拥有其他素材仓库的用户选用。

首次构建默认从 [resvg 的上游发布页](https://github.com/linebender/resvg/releases/tag/v0.51.0) 下载 Windows x64 渲染器，分别校验压缩包和程序的 SHA-256。已有对应版本时，可用下列命令离线构建。

```powershell
py -3.12 build.py --payload-only --resvg .\resvg.exe
```

## 构建安装包

```powershell
py -3.12 build.py
```

构建会编译桌宠和素材库，生成 Mint 68，再对 SVG 和 PNG 的透明、深色键隙分别自测。安装器使用 Python 3.12 自带的 `msilib`。最后一步读取安装包中的 MSI，逐文件核对内容，无需执行安装。

首次构建的安装包位于 `artifacts/KeycapPet-Setup-1.16.2-Lite.exe`。重复构建会保留旧文件，并在输出名称后追加序号。请以终端最后显示的路径为准。已安装 KeycapPet 的用户可先运行上面的便携目录，安装包沿用同一产品标识。

## 数据与隐私

桌宠用 Windows 键盘钩子接收按键按下和松开事件，用物理键位驱动动画。桌宠的键盘事件处理与素材库的网络访问分属两个进程。内置键盘无需账号。

公共素材通过匿名 HTTPS 请求获取，不发送私库凭据。下载后会校验 ZIP 的大小和 SHA-256。选择连接其他私库时，凭据由 Windows 当前用户的 DPAPI 保护，保存在本地。反馈问题时请勿附上令牌、设备授权码、本机配置或包含个人信息的截图。

## 源码导览

| 目录或文件 | 职责 |
| --- | --- |
| [src/native](src/native) | 键盘事件、透明窗口、显示与动画 |
| [src/gallery](src/gallery) | 素材选择、本地包导入和可选的 GitHub 来源 |
| [src/starter_keyboard.py](src/starter_keyboard.py) | 生成内置 Mint 68 的布局与矢量图集 |
| [src/installer](src/installer) | 生成并校验 Windows 安装包 |

程序源码按 [GNU GPL v3](LICENSE) 发布。上游项目和许可见[第三方说明](THIRD-PARTY.md)。
