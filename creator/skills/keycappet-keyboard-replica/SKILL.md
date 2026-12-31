---
name: keycappet-keyboard-replica
description: 为 KeycapPet 设计或复刻键盘、匹配装配、布光，烘焙固定视角与逐键行程，验证可导入模型。
---

# 键盘建模与渲染

在 `creator` 工作副本操作。按安装目录 `CREATE.md` 的路线一试搭已有图集，或按路线二运行 Tide 8 示例。涉及换帽时同时读[键帽技能](../keycappet-keycap-replica/SKILL.md)。

## 确定几何

1. 以同一版本的尺寸图、正俯视、侧面和背面图建立毫米基准。记录键距、长键宽度、前后壳高、脚撑和打字角，标明实测、厂商标注和外观拟合。把转载和连拍归到同组，留一组照片做独立检查。
2. 按轴心排列按键。`layout.json` 的画布和矩形为整数，各键的 `code` 唯一。主回车用 `Enter`，数字区用 `NumpadEnter`，封堵和固定装饰不设键码。长空格对应一个 `Space`。逐行核对可按键数和 `keyCount`，先验证边键、异形键和装配间隙。
3. 实体模型采用毫米，X 向右，Y 向上，Z 朝使用者。示例中每 100 个布局单位为 19.05 mm。将壳体、定位板、轴井、旋钮和固定装饰加入 `assembly`。把每颗可动键帽的帽体、印花和随动件归入同一 `obj`，下压到触底复查与井壁、邻键和外壳的间距。
4. 编辑 `src/three/entry-tide.js` 或复制为新入口。`startPet` 回调接收 `(THREE, assembly)`，可异步加载材质，最终返回 `{keys, pressAxis, travel}`。`keys` 是 `{code, obj}` 数组，`pressAxis` 是按键父级坐标系的**抬起方向单位向量**，`travel` 是实际行程毫米数。考虑父级已经施加的倾角。示例使用 3.5 mm，烘焙器输出 7 帧。

## 固定机位与材质

用同一机位和曝光看倒角亮带、键缝、字符和外壳接缝。先改轮廓，再在侧后方条灯和暗卡下确认金属反射。透明件检查折射、螺柱与内壁遮挡。与实拍对齐时在四角和中区选分散的键心，分别复查整壳、四角、长键和不对称标识。核验留出视角，记录看不见或没有证据的部位。

`top` 为正交俯视，`typing` 从正前方俯看 56°，`front` 为前斜，`rear` 为后斜。`left` 必须使用 `src/three/left-view.json` 的共享透视相机，方位角 −31.78°、俯角 49°、横滚 20°。在投影之前设置相机。改变装配形状或机位后，重新生成受影响的阴影、遮挡、键程和[灯层](../keycappet-rgb-lighting/SKILL.md)。

## 原生交付

- `library/keyboards/<型号>/assemblies.json` 中每一项使用唯一的 `id` 和菜单路径。`keycaps` 指向 `library/keycaps/` 下的实际目录。`layout` 相对当前型号。`combination` 对应 `3d/builds/<组合>/`。参照 Tide8，只列实际提供的模式、机位与效果。
- 按 `CREATE.md` 用 `build.py --inspect` 和 `bake/capture.cjs` 烘焙。`baked/<机位>/case.png` 是透明底固定层，`atlas.png` 是逐键完整行程图集。`view.json` 从远到近排列键码，每帧六个整数依次是图集左、上、宽、高和目标左、上。全程遮住的键仍保留键码，帧列表为空。保留图集中邻键压下后会露出的部分。
- 对照 `checks/<机位>/rest.png` 与原生静止帧。用 `ids.png`、`depth.png`、`normal.png` 区分遮挡、法线和材质问题。复查 0、3、6 档和组合键。需要[猫爪](../keycappet-typing-paws/SKILL.md)时单独检验动作。检查导出 ZIP 的实际帧和桌宠常用尺寸，记录机位、按键、局限与复拍命令。
