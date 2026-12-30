"""Generate Snow 68, the standalone 65% keyboard for an engine-only checkout."""
import json

WIDTH, HEIGHT, FRAMES = 1320, 440, 7
# Pitch is 80, quarter-unit increments are 20. All keys occupy disjoint cells.
ROWS = (
    'Escape 1 2 3 4 5 6 7 8 9 0 Minus Equal Backspace Delete',
    'Tab Q W E R T Y U I O P BracketLeft BracketRight Backslash PageUp',
    'CapsLock A S D F G H J K L Semicolon Quote Enter PageDown',
    'ShiftLeft Z X C V B N M Comma Period Slash ShiftRight ArrowUp End',
    'ControlLeft MetaLeft AltLeft Space AltRight ContextMenu ControlRight ArrowLeft ArrowDown ArrowRight',
)
WIDTHS = dict(Backspace=160, Tab=120, Backslash=120, CapsLock=140, Enter=180, ShiftLeft=180,
              ShiftRight=140, ControlLeft=100, MetaLeft=100, AltLeft=100, Space=500)

# Original single-stroke legends on a 14 by 20 grid. Neither the browser nor
# resvg needs an installed font. Multi-letter labels use the same strokes.
GLYPHS = {
    'A': 'M0 20 7 0 14 20M3 13H11', 'B': 'M0 0V20H8C16 20 16 10 8 10H0 8C15 10 15 0 8 0Z',
    'C': 'M14 3C9 -3 0 0 0 10S9 23 14 17', 'D': 'M0 0V20H5C17 20 17 0 5 0Z',
    'E': 'M13 0H1V20H13M1 10H11', 'F': 'M13 0H1V20M1 10H11',
    'G': 'M14 3C9 -3 0 0 0 10S9 22 14 18V11H8', 'H': 'M0 0V20M14 0V20M0 10H14',
    'I': 'M2 0H12M7 0V20M2 20H12', 'J': 'M12 0V14C12 22 1 22 1 15',
    'K': 'M0 0V20M13 0 0 13M6 7 14 20', 'L': 'M1 0V20H13',
    'M': 'M-1 20V0L7 13 15 0V20', 'N': 'M0 20V0L14 20V0',
    'O': 'M0 10C0 -4 14 -4 14 10S0 24 0 10Z', 'P': 'M0 20V0H7C16 0 16 12 7 12H0',
    'Q': 'M0 10C0 -4 14 -4 14 10S0 24 0 10ZM9 14 15 21',
    'R': 'M0 20V0H8C16 0 16 11 8 11H0M7 11 14 20',
    'S': 'M13 2C4 -4 -5 6 6 9L9 10C20 14 9 25 0 18', 'T': 'M0 0H14M7 0V20',
    'U': 'M0 0V13C0 23 14 23 14 13V0', 'V': 'M0 0 7 20 14 0',
    'W': 'M-2 0 2 20 7 7 12 20 16 0', 'X': 'M0 0 14 20M14 0 0 20',
    'Y': 'M0 0 7 11 14 0M7 11V20', 'Z': 'M0 0H14L0 20H14',
    '0': 'M1 10C1 -4 13 -4 13 10S1 24 1 10Z', '1': 'M2 4 8 0V20M2 20H13',
    '2': 'M1 4C4 -4 20 0 10 11L1 20H14', '3': 'M1 2C11 -4 18 8 6 9C19 9 13 25 0 18',
    '4': 'M11 20V0L0 14H15', '5': 'M13 0H2L1 9C17 3 17 25 1 19',
    '6': 'M12 1Q1 -2 1 14C1 23 14 22 14 14S1 6 1 14', '7': 'M0 0H14L5 20',
    '8': 'M7 9C-1 9 -1 0 7 0S15 9 7 9C-2 9 -2 20 7 20S16 9 7 9Z',
    '9': 'M2 19Q13 22 13 6C13 -3 0 -2 0 6S13 14 13 6',
    'Minus': 'M0 10H14', 'Equal': 'M0 6H14M0 14H14', 'Slash': 'M1 20 13 0',
    'BracketLeft': 'M11 0H4V20H11', 'BracketRight': 'M3 0H10V20H3', 'Backslash': 'M1 0 13 20',
    'Semicolon': 'M7 5V6M7 15 5 21', 'Quote': 'M8 1 6 8', 'Comma': 'M8 15 6 21', 'Period': 'M7 18V19',
    'Tab': 'M-5 10H13M6 3 13 10 6 17M19 1V19', 'Backspace': 'M18 10H-4M4 2 -4 10 4 18',
    'Enter': 'M20 1V13H-6M1 6 -6 13 1 20', 'ContextMenu': 'M-3 2H17M-3 10H17M-3 18H17',
    'MetaLeft': 'M-3 0H17V20H-3ZM7 0V20M-3 10H17',
    'ArrowLeft': 'M17 10H-3M5 2 -3 10 5 18', 'ArrowRight': 'M-3 10H17M9 2 17 10 9 18',
    'ArrowUp': 'M7 20V0M-1 8 7 0 15 8', 'ArrowDown': 'M7 0V20M-1 12 7 20 15 12',
    'Shift': 'M1 20V11H-5L7 0 19 11H13V20Z',
}
LABELS = dict(Escape='ESC', Delete='DEL', PageUp='PGU', PageDown='PGD', CapsLock='CAPS',
              End='END', AltLeft='ALT', AltRight='ALT', ControlLeft='CTRL', ControlRight='CTRL')
EFFECTS = {'tone': ('#292929', .28), 'color': ('#ffac25', .82)}

# A single set of gradients serves every cap, from the 1u arrows to the spacebar.
FINISH = """
<defs>
  <linearGradient id="case" x2="0" y2="1">
    <stop stop-color="#dadada"/>
    <stop offset=".01" stop-color="#fff"/>
    <stop offset=".06" stop-color="#fafafa"/>
    <stop offset=".93" stop-color="#ebebeb"/>
    <stop offset=".97" stop-color="#fff"/>
    <stop offset=".984" stop-color="#dedede"/>
    <stop offset="1" stop-color="#aaa"/>
  </linearGradient>
  <linearGradient id="skirt" x2="0" y2="1">
    <stop stop-color="#fafafa"/>
    <stop offset=".5" stop-color="#ccc"/>
    <stop offset=".8" stop-color="#d7d7d7"/>
    <stop offset=".95" stop-color="#bcbcbc"/>
    <stop offset="1" stop-color="#999"/>
  </linearGradient>
  <linearGradient id="dish" x2="0" y2="1">
    <stop stop-color="#eaeaea"/>
    <stop offset=".24" stop-color="#f8f8f8"/>
    <stop offset=".69" stop-color="#fff"/>
    <stop offset="1" stop-color="#f5f5f5"/>
  </linearGradient>
</defs>"""


def layout():
    keys = []
    for row, names in enumerate(ROWS):
        x = 20
        for name in names.split():
            code = name
            if len(name) == 1:
                code = ('Digit' if name.isdigit() else 'Key') + name
            width = WIDTHS.get(code, 80)
            keys.append(dict(code=code, x=x, y=20+row*80, w=width, h=80))
            x += width
        if x != WIDTH - 20:
            raise ValueError(f'Invalid width for row {row}')
    return dict(width=WIDTH, height=HEIGHT, frames=FRAMES, keys=keys)


def legend(code):
    if code == 'Space':
        return ('<g opacity=".7"><path d="M-10 6Q0-11 10 6Q15 17 0 13Q-15 17-10 6"/>'
                + ''.join(f'<ellipse cx="{x}" cy="{y}" rx="3.5" ry="5"/>'
                          for x, y in [(-13, -3), (-5, -10), (5, -10), (13, -3)]) + '</g>')
    name = 'Shift' if code.startswith('Shift') else code.removeprefix('Key').removeprefix('Digit')
    symbols = LABELS[code] if code in LABELS else [name]
    # Keep short legends legible even at a desktop width of about 420 pixels.
    scale, stroke = (.74, 3.9) if len(symbols) > 1 else (1.15, 3.2)
    paths = ''.join(f'<path transform="translate({i*20} 0)" d="{GLYPHS[ch]}"/>'
                    for i, ch in enumerate(symbols))
    return (f'<g fill="none" stroke="currentColor" stroke-width="{stroke}" stroke-linecap="round" '
            f'stroke-linejoin="round" transform="scale({scale}) translate({3-len(symbols)*10} -10)">{paths}</g>')


def cap(key, frame, effect=None):
    code, width = key['code'], key['w']
    depth = frame / (FRAMES - 1)
    y = 3 + round(10*depth)
    # The lower edge stays fixed while the dish and its legends travel together.
    body = f'x="2" y="{y}" width="{width-4}" height="{78-y}" rx="12"'
    # The offline HTML preview toggles these overlays without duplicating the legends.
    layers = []
    modes = EFFECTS if effect is None else (effect,)
    for mode in modes:
        tint, opacity = EFFECTS[mode]
        attrs = ''
        if effect is None:
            display = 'inline' if mode == 'tone' else 'none'
            attrs = f' data-feedback="{mode}" display="{display}"'
        layers.append(f'<rect {body} fill="{tint}" opacity="{opacity*depth:.3f}"{attrs}/>')
    ridge = ('<rect x="-9" y="20" width="18" height="3" rx="1.5" opacity=".28"/>'
             if code in ('KeyF', 'KeyJ') else '')
    return (f'<rect {body} fill="url(#skirt)" stroke="#999" stroke-width="1"/>'
            f'<rect x="7" y="{y+1}" width="{width-14}" height="58" rx="9" fill="url(#dish)" '
            f'stroke="white" stroke-width="2"/>'
            f'{"".join(layers)}'
            f'<g transform="translate({width//2} {y+30})" color="#373737" fill="currentColor">'
            f'{legend(code)}{ridge}</g>')


def svg(keys, dark=None, effect='tone'):
    # The HTML preview toggles frames inside each key. Desktop atlases stack
    # complete boards vertically, so the runtime can copy one cell per key.
    preview = dark is None
    height = HEIGHT if preview else HEIGHT * FRAMES
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {WIDTH} {height}">', FINISH]
    rim = ('<path fill-rule="evenodd" fill="url(#case)" stroke="#aaa" stroke-width="2" d="M34 1H1286Q1319 1 1319 34'
           'V406Q1319 439 1286 439H34Q1 439 1 406V34Q1 1 34 1ZM34 19H1286Q1301 19 1301 34'
           'V406Q1301 421 1286 421H34Q19 421 19 406V34Q19 19 34 19Z"/>'
           '<rect x="4" y="4" width="1312" height="425" rx="27" fill="none" stroke="white" stroke-width="3"/>'
           '<rect x="619" y="426" width="82" height="4" rx="2" fill="white" stroke="#bbb"/>')
    plate = '<rect x="12" y="12" width="1296" height="416" rx="22" fill="#555"/>'
    if preview:
        parts.extend(['<g data-gap="clear"/>', f'<g data-gap="dark" display="none">{plate}</g>', rim])
        for key in keys:
            parts.append(f'<g data-key="{key["code"]}" transform="translate({key["x"]} {key["y"]})">')
            for f in range(FRAMES):
                display = 'none' if f else 'inline'
                parts.append(f'<g data-frame="{f}" display="{display}">{cap(key, f)}</g>')
            parts.append('</g>')
    else:
        for f in range(FRAMES):
            parts.append(f'<g transform="translate(0 {f*HEIGHT})">')
            if dark:
                parts.append(plate)
            parts.append(rim)
            for key in keys:
                parts.append(f'<g transform="translate({key["x"]} {key["y"]})">{cap(key, f, effect)}</g>')
            parts.append('</g>')
    return '\n'.join(parts + ['</svg>'])


def build_starter(keyboards):
    # Keep the original package ID for saved settings and gallery selection.
    info = dict(formatVersion=1, id='mint68', name='Snow 68',
                menu=dict(model='Snow 68', color='纯白', keycaps='雪白猫爪'),
                capabilities=dict(modes=['2d'], views=[], effects=list(EFFECTS), lighting=['off']))
    folder = keyboards / info['id']
    folder.mkdir(parents=True)
    model = layout()
    for name, data in [('keyboard', info), ('layout', model)]:
        (folder/f'{name}.json').write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf8')
    (folder/'keyboard.svg').write_text(svg(model['keys']), encoding='utf8')
    for name, dark in [('atlas', False), ('atlas-dark', True)]:
        for effect in EFFECTS:
            suffix = '' if effect == 'color' else '-' + effect
            (folder/f'{name}{suffix}.svg').write_text(svg(model['keys'], dark, effect), encoding='utf8')
    return folder
