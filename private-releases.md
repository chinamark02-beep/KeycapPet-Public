# 把自己的键盘放进私有素材库

准备一个专用的 GitHub 私有仓库，在同一条 Release 中放一个 `catalog.json` 和每套搭配各自的 ZIP。桌宠先读取带预览图的目录，选中要安装的搭配后才下载对应的 ZIP。只发布自己制作或有权分发的素材，并保留随包许可。

## 在本机导出

先按照 [制作说明](CREATE.md) 在本地工作副本中完成建模和试用。下面以 Tide 8 为例，假定已经生成该搭配的烘焙文件，且 `$pet` 指向客户端程序。请将示例 ID 换成自己的作品编号。

```powershell
python -B tools/export_catalog.py --renderer "$pet" --id tide8-salt --out artifacts/catalog-1
```

工具会生成本地目录和 ZIP，不执行上传。用 `--id` 逐个指定要分享的搭配。如需测试另一个独立副本，可加 `--id-prefix demo-`，后续更新时沿用相同前缀。

## 发布前检查

以下 PowerShell 命令逐一核对文件大小和 SHA-256，只显示 ID、版本、键数和大小。遇到错误时请重新导出到新目录。

```powershell
$folder = 'artifacts/catalog-1'
try {
    $json = Get-Content -LiteralPath (Join-Path $folder 'catalog.json') -Raw -Encoding UTF8 -ErrorAction Stop
    $catalog = $json | ConvertFrom-Json -ErrorAction Stop
} catch { throw '无法读取目录，请检查路径和 JSON 格式' }
if ($catalog.formatVersion -ne 1 -or -not $catalog.items) { throw '目录版本不支持或没有搭配' }
foreach ($item in $catalog.items) {
    $zip = Get-Item -LiteralPath (Join-Path $folder ($item.id + '.zip')) -ErrorAction Stop
    $hash = Get-FileHash -LiteralPath $zip.FullName -Algorithm SHA256 -ErrorAction Stop
    if ($zip.Length -ne $item.size -or $hash.Hash -ne $item.sha256) {
        throw "校验失败 $($zip.Name)"
    }
    $item | Select-Object id, version, keys, size
}
```

当前目录格式为 `formatVersion = 1`，最多 256 套。每个 ID 最多 64 个字符，以英文字母或数字开头，后续只允许英文字母、数字、连字符和下划线。每套搭配需提供三级菜单文字、左前斜视机位和 `color` 效果。桌宠以亮度 100 渲染长边 480 像素的透明 PNG，单图上限为 320 KiB，预览直接嵌入目录。UTF-8 目录上限为 12 MiB，每个 ZIP 上限为 256 MiB。超过目录限制时可减少搭配。

## 在 GitHub 发布

1. 新建一个可见性为 **Private** 的专用仓库，可在创建时勾选添加 README，确保有可供打标签的提交。仓库成员可以下载其中的素材，按需限制访问。
2. 进入仓库的 **Releases → Draft a new release**，创建标签 `keycappet`。桌宠按标签查找 Release，标题可自定。
3. 将导出目录里的 `catalog.json` 和所有 `<id>.zip` 分别拖入附件区。确认文件名和数量，等待全部上传完成，点击 **Publish release**。草稿无法同步。
4. 打开托盘菜单的「素材库 → 连接 GitHub」，填写 `owner/repo`，保留默认标签 `keycappet`。按[客户端连接说明](gallery.md)完成只读授权。同步后核对菜单文字和预览，再选一套尚未安装的自制搭配试装，检查键位、视角和灯光。

## 更新与回退

每次导出都会生成一份完整目录。要在示例的三套之外增加一套，保留原来的 ID 并加入新 ID。

```powershell
python -B tools/export_catalog.py --renderer "$pet" --id tide8-salt --version 2 --out artifacts/catalog-2
```

先保留上一版目录及 ZIP，再核对新目录。桌宠按 ZIP 的 SHA-256 判断已安装的搭配是否有更新，仅修改 `--version` 不会触发重新下载。

若 Release 允许编辑，上传新增或内容有变化的 ZIP，最后替换 `catalog.json`，让新目录指向已经上传的附件。更换同名 ZIP 期间，旧目录可能暂时与新文件不匹配，待全部上传完成后重新同步即可。未列入新目录的包会从远端列表移除，已安装的本地文件保留。

若仓库启用了不可变发布，或希望更新期间旧版仍可使用，请新建带版本号的标签，例如 `keycappet-2`，在新 Release 上传整套文件，发布后在桌宠中切换标签。需要回退时切回旧标签。原标签下直接更新过附件的，需恢复对应版本的 ZIP 和目录。

[GitHub 发布管理说明](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository) · 桌宠模型包格式见 `KEYBOARDS.md`
