"""Create an unlit 3D assembly from two matching, installed KeycapPet packages."""
import argparse
import json
from pathlib import Path
import shutil
import tempfile

from export_catalog import PACKAGE_ID, RESERVED
from keyboard_assets import LIBRARY, VIEWS, menu_labels, png_size


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def mix(shell, caps, ident):
    if not PACKAGE_ID.fullmatch(ident) or RESERVED.fullmatch(ident):
        raise ValueError("需要新的英文或数字 ID，最多 64 位，可包含中划线和下划线。")
    target = LIBRARY / "keyboards" / ident
    cap_target = LIBRARY / "keycaps" / ident
    if target.exists() or cap_target.exists():
        raise ValueError("此目录已存在。请换用新的 ID。")
    body, donor = [read(folder / "keyboard.json") for folder in (shell, caps)]
    a, b = menu_labels(body), menu_labels(donor)
    layout = read(shell / "layout.json")
    if (not a or not b or a["model"] != b["model"] or layout != read(caps / "layout.json")
            or ident.lower() in {body["id"].lower(), donor["id"].lower()}):
        raise ValueError("请选择同一型号、同一物理布局的两个包，并使用独立 ID。")
    views = [v for v in VIEWS if all(v in p["capabilities"]["views"] for p in (body, donor))]
    if "left" not in views:
        raise ValueError("目录导出需要两个包共有的左前斜视。")
    menu = dict(a, keycaps=f'{b["color"]} · {b["keycaps"]}')
    item = dict(id=ident, name=" · ".join(menu.values()), menu=menu, keycaps=ident,
                combination="mix", layout="layout.json", keyCount=len(layout["keys"]),
                capabilities=dict(modes=["3d"], views=views, lighting=["off"], effects=["color"]))

    # Prepare the assembly away from the collection of readable manifests.
    with tempfile.TemporaryDirectory(dir=LIBRARY) as temp:
        board = Path(temp) / "board"
        for view in views:
            case, keys = [folder / "baked" / view for folder in (shell, caps)]
            spec = read(keys / "view.json")
            if (spec != read(case / "view.json") or spec.get("panel") is not None
                    or png_size(case / "case.png") != (spec["width"], spec["height"])
                    or png_size(case / "atlas.png") != png_size(keys / "atlas.png")):
                raise ValueError(f"{view} 的图层不匹配或带独立面板。请从三维模型重新渲染。")
            dest = board / "3d/builds/mix/baked" / view
            dest.mkdir(parents=True)
            for source in (case / "case.png", keys / "atlas.png", keys / "view.json"):
                shutil.copyfile(source, dest / source.name)
        shutil.copyfile(shell / "layout.json", board / "layout.json")
        # Only carry over the packages' licence notices, never receipts or unrelated files.
        for folder in (shell, caps):
            notices = folder / "licenses"
            for file in notices.rglob("*"):
                if file.is_file() and (file.name == "LICENSE" or file.suffix.lower() in (".txt", ".md")):
                    dest = board / "licenses" / file.relative_to(notices)
                    if dest.exists() and dest.read_bytes() != file.read_bytes():
                        raise ValueError(f"请先核对重名且内容不同的许可文件 {file.name}")
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copyfile(file, dest)
        (board / "assemblies.json").write_text(
            json.dumps({"assemblies": [item]}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        cap_target.mkdir()
        try:
            board.rename(target)
        except OSError:
            cap_target.rmdir()
            raise
    print(target / "assemblies.json")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--case", type=Path, required=True, help="Installed package with the desired chassis")
    parser.add_argument("--caps", type=Path, required=True, help="Installed package with the desired keycaps")
    parser.add_argument("--id", required=True, help="New assembly ID")
    args = parser.parse_args()
    try:
        mix(args.case, args.caps, args.id)
    except (ValueError, KeyError, TypeError, OSError) as error:
        parser.error(str(error))
