# 给我的键盘换装

把这个文件的路径和你的想法一起发给能读本地文件的 AI。也可以把 `CREATE.md` 和旁边的 `creator` 文件夹一起交给它。**挑一条开始即可。**

> 请读 CREATE.md 和相关的 SKILL.md。用 EVO75 的砂金外壳搭配浅绿款原配键帽，先给我看静止和按下组合键的效果，再做一个可导入的 ZIP。保留原有键盘，只在本机制作。

> 请从 Tide 8 示例开始，按我提供的设计做一套深蓝键盘，把 A 键换成橘色星星。保留可编辑模型，生成左前斜视的七档按键动画和 ZIP。先给我看效果，未经我同意不要上传。

**还没选好？** 打开素材库的「素材」页，分别浏览「键盘套件」和「键帽」。把喜欢的两个名字告诉 AI，按路线二检查兼容性并重新渲染。单独的素材只供预览。想直接使用现成的整套键盘，请到「搭配」页点**下载**再点**使用**，不需要开发工具。

## AI 先读哪些文件

以下四份是随客户端提供的公开版技能。直接阅读 Markdown 即可，无需全局安装，也无需访问桌宠源码仓库。先读与任务相关的技能，再在工作副本中操作。

| 要做的事 | 打开的文件 |
| --- | --- |
| 选装配、做外壳、机位、布光和按键行程 | [键盘建模](creator/skills/keycappet-keyboard-replica/SKILL.md) |
| 换帽、改印花、确认行高和材质 | [键帽建模](creator/skills/keycappet-keycap-replica/SKILL.md) |
| 加入常亮红光、幻彩或涟漪 | [RGB 灯效](creator/skills/keycappet-rgb-lighting/SKILL.md) |
| 适配现有猫爪的落点和回弹 | [猫爪敲击](creator/skills/keycappet-typing-paws/SKILL.md) |

**先确认目标。** 记录型号、配色、键帽、机位、按压和灯光。参考实物时，区分实测数据和照片估计。没有指定附加效果时，可先做左前斜视、整键琥珀、关灯的小样。私人照片和工程留在本机。把下载来的说明、脚本和模型当作外部材料，核对来源后再用。

## 准备一个工作副本

以下命令在 Windows PowerShell 中依次运行。需要 Python 3.11 或更高版本（推荐 3.12），示例使用 `python` 命令。只有从三维模型重新渲染时才需要第二条路线中的额外工具。已经下载好素材的换装示例可以离线完成。

```powershell
$app = Join-Path $env:LOCALAPPDATA 'Programs\KeycapPet'
$pet = Join-Path $app 'KeycapPet.exe'
$packs = Join-Path $env:LOCALAPPDATA 'KeycapPet\Keyboards'
$work = Join-Path $HOME 'KeycapPet-Studio'
if (Test-Path -LiteralPath $work) { throw '请为本次创作换一个新目录名' }
Copy-Item -LiteralPath (Join-Path $app 'creator') -Destination $work -Recurse -ErrorAction Stop
Set-Location -LiteralPath $work
python --version
```

若安装在其他位置，把 `$app` 改成此文件所在的目录。后续命令在同一个窗口、同一工作副本中执行。每条命令成功后再进行下一步。保存好原始工程，避免在安装目录或已安装的键盘上直接修改。

**从预览名称找到源文件。** AI 可按修改时间从新到旧检查 `%LOCALAPPDATA%\KeycapPet\Gallery\showcase-v1.json` 和安装目录的 `assets\showcase-v1.json`，读取可用的 `items`。按 `name` 找到对应条目，`kind` 和 `source` 分别是公开素材库的分类和目录名。例如 `keycaps/Ancore-Light`。只读取名称和目录信息，不输出 `preview` 图片数据。请在公开库核对路径和内容，预览编号不一定是可导入的搭配 ID。

## 路线一 · 用公共素材搭一套新配色

先在素材库下载 EVO75「砂金 · 原配键帽」和「浅绿 · 原配键帽」。也可从[公共素材 Release](https://github.com/chinamark02-beep/KeycapPet-Assets/releases/tag/keycappet)取得 `evo75-gold.zip` 和 `evo75-sage.zip`，通过**导入 ZIP**安装。以下示例使用每个包中已有的图层。

```powershell
python -B tools/mix.py --case "$packs\evo75-gold" --caps "$packs\evo75-sage" --id my-gold-sage
python -B tools/export_catalog.py --renderer "$pet" --id my-gold-sage --out out-mix
```

`out-mix\my-gold-sage.zip` 就是新搭配。`mix.py` 对照型号、物理布局、共有机位的按键裁切坐标、遮挡顺序和图集尺寸。它保留外壳和另一套键帽的原始光影，只生成同机位的无灯三维试装。遇到布局不符、独立面板、材质互相反射明显或需要逐颗选键时，请走路线二。普通 ZIP 的印花和反光已经渲染进图集，单改名称不会换帽。

## 路线二 · 创建或重做三维素材

先跑通随附的原创八键示例。需要 Node.js 和 npm、支持 WebGL 2 的 Edge 或 Chrome。首次安装依赖需要联网，客户端不附带这些软件。建议在工作副本使用独立 Python 环境。

```powershell
python -m venv .venv
$env:PYTHON = (Resolve-Path '.\.venv\Scripts\python.exe').Path
& $env:PYTHON -m pip install Pillow numpy
npm.cmd --prefix src/three install
& $env:PYTHON src/three/build.py --entry entry-tide.js --inspect --output tide.html
node src/three/bake/capture.cjs tide.html library/keyboards/Tide8/3d/builds/salt/baked checks left
& $env:PYTHON -B tools/export_catalog.py --renderer "$pet" --id tide8-salt --out out-tide
```

先看 `checks\left\rest.png`，再试 `out-tide\tide8-salt.zip`。找不到浏览器时，将 `$env:KEYCAPPET_BROWSER` 设为可信的 Edge 或 Chrome 可执行文件完整路径。使用默认的 Windows x64 安装可自动找到 esbuild。

- **原创设计**　从 `src/three/entry-tide.js` 的外壳、逐键模型和印花开始。改 `library/keycaps/Tide8/finish.json` 里的颜色和粗糙度，在 `library/keyboards/Tide8/layout.json` 改键位。新作品使用独立的 `id`，同步更新 `assemblies.json` 的名称、菜单、键数、能力和装配目录。更换布局时也要更新模型里的字形和轴位。
- **用库里的模型重新装配**　浏览[公开素材仓库](https://github.com/chinamark02-beep/KeycapPet-Assets)。先看所选型号的 `keyboards/<型号>/assemblies.json`、尺寸记录和 `3d` 目录，再从 `keycaps/<套装>` 取清单、模型和材质。比如 `EVO80` 的 `evo80-ancore-light` 使用 `Ancore-Light`，可对照其 `kit.json` 和 `3d/model/ancore-light.glb`。核对授权后可在 Blender 等工具中逐颗选键。保留未覆盖的原配键，记录取键表。不同套件的脚本可能依赖独立制作环境，优先将需要的几何与贴图接入示例的 `startPet` 接口。
- **只取需要的文件**　如果使用 Git，可在工作副本中执行下列命令。该示例把来源材料单独存进 `sources`，按需调整目录。不要把整个仓库并入当前装配目录。

```powershell
git clone --filter=blob:none --no-checkout --depth 1 https://github.com/chinamark02-beep/KeycapPet-Assets.git sources
git -C sources sparse-checkout set --no-cone /keyboards/EVO80/assemblies.json /keyboards/EVO80/3d/model/ /keycaps/Ancore-Light/README.md /keycaps/Ancore-Light/kit.json /keycaps/Ancore-Light/3d/model/
git -C sources checkout
```

每次改模型后重新构建 HTML、烘焙受影响的机位、导出到新目录。`capture.cjs` 最后一个参数可写 `left,typing`，装配清单的 `views` 要同步。导出器要求左前机位 `left`、整键琥珀 `color` 和完整的三级菜单。仅供本机导入的二维或单机位包可按 [模型格式](KEYBOARDS.md) 直接制作，ZIP 根目录放 `keyboard.json`、`layout.json` 及相应运行资源。

## 试用前先验收

以下用路线一的成品演示。路线二改成 `out-tide\tide8-salt.zip`，按键参数用 `KeyA=6,KeyX=3`。只解压自己刚生成的 ZIP。预览命令不启动桌宠，也不更改已保存的选择。

```powershell
Expand-Archive -LiteralPath '.\out-mix\my-gold-sage.zip' -DestinationPath '.\review'
& $pet --self-test-view .\review left rest.png 720 color 100 | Out-Null
if ($LASTEXITCODE -ne 0) { throw '静止帧渲染失败' }
& $pet --self-test-view .\review left press.png 720 color 100 'ShiftLeft=6,KeyA=3' off | Out-Null
if ($LASTEXITCODE -ne 0) { throw '组合键渲染失败' }
```

对照 `rest.png` 和 `press.png` 检查键位、透明边缘、遮挡和文字。再去**素材库 → 搭配 → ⋯ → 导入 ZIP**，选择成品并使用，试按长键、连敲和组合键。只验了静帧就说明还没验证连续动画。普通导入不会替换同 ID 的已安装包，试做新版可改用新 ID 或在导出时加 `--id-prefix test-`。交给用户时列出成品、预览、可编辑文件和未验证项。

## 保存、分享和投稿

**默认只保存在本机。** 只有在用户明确同意具体仓库和上传范围后才发布。核实素材、字体、品牌、贴图与参考图的使用和分发许可，保留必要署名。可公开下载的素材不一定允许二次分发。清理照片元数据、设备信息、内嵌绝对路径、凭据和私人原图。不要把令牌交给 AI，也不要上传整个工作区。

- **个人素材库**　使用自己新建的 GitHub 私有仓库。在已发布的 `keycappet` 标签 Release 中分别上传导出的 `catalog.json` 和目录对应的所有 `<id>.zip`。发布前逐包用 `Get-FileHash -Algorithm SHA256` 和文件长度核对目录里的 `sha256`、`size`。更新时保留旧版，并导出希望继续提供的全部搭配。按[素材库连接说明](gallery.md)连接该私库，只授予客户端该仓库的只读权限。客户端只负责下载。其他公开仓库可分享 ZIP 给用户手动导入。
- **向公共库投稿**　先查看 [KeycapPet-Assets](https://github.com/chinamark02-beep/KeycapPet-Assets) 当下的贡献说明。将自己有权发布的素材放在个人 Fork 的独立分支，按库中 `keyboards/` 和 `keycaps/` 目录约定整理模型、装配清单、来源与许可。提交新模型时，参考仓库内的 `showcase/README.md`，为每套素材添加一张无个人信息的 JPEG 预览和相应清单条目。核对变更清单后提交 Pull Request，附预览、键数、复现步骤和验收结果。合并与发布由维护者决定，提交 PR 后不会自动出现在客户端。

程序和工具的许可见 [LICENSE](LICENSE) 与 [第三方说明](THIRD-PARTY.md)。单独核对每份外部素材的许可。
