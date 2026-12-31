"""Prepare catalog.json and keyboard ZIPs for a private KeycapPet Release, offline."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import zipfile

from keyboard_assets import assemblies, collect, png_size


RENDERER = Path(__file__).resolve().parents[1] / 'src/native/KeycapPet.exe'
PACKAGE_ID = re.compile(r'[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}')
RESERVED = re.compile(r'CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9]', re.IGNORECASE)


def check_text(value, field, limit):
    # Match the gallery's .NET string length, measured in UTF-16 code units.
    if (not isinstance(value, str) or not value.strip() or not value.isprintable()
            or len(value.encode('utf-16-le')) > 2 * limit):
        raise ValueError(f'{field} must contain 1 to {limit} printable characters')


def select_packages(ids):
    wanted = {value.casefold() for value in ids} if ids else None
    result = []
    for board, caps, assembly in assemblies():
        ident = assembly['id']
        if wanted is not None:
            if ident.casefold() not in wanted:
                continue
            wanted.remove(ident.casefold())
        if not PACKAGE_ID.fullmatch(ident) or RESERVED.fullmatch(ident):
            raise ValueError(f'Invalid package ID: {ident!r}')
        config = assembly['capabilities']
        if not assembly.get('menu') or 'left' not in config['views'] or 'color' not in config['effects']:
            raise ValueError(f'{ident}: catalog requires menu labels, left view and color effect')
        check_text(assembly.get('name'), f'{ident} name', 180)
        for key, limit in [('model', 80), ('color', 80), ('keycaps', 100)]:
            check_text(assembly['menu'][key].strip(), f'{ident} menu.{key}', limit)
        if type(assembly.get('keyCount')) is not int or not 1 <= assembly['keyCount'] <= 512:
            raise ValueError(f'{ident}: expected 1 to 512 keys')
        result.append((board, caps, assembly))
    if wanted:
        raise ValueError('Unknown package IDs: ' + ', '.join(sorted(wanted)))
    if not 1 <= len(result) <= 256:
        raise ValueError('Select between 1 and 256 keyboard packages')
    return result


def write_zip(package, target):
    # ZipInfo defaults to 1980-01-01. Do not inherit local mtimes or permissions.
    files = sorted(path.relative_to(package).as_posix() for path in package.rglob('*') if path.is_file())
    if len(files) > 256:
        raise ValueError(f'{target.name}: more than 256 files')
    total = 0
    with zipfile.ZipFile(target, 'x') as archive:
        for name in files:
            path = package / name
            # collect() copies the entire licenses subtree. Only ship license texts.
            if name.startswith('licenses/') and path.name != 'LICENSE' and path.suffix.lower() not in ('.md', '.txt'):
                raise ValueError(f'{target.name}: unexpected license file {name}')
            size = path.stat().st_size
            total += size
            limit = {'.png': 64, '.svg': 8}.get(path.suffix, 2)
            if not 0 < size <= limit * 1024 * 1024 or total > 512 * 1024 * 1024:
                raise ValueError(f'{target.name}: empty file or unpacked size limit exceeded at {name}')
            info = zipfile.ZipInfo(name)
            info.create_system = 3
            info.external_attr = 0o100644 << 16
            info.compress_type = zipfile.ZIP_DEFLATED
            with path.open('rb') as source, archive.open(info, 'w') as dest:
                shutil.copyfileobj(source, dest)
    if target.stat().st_size > 256 * 1024 * 1024:
        raise ValueError(f'{target.name} exceeds 256 MiB')
    with zipfile.ZipFile(target) as archive:
        damaged = archive.testzip()
        if damaged is not None:
            raise ValueError(f'{target.name}: failed CRC for {damaged}')
    with target.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def render_preview(renderer, package, image):
    subprocess.run([renderer, '--self-test-view', package, 'left', image, '480', 'color', '100'],
                   check=True, timeout=60)
    if image.stat().st_size > 320 * 1024 or max(png_size(image)) != 480:
        raise ValueError(f'{package.name}: expected a 480 px preview up to 320 KiB')
    data = image.read_bytes()
    if data[25:26] != b'\x06':  # PNG IHDR color type 6 = truecolor with alpha
        raise ValueError(f'{package.name}: expected an RGBA preview')
    return base64.b64encode(data).decode('ascii')


def export_package(board, caps, assembly, stage, renderer, version):
    ident = assembly['id']
    target = stage / (ident + '.zip')
    with tempfile.TemporaryDirectory(dir=stage.parent) as scratch:
        package = Path(scratch) / ident
        collect(board, caps, assembly, package)
        # collect() normalizes labels and may add steady red to supported lights.
        manifest = json.loads((package / 'keyboard.json').read_text('utf-8'))
        config = manifest['capabilities']
        features = {key: config[key] for key in ('modes', 'views', 'effects', 'lighting')}
        features['pawViews'] = config.get('pawViews', [])
        digest = write_zip(package, target)
        preview = render_preview(renderer, package, Path(scratch) / 'preview.png')
        return dict(id=ident, name=manifest['name'], menu=manifest['menu'],
                    capabilities=features, keys=assembly['keyCount'], size=target.stat().st_size,
                    sha256=digest, version=version, preview=preview)


def export(output, renderer, ids, version, prefix=''):
    if output.exists() or output.is_symlink():
        raise ValueError(f'--out must be a new directory: {output}')
    if not renderer.is_file():
        raise ValueError(f'Build src/native/KeycapPet.exe or pass --renderer: {renderer} not found')
    check_text(version, '--version', 40)
    packages = select_packages(ids)
    if prefix:
        if not PACKAGE_ID.fullmatch(prefix):
            raise ValueError('Invalid --id-prefix')
        for _, _, item in packages:
            ident = prefix + item['id']
            if not PACKAGE_ID.fullmatch(ident) or RESERVED.fullmatch(ident):
                raise ValueError(f'Invalid or too long after prefixing: {ident}')
            item['id'] = ident
            item['menu']['keycaps'] += ' · ' + prefix.rstrip('-_')
            item['name'] += ' · ' + prefix.rstrip('-_')
            check_text(item['menu']['keycaps'], 'prefixed keycaps', 100)
            check_text(item['name'], 'prefixed name', 180)
    output.parent.mkdir(parents=True, exist_ok=True)
    # Rename only a complete release on the same filesystem as the destination.
    with tempfile.TemporaryDirectory(prefix='.keycappet-', dir=output.parent) as tmp:
        stage = Path(tmp) / 'release'
        stage.mkdir()
        items = []
        for index, (board, caps, assembly) in enumerate(packages, 1):
            print(f"[{index}/{len(packages)}] {assembly['id']}", flush=True)
            items.append(export_package(board, caps, assembly, stage, renderer, version))
        catalog = json.dumps(dict(formatVersion=1, items=items), ensure_ascii=False,
                             separators=(',', ':')).encode('utf-8')
        if len(catalog) > 12 * 1024 * 1024:
            raise ValueError('catalog.json exceeds 12 MiB. Export fewer packages.')
        (stage / 'catalog.json').write_bytes(catalog)
        stage.rename(output)
    print(f'Exported {len(items)} packages and catalog.json to {output}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    selection = parser.add_mutually_exclusive_group(required=True)
    selection.add_argument('--id', dest='ids', action='extend', nargs='+', help='One or more assembly IDs')
    selection.add_argument('--all', action='store_true', help='Include every assembly in the library')
    parser.add_argument('--out', type=Path, required=True, help='New output directory')
    parser.add_argument('--id-prefix', default='', help='Optional independent install IDs, e.g. demo-')
    parser.add_argument('--renderer', type=Path, default=RENDERER, help='Path to a trusted KeycapPet.exe')
    parser.add_argument('--version', default='1', help='Version label for all exported packages (default: 1)')
    args = parser.parse_args()
    try:
        export(args.out.absolute(), args.renderer.resolve(), args.ids, args.version, args.id_prefix)
    except (OSError, ValueError, subprocess.SubprocessError, zipfile.BadZipFile) as error:
        parser.error(str(error))


if __name__ == '__main__':
    main()
