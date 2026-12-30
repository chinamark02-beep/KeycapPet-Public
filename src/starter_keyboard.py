"""Generate Mint 68, the standalone 65% keyboard for an engine-only checkout."""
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
# Top, skirt and ink colors.
IVORY = ('f2f6f2', 'a1b2b2', '27393e')
GRAPHITE = ('495b66', '24333d', 'eef9f7')
MINT = ('80e7c9', '319f89', '153e3b')
AMBER = ('ffbc50', 'c4651f', '59290a')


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
        # Paw pad and toes, flanked by fine rules.
        return ('<path d="M-10 6Q0-11 10 6Q15 17 0 13Q-15 17-10 6"/>'
                '<path d="M-67 3H-25M25 3H67" stroke="currentColor" stroke-width="2" opacity=".5"/>'
                + ''.join(f'<ellipse cx="{x}" cy="{y}" rx="3.5" ry="5"/>'
                          for x, y in [(-13, -3), (-5, -10), (5, -10), (13, -3)]))
    name = 'Shift' if code.startswith('Shift') else code.removeprefix('Key').removeprefix('Digit')
    symbols = LABELS[code] if code in LABELS else [name]
    scale = .64 if len(symbols) > 1 else 1
    paths = ''.join(f'<path transform="translate({i*22} 0)" d="{GLYPHS[ch]}"/>'
                    for i, ch in enumerate(symbols))
    return (f'<g fill="none" stroke="currentColor" stroke-width="3.3" stroke-linecap="round" '
            f'stroke-linejoin="round" transform="scale({scale}) translate({4-len(symbols)*11} -10)">{paths}</g>')


def cap(key, frame):
    code, width = key['code'], key['w']
    palette = GRAPHITE if code in LABELS or code in ('Tab', 'Backspace', 'ShiftLeft', 'ShiftRight',
                                                      'MetaLeft', 'ContextMenu') else IVORY
    if code.startswith('Arrow') or code in ('Space', 'Enter', 'Escape'):
        palette = MINT
    depth = frame / (FRAMES - 1)

    def blend(start, end):
        return '#' + bytes(round(a + (b-a)*depth)
                           for a, b in zip(bytes.fromhex(start), bytes.fromhex(end))).hex()

    face, skirt, ink = map(blend, palette, AMBER)
    if palette == GRAPHITE:
        # Interpolating white through brown would hide modifier labels mid-stroke.
        ink = '#' + GRAPHITE[2] if depth < .3 else '#152529'
    y = 4 + round(9*depth)
    ridge = '<rect x="-9" y="20" width="18" height="3" rx="1.5" opacity=".25"/>' if code in ('KeyF', 'KeyJ') else ''
    return (f'<rect x="3" y="{y}" width="{width-6}" height="{77-y}" rx="13" fill="{skirt}"/>'
            f'<rect x="5" y="{y}" width="{width-10}" height="60" rx="12" fill="{face}"/>'
            f'<rect x="6" y="{y+1}" width="{width-12}" height="58" rx="11" fill="url(#satin)" '
            f'stroke="white" stroke-opacity=".32"/>'
            f'<g transform="translate({width//2} {y+30})" color="{ink}" fill="{ink}">{legend(code)}{ridge}</g>')


def svg(keys, dark=None):
    # The HTML preview toggles frames inside each key. Desktop atlases stack
    # complete boards vertically, so the runtime can copy one cell per key.
    preview = dark is None
    height = HEIGHT if preview else HEIGHT * FRAMES
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {WIDTH} {height}">',
             '<defs><linearGradient id="satin" x2="0" y2="1">'
             '<stop stop-color="white" stop-opacity=".2"/>'
             '<stop offset=".58" stop-color="white" stop-opacity="0"/>'
             '<stop offset="1" stop-color="#13282a" stop-opacity=".07"/></linearGradient></defs>']
    rim = ('<path fill-rule="evenodd" fill="#263741" d="M34 0H1286Q1320 0 1320 34V406Q1320 440 1286 440'
           'H34Q0 440 0 406V34Q0 0 34 0ZM34 17H1286Q1303 17 1303 34V406Q1303 423 1286 423'
           'H34Q17 423 17 406V34Q17 17 34 17Z"/>'
           '<rect x="4" y="4" width="1312" height="429" rx="28" fill="none" stroke="#516673" stroke-width="3"/>'
           '<rect x="609" y="426" width="102" height="4" rx="2" fill="#80e7c9"/>')
    plate = '<rect x="12" y="12" width="1296" height="416" rx="22" fill="#142029"/>'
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
                parts.append(f'<g transform="translate({key["x"]} {key["y"]})">{cap(key, f)}</g>')
            parts.append('</g>')
    return '\n'.join(parts + ['</svg>'])


def build_starter(keyboards):
    info = dict(formatVersion=1, id='mint68', name='Mint 68',
                menu=dict(model='Mint 68', color='石墨薄荷', keycaps='薄荷猫爪'),
                capabilities=dict(modes=['2d'], views=[], effects=['color'], lighting=['off']))
    folder = keyboards / info['id']
    folder.mkdir(parents=True)
    model = layout()
    for name, data in [('keyboard', info), ('layout', model)]:
        (folder/f'{name}.json').write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf8')
    for name, dark in [('keyboard', None), ('atlas', False), ('atlas-dark', True)]:
        (folder/f'{name}.svg').write_text(svg(model['keys'], dark), encoding='utf8')
    return folder
