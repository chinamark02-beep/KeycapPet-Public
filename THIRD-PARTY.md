# 第三方组件与许可

## OverKeys v0.3.5

[KeyboardHook.cs](src/native/KeyboardHook.cs) 的按键钩子移植自 Angelo Convento 和 OverKeys 贡献者的 [hooks.dart](https://github.com/conventoangelo/OverKeys/blob/v0.3.5/lib/utils/hooks.dart)。C# 实现将物理键位事件交给桌宠窗口处理。[上游许可](https://github.com/conventoangelo/OverKeys/blob/v0.3.5/LICENSE)和[本项目许可](LICENSE)均为 GNU GPL v3。

## resvg 0.51.0

桌宠调用独立的 [resvg](https://github.com/linebender/resvg/tree/v0.51.0) 进程渲染本地 SVG 图集。构建脚本使用[上游 Windows x64 发布包](https://github.com/linebender/resvg/releases/tag/v0.51.0)，或校验用户指定的同版程序，随后复制到应用目录。

Copyright 2017 the Resvg Authors. 上游提供 [MIT](vendor/resvg/licenses/LICENSE-MIT) 和 [Apache 2.0](vendor/resvg/licenses/LICENSE-APACHE) 许可。另见[作者列表](vendor/resvg/licenses/AUTHORS)、[svgtypes 许可](vendor/resvg/licenses/SVGTYPES-MIT)和[依赖许可汇编](vendor/resvg/licenses/DEPENDENCY-LICENSES.txt)。应用目录中的副本位于 `renderer/licenses/`。

## 制作工具

[制作说明](CREATE.md) 介绍了可选的 Three.js 烘焙环境。示例与脚本随包提供，npm 依赖需在单独的工作副本中安装。Three.js 的 MIT 许可见 [Three-MIT.txt](creator/src/three/licenses/Three-MIT.txt)。模型与预览来源见 [KeycapPet-Assets](https://github.com/chinamark02-beep/KeycapPet-Assets)。使用或分发第三方作品前请分别核对其授权。
