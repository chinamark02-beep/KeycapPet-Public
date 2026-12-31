# 添加键盘模型

在素材库的 **搭配** 页可以导入独立 ZIP。要创建搭配或原创模型，先读 [制作说明](CREATE.md)，把制作工具复制到独立的工作目录。

一个桌宠模型包代表一把键盘和一套已装好的键帽，可以只提供二维或三维，也可以同时提供两者。装配清单决定可选机位、触发效果和灯光。源码库按型号与搭配存放资产，打包时收集到单个模型目录。例如同一个 EVO80 的两种键帽搭配需要各自的运行时模型 ID 和机位图集。[素材库与装配目录](https://github.com/chinamark02-beep/KeycapPet-Assets/tree/main/README.md)

### 固定三维视角

在键盘目录的 `baked` 下，`top`、`typing`、`front`、`left`、`rear` 依次对应俯视、打字视角、前斜视、左前斜视和后斜视。为每个选定机位提供以下三个文件。

- `case.png` 是完整画幅的透明底壳和固定部件。
- `atlas.png` 是独立键帽的透明图集。被相邻键帽遮住的部分也保留，方便组合键下沉时露出后排。
- `view.json` 记录 `version: 1`、画幅 `width`、`height` 以及从远到近的 `keys`。每个键的 `code` 与物理布局一致。`frames` 从静止排列到触底，每项依次是图集左、上、宽、高和画幅中的目标左、上坐标。各坐标均以物理图像像素为单位。内置模型采用七档行程及 1680 × 720 画幅。

若某一档行程被外壳完全挡住，可用 `[0,0,0,0,0,0]` 表示该档不可见。内置导出器用图集左上角的透明像素 `[0,0,1,1,0,0]` 表示同一状态。若同一按键在整个视角都看不见，保留键码并将 `frames` 设为 `[]`。例如从背壳下方拍摄时，壳体会遮住前排键帽。

制作新的视角时可从 `src/three` 里的键盘模型导出相机和逐键图层，再用原生窗口校验按键顺序、颜色和透明边缘。更换键帽材质后需要重新生成相应的图集。

同一三维机位的各按压效果共享一份中性行程图集。程序根据每颗键的行程处理原色深压、整键琥珀或透明度。二维模式的图集按效果分别制作，详见下文。

## 安装已有模型

1. 右键单击托盘图标，选择「选择键盘 → 打开键盘目录」。目录在 `%LOCALAPPDATA%\KeycapPet\Keyboards`。
2. 把模型包解压到该目录。例如，模型 ID 为 `my-65`，清单应位于 `Keyboards\my-65\keyboard.json`。
3. 重新展开「选择键盘」，依次展开型号和配色，点击键帽。每次展开菜单都会重新扫描目录。自定义模型请使用独立的 ID，ID 相同时内置模型优先。

## 模型清单

文件名为 `keyboard.json`。使用 UTF-8 编码，`id` 与文件夹同名，`name` 是装配的完整名称。以下是仅提供三维打字视角、整键琥珀、无光的完整清单。

```json
{
  "formatVersion": 1,
  "id": "my65-amber",
  "name": "我的 65 配列 · 琥珀 · 原配键帽",
  "menu": {
    "model": "我的 65 配列",
    "color": "琥珀",
    "keycaps": "原配键帽"
  },
  "capabilities": {
    "modes": ["3d"],
    "views": ["typing"],
    "effects": ["color"],
    "lighting": ["off"]
  }
}
```

可选的 `menu` 用三个单行名称控制菜单路径。这个例子会出现在「我的 65 配列 → 琥珀 → 原配键帽」。若多个包使用相同的型号和配色，它们会列在同一组。没有提供完整路径的旧包会列在「包名 → 默认配色 → 默认键帽」。若不同 ID 的包路径完全相同，桌宠会在键帽名称后附上各自的 ID。

源码库的 `assemblies.json` 也支持这个对象。顶层的 `keycaps` 仍指向键帽素材目录，`menu.keycaps` 控制菜单文字。内置搭配要求路径唯一。修改菜单文字时保留原来的 ID，桌宠就能继续读取之前的选择。

这个模型包的完整目录如下。`layout.json` 提供物理键码和行程，即使只做三维也需要保留。

```text
Keyboards/
  my65-amber/
    keyboard.json
    layout.json
    baked/
      typing/
        case.png
        atlas.png
        view.json
```

| 能力 | 可选 ID | 模型如何使用 |
| --- | --- | --- |
| `modes` | `2d`、`3d` | 至少一个模式有完整资源 |
| `views` | `top`、`typing`、`front`、`left`、`rear` | 仅列需要的三维机位，纯二维填空数组 |
| `pawViews` | `typing`、`left` | 可选。仅列出已适配猫爪的机位，且必须包含在 `views` 中。省略时隐藏猫爪开关。 |
| `effects` | `tone`、`color`、`opacity` | 至少一种。上次选用的效果不可用时取清单内首个支持项 |
| `lighting` | `off`、`red`、`rainbow`、`ripple` | 保留 `off`。常驻幻彩可以使用 Kick75 的连续光场格式或 QK60 HE 的逐键 LED 格式。按键涟漪使用逐键 LED 格式。 |

1.14.6 起，标准 QWERTY 键盘可在 `capabilities` 中声明 `"pawViews": ["typing", "left"]`。程序内置一套完整前肢图集。两个机位使用 1680 × 720 画布，以 F、J 的压到底帧定位和缩放双爪，按物理键码分配左右手，空格由右爪敲击。新增搭配时，逐键检查爪尖与按压帧的接触位置，尤其注意 Esc、退格、空格及两侧边键。再检查多键同时按住、连敲、切换视角，以及最远伸展时两条前臂是否仍从窗口下缘伸入。

可参考 [Matrix PLATO · 花的装配清单](https://github.com/chinamark02-beep/KeycapPet-Assets/blob/main/keyboards/Matrix-Plato-S2/assemblies.json)。两种配色各用独立 ID，均提供五个三维机位，仅在 `typing` 和 `left` 启用猫爪。`effects` 填 `["color"]` 只显示整键琥珀，`lighting` 填 `["off"]` 隐藏灯光菜单。84 键 WKL 布局中，7U 空格使用一个 `Space` 键码，两侧封堵不写入 `layout.json` 和 `view.json` 的 `keys`。

1.9.0 起，固定三维视角可在 `view.json` 中声明可选的 `panel`。字段 `x`、`y` 是面板图块在底图中的左上角，`width`、`height` 为单帧宽高，`codes` 为不重复的物理键码数组。同一目录的 `panel.png` 从上到下保存各键对应的完整矩形帧。静止图案保留在 `case.png` 中。程序在绘制键帽前覆盖图块，最后触发的已映射键释放后恢复底图。没有该字段的视角保持旧行为。

1.8.0 起，`view.json` 可选 `pressTint` 指定整键按压反馈的红、绿、蓝通道与最大混合权重，四个整数各为 0–255。QK60 HE 使用 `[255,185,133,150]`，随行程混合并保护浅色键字。缺省沿用原按压算法。逐键装配 `leds.json` 可选 `rainbowWhite` 为 0–1 的数值，按光强平方提亮幻彩亮芯，默认 0。固定灯图红通道保存从 1 开始的整数灯号，0 表示无灯，绿通道保存强度。取灯号时不得插值或预先缩放。先在原分辨率合成，再缩放画面。

常亮红光使用 `red`。带有逐键灯图或连续光场的幻彩、涟漪搭配可直接选用。仅支持关灯和常亮红光的搭配可以声明 `["off", "red"]`，在每个视角放入 `red-case.png` 和 `red-atlas.png`，分别与 `case.png` 和 `atlas.png` 共用尺寸、透明轮廓及行程坐标。可参考 EVO75 的 `basalt-hx20-alpha`。

QK60 HE 三种光效共用一套素材。`baked/leds.json` 按物理布局顺序给出每键灯心的毫米坐标、涟漪速度、亮灭时间、亮芯和光晕颜色，以及幻彩调色板和相位。每个机位的 `led-plate.png` 对应固定壳体与轴井，`led-atlas.png` 与逐键行程图集配准，让键帽下沉时透光区域一起移动。可以在[原配装配](https://github.com/chinamark02-beep/KeycapPet-Assets/tree/main/keyboards/QK60HE/3d/builds/stock-frost/baked/)查看实际文件。Kick75 保留原有 `baked/ambient.json` 以及各机位的 `ambient.json`、`ambient-case.png`、`ambient.png`，用于连续色带和独立灯窗。

旧版清单可继续仅写 `formatVersion`、`id`、`name`。这时桌宠会查找三种二维效果的完整图集、五个候选三维机位及幻彩资源。缺少任一二维效果所需图集时，二维模式不可用。三维只列出三个基础文件齐全的机位；仅附 `pet3d.html` 的旧包仍可运行其完整二维部分。两种模式都缺少可用素材时，模型不会出现在菜单中。灯光还取决于所选机位的文件，只有 `off` 的模型不显示灯光菜单。

## 按键布局

文件名为 `layout.json`。以下两键布局可用来验证一个最小模型。

```json
{
  "width": 200,
  "height": 100,
  "frames": 3,
  "keys": [
    { "code": "KeyA", "x": 5, "y": 5, "w": 90, "h": 90 },
    { "code": "KeyS", "x": 105, "y": 5, "w": 90, "h": 90 }
  ]
}
```

- `width` 和 `height` 是单帧画布的宽高，均为正整数。`frames` 是行程帧数，范围为 2–32，内置 NUT65 CU 使用 7 帧。
- `x` 和 `y` 从单帧左上角起算。`w` 和 `h` 是键帽动画占用的整个矩形，包括侧壁、下压位移及可见阴影。坐标为非负整数，宽高为正整数，整个矩形应落在画布内。让相邻键的矩形各自独立，组合键才能同时重绘。
- 每个 `code` 唯一，大小写与扫描码映射一致。字母使用 `KeyA`，主回车使用 `Enter`，上下左右和修饰键可用 `ArrowUp`、`ShiftLeft` 等名称。运行时按发给 Windows 的键码触发，键帽印字可以独立设计。[支持的键码](https://github.com/chinamark02-beep/KeycapPet-Public/blob/main/src/native/InputState.cs)

## 二维图集按效果配对

声明二维模式时，为每种选定效果提供透明键缝和深色键缝两张图集，三种效果都选时共六张。仅选整键琥珀时只需 `atlas` 和 `atlas-dark`。每个文件名可用 `.svg` 或 `.png` 后缀。桌宠优先渲染 SVG，用同名 PNG 作备用时应保持两份文件的键位和帧内容一致。

| 按键效果 | 透明键缝 | 深色键缝 |
| --- | --- | --- |
| 原色深压（默认）| `atlas-tone` | `atlas-dark-tone` |
| 整键琥珀 | `atlas` | `atlas-dark` |
| 半透明变实 | `atlas-opacity` | `atlas-dark-opacity` |

将每一帧画成同尺寸的整把键盘，自上而下拼成一列。第 0 帧全部按键静止，最后一帧全部触底，中间帧按行程排序。每帧都把所有键绘制在各自的矩形内，边框等固定部件保持同一位置。实时显示时，桌宠按每颗键的当前行程单独复制这一小块图像，能同时呈现 A 键触底和 S 键回弹。

SVG 根节点的 `viewBox` 写为 `0 0 W H`，其中 `W = width`，`H = height × frames`。使用十进制整数，数值之间只写一个空格。上例应写成 `viewBox="0 0 200 300"`，PNG 的实际像素应为 200 × 300。渲染器从标准输入读取图集，并跳过系统字体。将资源嵌入 SVG 并把字形转为路径，可以让不同电脑显示相同的图案。

在透明键缝图集里，键帽间隙和键盘外部保留真实透明像素。在深色键缝图集里，将底板绘制在键帽后方。这样切换底板时仍可复用完全相同的行程和印花。

## 从示例改起

可以在工作副本里修改 `library/keyboards/Tide8/layout.json` 和 `library/keycaps/Tide8/finish.json`，再按 [制作说明](CREATE.md) 中的三维示例生成按键图集。发布前核对版权及文件内容。

为自定义模型编写 `keyboard.json`，将布局及所选能力的文件放入同名目录。在桌宠里试按字母、长键和组合键，切换所选的机位或效果。加入源码库时，在键盘型号的 `assemblies.json` 记录 `combination`、`keycaps`、物理布局相对路径、键数及能力；打包器自动生成上面的运行时清单。菜单里找不到新模型时，先核对目录层级、ID、清单版本及每个选项对应的文件，再核对键位矩形、帧数与图集尺寸。[现有装配清单示例](https://github.com/chinamark02-beep/KeycapPet-Assets/tree/main/keyboards/Kick75/assemblies.json) · [模型发现逻辑](https://github.com/chinamark02-beep/KeycapPet-Public/blob/main/src/native/KeyboardLibrary.cs) · [三维图层合成](https://github.com/chinamark02-beep/KeycapPet-Public/blob/main/src/native/BakedSurface.cs) · [布局及位图加载](https://github.com/chinamark02-beep/KeycapPet-Public/blob/main/src/native/KeyboardSurface.cs) · [SVG 尺寸校验](https://github.com/chinamark02-beep/KeycapPet-Public/blob/main/src/native/VectorAtlas.cs)
