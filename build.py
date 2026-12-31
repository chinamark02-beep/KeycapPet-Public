"""Build and test KeycapPet Lite with Snow 68 on Windows."""
import argparse
import hashlib
import io
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
from urllib.request import urlopen
from zipfile import ZipFile

from src.starter_keyboard import build_starter

ROOT = Path(__file__).resolve().parent
VERSION = '1.19.0'
HD_PREVIEW_SHA256 = '496f15c1d8385ed83d256c66430b408d2550218ec85bd3d6ce46bf035cf79fca'
PREVIEW_SHA256 = 'd240356c83b3e66483fd163c41ad005ce2024179753777877f6c7584b1dbb346'
# Only ship reviewed files. Exclude edits, local test data and npm dependencies.
CREATION_FILES = (
    'CREATE.md',
    'gallery.md',
    'private-releases.md',
    'KEYBOARDS.md',
    'creator/library/keyboards/Tide8/assemblies.json',
    'creator/library/keyboards/Tide8/layout.json',
    'creator/library/keycaps/Tide8/finish.json',
    'creator/skills/keycappet-keyboard-replica/SKILL.md',
    'creator/skills/keycappet-keycap-replica/SKILL.md',
    'creator/skills/keycappet-rgb-lighting/SKILL.md',
    'creator/skills/keycappet-typing-paws/SKILL.md',
    'creator/src/three/build.py',
    'creator/src/three/closeup-light.js',
    'creator/src/three/entry-tide.js',
    'creator/src/three/left-view.json',
    'creator/src/three/package.json',
    'creator/src/three/pet-light.js',
    'creator/src/three/pet.js',
    'creator/src/three/scene.html',
    'creator/src/three/bake/capture.cjs',
    'creator/src/three/bake/order.py',
    'creator/src/three/bake/scene.cjs',
    'creator/src/three/licenses/KeycapPet-GPLv3.txt',
    'creator/src/three/licenses/Three-MIT.txt',
    'creator/tools/export_catalog.py',
    'creator/tools/keyboard_assets.py',
    'creator/tools/mix.py',
)
RESVG_URL = 'https://github.com/linebender/resvg/releases/download/v0.51.0/resvg-win-x86_64.zip'
ZIP_SHA256 = 'a8cf69ee6452141d1014db2474de27bdcbcc7c2c3f0985c30006282bce580762'
EXE_SHA256 = '8073a55ddd245b317338e6ad6fdbbfc70a0b46976c25c2a16068dc60f2c27d46'


def run(*command):
    subprocess.run([str(arg) for arg in command], check=True)


def verify(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise ValueError(f'SHA-256 mismatch for {path.name}. Expected {expected}')


def install_hd_previews(payload, archive):
    if archive is None:
        return
    # The index binds each HD image to its original thumbnail or keyboard package.
    # Pin the complete ZIP to authenticate the HD images themselves.
    data = archive.read_bytes()
    if hashlib.sha256(data).hexdigest() != HD_PREVIEW_SHA256:
        raise ValueError(f'SHA-256 mismatch for {archive.name}. Expected {HD_PREVIEW_SHA256}')
    with ZipFile(io.BytesIO(data)) as package:
        index = package.read('index.txt')
        images = set()
        counts = {'combinations': 0, 'keyboards': 0, 'keycaps': 0}
        for line in index.decode('ascii').splitlines():
            entry = re.fullmatch(r'(combinations|keyboards|keycaps)/([a-z0-9][a-z0-9_-]{0,79})\t[0-9a-f]{64}', line)
            if not entry:
                raise ValueError('Invalid HD preview index entry')
            kind, ident = entry.groups()
            extension = 'png' if kind == 'combinations' else 'jpg'
            images.add(f'{kind}/{ident}.{extension}')
            counts[kind] += 1
        if (counts != {'combinations': 24, 'keyboards': 13, 'keycaps': 53}
                or len(images) != sum(counts.values())
                or package.namelist() != ['index.txt', *sorted(images)]):
            raise ValueError('HD preview archive does not match the release inventory')
        target = payload / 'assets/hd'
        for kind in counts:
            (target / kind).mkdir(parents=True)
        for name in sorted(images):
            (target / name).write_bytes(package.read(name))
        (target / 'index.txt').write_bytes(index)


def prepare_renderer(work, payload, local):
    renderer = payload / 'renderer'
    licenses = renderer / 'licenses'
    licenses.mkdir(parents=True)
    for name in ('AUTHORS', 'LICENSE-MIT', 'LICENSE-APACHE', 'SVGTYPES-MIT', 'DEPENDENCY-LICENSES.txt'):
        shutil.copyfile(ROOT / 'vendor/resvg/licenses' / name, licenses / name)

    exe = renderer / 'resvg.exe'
    if local is not None:
        shutil.copyfile(local, exe)
    else:
        print('Downloading resvg 0.51.0 for Windows x64...', flush=True)
        archive = work / 'resvg.zip'
        with urlopen(RESVG_URL, timeout=60) as response, archive.open('xb') as output:
            shutil.copyfileobj(response, output)
        verify(archive, ZIP_SHA256)
        with ZipFile(archive) as package:
            # Read only the renderer, regardless of the enclosing folder.
            member, = [item for item in package.namelist() if Path(item).name == 'resvg.exe']
            exe.write_bytes(package.read(member))
    verify(exe, EXE_SHA256)
    return exe


def compile_app(work, payload):
    # Compile in a fresh directory to keep generated files out of the source tree.
    for folder in ('native', 'gallery'):
        target = work / folder
        target.mkdir()
        for source in (ROOT / 'src' / folder).glob('*.cs'):
            shutil.copyfile(source, target / source.name)
    native = work / 'native'
    for name in ('build.ps1', 'keyboard.ico', 'paw-poses.png'):
        shutil.copyfile(ROOT / 'src/native' / name, native / name)
    powershell = Path(os.environ['WINDIR']) / 'System32/WindowsPowerShell/v1.0/powershell.exe'
    run(powershell, '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass',
        '-File', native / 'build.ps1')
    for name in ('KeycapPet.exe', 'KeycapPet.Gallery.exe', 'keyboard.ico'):
        shutil.copyfile(native / name, payload / name)
    for name in ('LICENSE', 'README.md', 'THIRD-PARTY.md'):
        shutil.copyfile(ROOT / name, payload / name)


def install_resources(payload, showcase):
    for name in CREATION_FILES:
        source = ROOT / name
        if source.resolve() != source or not source.is_file():
            raise ValueError(f'Missing or linked creator file: {name}')
        target = payload / name
        target.parent.mkdir(exist_ok=True, parents=True)
        shutil.copyfile(source, target)
    if showcase is not None:
        target = payload / 'assets/showcase-v1.json'
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(showcase, target)
        verify(target, PREVIEW_SHA256)


def build_keyboard(work, payload, renderer):
    board = build_starter(payload / 'assets/keyboards')
    previews = payload / 'assets/previews'
    previews.mkdir()
    run(renderer, '--skip-system-fonts', '--width', 480,
        board / 'keyboard.svg', previews / f'{board.name}.png')

    # Test SVG before creating the fallback atlases, so failures stay visible.
    for mode in ('svg', 'png'):
        if mode == 'png':
            for svg in board.glob('atlas*.svg'):
                run(renderer, '--skip-system-fonts', svg, svg.with_suffix('.png'))
        for effect in ('tone', 'color'):
            for gap in ('clear', 'dark'):
                shot = work / f'{mode}-{effect}-{gap}.png'
                run(payload / 'KeycapPet.exe', '--self-test', board, shot, effect, gap, mode)
                if not shot.read_bytes().startswith(b'\x89PNG\r\n\x1a\n'):
                    raise ValueError(f'Invalid Snow 68 self-test image ({mode}, {effect}, {gap})')
    print('Snow 68 passed both press effects with SVG/PNG and clear/dark gaps.', flush=True)


def build_installer(work, payload):
    scripts = ROOT / 'src/installer'
    release = work / 'installer'
    run(sys.executable, '-E', '-B', scripts / 'build.py', '--payload', payload,
        '--out', release, '--version', VERSION)
    run(sys.executable, '-E', '-B', scripts / 'verify.py', '--release', release,
        '--payload', payload)
    return release / 'KeycapPet-Setup.exe'


def publish(source, destination):
    # Windows rename fails if the target exists. Keep every earlier build intact.
    candidate = destination
    number = 1
    while True:
        try:
            return source.rename(candidate)
        except FileExistsError:
            number += 1
            candidate = destination.with_name(f'{destination.stem}-{number}{destination.suffix}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--resvg', type=Path, metavar='EXE',
                        help='Use a local copy of the official resvg 0.51.0 Windows x64 executable')
    parser.add_argument('--showcase', type=Path, metavar='JSON',
                        help='Embed the verified offline model previews for this release')
    parser.add_argument('--hd-previews', type=Path, metavar='ZIP',
                        help='Embed the verified HD gallery previews for this release')
    parser.add_argument('--payload-only', action='store_true',
                        help='Build the runnable application folder and skip the installer')
    args = parser.parse_args()
    if os.name != 'nt' or sys.version_info < (3, 9):
        parser.error('Building requires Windows and Python 3.9 or newer.')
    if not args.payload_only and sys.version_info[:2] != (3, 12):
        parser.error('Use Python 3.12 for the MSI installer or pass --payload-only.')

    output = ROOT / 'artifacts'
    output.mkdir(exist_ok=True)
    if output.resolve() != output:
        parser.error('The artifacts directory must be a local folder inside the project.')
    with tempfile.TemporaryDirectory(prefix='build-', dir=output) as tmp:
        work = Path(tmp)
        payload = work / 'payload'
        payload.mkdir()
        install_hd_previews(payload, args.hd_previews)
        renderer = prepare_renderer(work, payload, args.resvg)
        compile_app(work, payload)
        build_keyboard(work, payload, renderer)
        install_resources(payload, args.showcase)
        if args.payload_only:
            result = publish(payload, output / 'payload-Lite')
        else:
            setup = build_installer(work, payload)
            result = publish(setup, output / f'KeycapPet-Setup-{VERSION}-Lite.exe')
    print('Built', result)


if __name__ == '__main__':
    main()
