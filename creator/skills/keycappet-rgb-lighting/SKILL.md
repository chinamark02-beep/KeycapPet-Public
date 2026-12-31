---
name: keycappet-rgb-lighting
description: 为已有 KeycapPet 装配添加或校验常亮红光、常驻幻彩、涟漪和随动导光窗。
---

# RGB 灯效

先确认效果。`color` 是按压时的整键琥珀反馈，无需发光素材。默认保留 `lighting` 中的 `off`。Tide 8 示例只含关灯图层。按实际制作内容增加 `red`、`rainbow`、`ripple`。

## 生成图层

1. 先锁定关灯时的机位、曝光、材质和行程。用相同视角的亮灯、关灯参考判断发光点、滤片、壳体开窗、井壁反射和邻键遮挡。按实际灯位的毫米坐标标注相位与周期。相机移动、换帽或调整开口后重算受影响的层。
2. **仅需常亮红光**　每个 `baked/<机位>/` 另放 `red-case.png` 和 `red-atlas.png`，尺寸、透明轮廓和图集索引分别匹配关灯版 `case.png` 和 `atlas.png`。轴下光留在固定层，导光窗跟随每档键程。两次独立打包可能让裁切位置变化，需按原版的 `view.json` 重新排帧。
3. **需要逐键幻彩或涟漪**　参考公共库 `keyboards/QK60HE/3d/builds/stock-frost/baked/leds.json`。共享 `baked/leds.json` 取 `version=1`，`keys` 与物理布局顺序完全一致，每项含 `code` 和毫米位置 `x`、`z`，最多 255 键。提供正值 `speedMmPerSecond`、`attack`、`decay`，非负 `hold`，以及 `coreRgb`、`haloRgb`。时间用秒。`rainbow` 包含 `phase`、`speed`、`xCycles` 和至少两组 RGB 三元色的 `palette`。`rainbowWhite` 取 0 到 1。
4. 每个机位的 `led-plate.png` 与固定层同尺寸，红通道为从 1 开始的灯号，绿通道为强度，无灯处填零。离散灯号不能插值。`led-atlas.png` 与行程图集同尺寸，按每帧的可见范围绘制灰度透光权重。保留原始透明轮廓，使用固定层和键帽层共同验证。同一逐键灯图也可供常亮红光使用。

## 原生检查

使用 `CREATE.md` 中的 `$pet` 和已解包的 `review` 目录。按实际配置替换机位、键码和效果。以下适用于支持 `ripple` 的七档 QWERTY 键盘。

```powershell
& $pet --self-test-view .\review typing ripple.png 720 color 100 'ShiftLeft=6,KeyA=3' ripple 0.12 'ShiftLeft@0,KeyA@0.08' | Out-Null
if ($LASTEXITCODE -ne 0) { throw '灯效检查失败' }
```

同姿态比较关灯、亮灯、压下、松开。常亮红光跨时刻应一致，幻彩应保持速度和方向，涟漪在单击和连击时分别检查起点、叠加与消退。查看前壁、透明滤片、底壳和键盘外部，确认没有整板泛色、露光或轮廓漂移。
