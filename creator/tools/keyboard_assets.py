"""Collect each declared board/keycap assembly into its flat desktop package."""
import json
import math
from pathlib import Path
import shutil
import struct

LIBRARY = Path(__file__).resolve().parents[1] / 'library'
VIEWS = ('top', 'typing', 'front', 'left', 'rear')
EFFECTS = ('tone', 'color', 'opacity')


def check_left_view(spec, source):
    """Check the Kick75 desktop camera AND the projected rest positions, before packaging."""
    camera = json.loads((LIBRARY.parent/'src/three/left-view.json').read_text('utf-8-sig'))
    if camera != dict(azimuth=-31.78, elevation=49, roll=20) or spec.get('leftView') != camera:
        raise ValueError(f'{source}: rebake left with the shared Kick75 camera (including roll)')
    frames = {k['code']: k['frames'] for k in spec['keys']}
    anchors = ('KeyA', 'KeyL', 'KeyQ', 'KeyZ')
    if not set(anchors).issubset(frames):
        return  # No comparable QWERTY rows on standalone keypads.
    def center(code):
        if not frames[code]:
            raise ValueError(f'{source}: hidden left-view anchor {code}')
        _, _, width, height, x, y = frames[code][0]
        return complex(x + width / 2, y + height / 2)
    a, l, q, z = map(center, anchors)
    pitch = (l - a) / 8
    if pitch.real <= 0:
        raise ValueError(f'{source}: invalid A to L projection')
    slope = math.degrees(math.atan2(pitch.imag, pitch.real))
    across = (z - q) / pitch
    # Measured across the five keyboard shapes. Allow for perspective and sculpt.
    if not (-7.5 < slope < -3.0 and .68 < across.real < 1.40 and 1.58 < across.imag < 2.20):
        raise ValueError(f'{source}: unexpected left projection {slope:.2f}°, Q-Z {across:.2f} pitches')
    return round(slope, 3), round(across.real, 3), round(across.imag, 3)


def segment(value):
    if not isinstance(value, str) or value in ('', '.', '..') or Path(value).name != value:
        raise ValueError(f'Expected a folder name, got {value!r}')
    return value


def options(values, allowed, empty=False):
    if (not isinstance(values, list) or (not empty and not values) or
            any(v not in allowed for v in values) or len(set(values)) != len(values)):
        raise ValueError(f'Invalid capability selection {values!r}; available: {allowed!r}')
    return values


def png_size(path):
    """Read the PNG signature and IHDR dimensions without decoding a full atlas."""
    with path.open('rb') as stream:
        header = stream.read(24)
    if len(header) != 24 or header[:16] != b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR':
        raise ValueError(f'{path}: invalid PNG header')
    size = struct.unpack('>II', header[16:])
    if not all(size):
        raise ValueError(f'{path}: invalid PNG dimensions')
    return size


def collect_red_frames(source, dest):
    for name in ('case.png', 'atlas.png'):
        red = source / ('red-' + name)
        if not red.is_file():
            raise ValueError(f'{source}: steady red needs both red-case.png and red-atlas.png')
        if png_size(red) != png_size(dest/name):
            raise ValueError(f'{red}: dimensions must match {name}')
        shutil.copy2(red, dest/red.name)


def menu_labels(entry):
    """Read explicit display labels without parsing legacy package names or IDs."""
    if 'menu' not in entry:
        return None
    menu = entry['menu']
    result = {}
    for key in ('model', 'color', 'keycaps'):
        text = menu.get(key) if isinstance(menu, dict) else None
        if not isinstance(text, str) or not text.strip() or not text.isprintable():
            raise ValueError(f"{entry['id']}: expected a nonempty single-line menu.{key}")
        result[key] = text.strip()
    return result


def package_info(entry):
    data = {'formatVersion': 1, 'id': entry['id'], 'name': entry['name']}
    menu = menu_labels(entry)
    if menu:
        data['menu'] = menu
    return data


def assemblies(library=LIBRARY):
    ids = set()
    paths = {}
    for catalog in sorted((library / 'keyboards').glob('*/assemblies.json')):
        entries = json.loads(catalog.read_text('utf-8-sig'))['assemblies']
        combinations = set()
        for assembly in entries:
            ident = segment(assembly['id']).casefold()
            combo = segment(assembly['combination']).casefold()
            if ident in ids or combo in combinations:
                raise ValueError(f'{catalog}: repeated package id or assembly folder')
            ids.add(ident)
            combinations.add(combo)
            menu = menu_labels(assembly)
            if menu:
                path = tuple(label.casefold() for label in menu.values())
                if path in paths:
                    raise ValueError(f"{catalog}: {ident} and {paths[path]} share menu path {menu}")
                paths[path] = ident
            cap = library / 'keycaps' / segment(assembly['keycaps'])
            if not cap.is_dir():
                raise ValueError(f'{catalog}: missing keycap set {cap.name}')
            yield catalog.parent, cap, assembly


def vector_package_info(board, combination, inputs, dest, cap_source):
    """Keep the standalone vector generator's output usable as a custom 2D pack."""
    manifest = inputs/'keyboard.json'
    if manifest.is_file():
        shutil.copy2(manifest, dest/'keyboard.json')
    else:
        catalog = json.loads((board/'assemblies.json').read_text('utf-8-sig'))['assemblies']
        entry = next(item for item in catalog if item['combination'] == combination)
        data = package_info(entry)
        (dest/'keyboard.json').write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf8')
    licenses = inputs/'licenses' if (inputs/'licenses').is_dir() else cap_source.parent/'licenses'
    shutil.copytree(licenses, dest/'licenses', dirs_exist_ok=True)


def collect(board, caps, assembly, dest):
    config = assembly['capabilities']
    modes = options(config['modes'], ('2d', '3d'))
    effects = options(config['effects'], EFFECTS)
    views = options(config['views'], VIEWS, empty=True)
    paw_views = options(config.get('pawViews', []), ('typing', 'left'), empty=True)
    if not set(paw_views).issubset(views):
        raise ValueError(f"{assembly['id']}: pawViews must be available 3D views")
    lights = options(config['lighting'], ('off', 'rainbow', 'ripple', 'red'))
    # Steady red reuses the baked light masks. Only extend the packaged manifest.
    if 'red' not in lights and ('rainbow' in lights or 'ripple' in lights):
        lights = [*lights, 'red']
    if ('3d' in modes) != bool(views) or 'off' not in lights or (len(lights) > 1 and '3d' not in modes):
        raise ValueError(f"{assembly['id']}: inconsistent modes, fixed views or lighting")
    combination = segment(assembly['combination'])
    layout_file = (board / assembly['layout']).resolve()
    if not layout_file.is_relative_to(board.resolve()):
        raise ValueError(f'{layout_file} is outside the keyboard library folder')
    layout = json.loads(layout_file.read_text('utf-8-sig'))
    codes = {k['code'] for k in layout['keys']}
    if len(codes) != len(layout['keys']) or len(codes) != assembly['keyCount']:
        raise ValueError(f"{assembly['id']}: key count or codes do not match the assembly")
    dest.mkdir(parents=True)
    shutil.copy2(layout_file, dest/'layout.json')
    metadata = package_info(assembly)
    metadata['capabilities'] = dict(config, lighting=lights)
    (dest/'keyboard.json').write_text(json.dumps(metadata, ensure_ascii=False, indent=2)+'\n', encoding='utf8')
    for source in (board/'licenses', caps/'licenses'):
        if source.is_dir():
            for file in source.rglob('*'):
                if not file.is_file():
                    continue
                target = dest/'licenses'/file.relative_to(source)
                if target.exists() and target.read_bytes() != file.read_bytes():
                    raise ValueError(f'Different license texts at {target}')
                target.parent.mkdir(exist_ok=True, parents=True)
                shutil.copy2(file, target)
    if '2d' in modes:
        source = board/'2d/runtime'/combination
        for effect in effects:
            suffix = '' if effect == 'color' else '-' + effect
            for gap in ('', '-dark'):
                name = f'atlas{gap}{suffix}'
                files = [source/(name+ext) for ext in ('.svg', '.png')]
                present = [file for file in files if file.is_file()]
                if not present:
                    raise ValueError(f'{source}: missing {name} SVG or PNG')
                for file in present:
                    shutil.copy2(file, dest/file.name)
        if (source/'keyboard.svg').is_file():
            shutil.copy2(source/'keyboard.svg', dest/'keyboard.svg')
    if '3d' in modes:
        source = board/'3d/builds'/combination/'baked'
        baked = dest/'baked'
        baked.mkdir()
        # A steady-only assembly may provide a matched, prelit case and key atlas.
        red_frames = set(lights) == {'off', 'red'} and any(
            (source/view/name).is_file() for view in views for name in ('red-case.png', 'red-atlas.png'))
        has_leds = len(lights) > 1 and not red_frames and (source/'leds.json').is_file()
        if has_leds:
            shutil.copy2(source/'leds.json', baked/'leds.json')
        elif 'ripple' in lights:
            raise ValueError(f'{source}: ripple needs a physical LED map')
        elif len(lights) > 1 and not red_frames:
            if not (source/'ambient.json').is_file():
                raise ValueError(f'{source}: missing lighting assets for {lights}')
            shutil.copy2(source/'ambient.json', baked/'ambient.json')
        lit_views = []
        for view in views:
            dst = baked/view
            dst.mkdir()
            for file in ('case.png', 'atlas.png', 'view.json'):
                shutil.copy2(source/view/file, dst/file)
            spec = json.loads((dst/'view.json').read_text('utf-8-sig'))
            if {k['code'] for k in spec['keys']} != codes:
                raise ValueError(f'{source/view}: view and physical layout key sets differ')
            if view == 'left':
                check_left_view(spec, source/view)
            if view in paw_views:
                keys = {k['code']: k['frames'] for k in spec['keys']}
                if ((spec['width'], spec['height']) != (1680, 720) or
                        not {'KeyF', 'KeyJ', 'Space'}.issubset(keys) or
                        any(not frames or min(frames[-1][2:4]) <= 0 for frames in keys.values())):
                    raise ValueError(f'{source/view}: typing paws need visible keys and home anchors on a 1680 x 720 bake')
                def pressed_x(code):
                    frame = keys[code][-1]
                    return frame[4] + frame[2] / 2
                if pressed_x('KeyJ') <= pressed_x('KeyF'):
                    raise ValueError(f'{source/view}: invalid F/J positions for typing paws')
            if spec.get('panel') is not None:
                panel = spec['panel']
                sequence = panel['codes']
                if (not sequence or len(sequence) != len(set(sequence)) or not set(sequence) <= codes or
                        not 0 < panel['width'] <= spec['width'] or not 0 < panel['height'] <= spec['height'] or
                        not 0 <= panel['x'] <= spec['width'] - panel['width'] or
                        not 0 <= panel['y'] <= spec['height'] - panel['height']):
                    raise ValueError(f'{source/view}: invalid panel coordinates or codes')
                shutil.copy2(source/view/'panel.png', dst/'panel.png')
            if red_frames:
                collect_red_frames(source/view, dst)
                lit_views.append(view)
            elif has_leds:
                for file in ('led-plate.png', 'led-atlas.png'):
                    shutil.copy2(source/view/file, dst/file)
                lit_views.append(view)
            elif len(lights) > 1 and (source/view/'ambient.json').is_file():
                for file in ('ambient.json', 'ambient.png', 'ambient-case.png'):
                    shutil.copy2(source/view/file, dst/file)
                lit_views.append(view)
        if len(lights) > 1 and not lit_views:
            raise ValueError(f'{source}: lighting selected, but no enabled view provides it')
