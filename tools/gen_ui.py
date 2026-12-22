"""Writes Forge.ui, the full-screen window of the crafting forge.

    python tools/gen_ui.py

Drawn after the approved prototype, which is 1920x1080 pixels; .ui units are 1600 high, so everything is scaled by
1600/1080. Stock 3.29 controls and images only, ids unique in the whole file, UTF-16LE with BOM and CRLF.
The root is stretched over the screen by the client half (ForgeWindow.cs) and "content" centred in it.
"""
from pathlib import Path

OUT = Path(__file__).resolve().parent.parent / 'mods/vaalforged-crafting/client-assets/Metadata/UI/Mods/vaalforged-crafting/Forge.ui'
ART = 'Art/2DArt/UIImages/'
WIDTH, HEIGHT = 2844, 1600
# The buttons and the title stay in the middle part, which every screen shows. The frames at the edges are moved further in by the
# client on a screen narrower than 16:9 (ForgeLayout.Outer).
NARROW = 1600 * 4 // 3
LEFT, RIGHT = (WIDTH - NARROW) // 2, (WIDTH + NARROW) // 2

out, ind = [], 0


def px(prototype):
    """Prototype pixels as .ui units."""
    return round(prototype * 1600 / 1080)


def w(s=''):
    out.append('\t' * ind + s if s else '')


class block:
    """with block(...): a control with children; block(...).leaf() for one without."""

    def __init__(self, kind, id, x, y, wd, h, *extra):
        global ind
        w()
        w(f'begin {kind}')
        ind += 1
        for line in (f'id = {id};', f'location = {x}, {y};', f'size = {wd}, {h};', *extra):
            w(line)

    def __enter__(self):
        return self

    def __exit__(self, *_):
        global ind
        ind -= 1
        w('end')

    def leaf(self):
        self.__exit__()


NO_MOUSE, HIDDEN = 'mouse_enabled = false;', 'visible = false;'
GOLD, SAND, MUTED = 'rgb( 226, 189, 120 )', 'rgb( 163, 141, 104 )', 'rgb( 141, 123, 92 )'
MAGIC, TIER, NAME = 'rgb( 154, 154, 255 )', 'rgb( 240, 177, 78 )', 'rgb( 179, 154, 108 )'


def sprite(name):
    return f'background = "{ART}{name}", stretch;'


def label(id, x, y, wd, h, text, size, colour, align='MiddleCentre', font='LargeSC', *extra):
    block('Label', id, x, y, wd, h, 'auto_size = false;', NO_MOUSE, f'text_align = {align};',
          f'font = Fonts.{font}, {size}, false, false;', f'foreground_colour = {colour};', 'outline_colour = rgb( 0, 0, 0 );',
          f'text = "{text}";', *extra).leaf()


def picture(id, x, y, wd, h, *extra):
    """A frame that only shows something and lets the mouse through."""
    block('Frame', id, x, y, wd, h, NO_MOUSE, *extra).leaf()


def button(id, x, y, wd, text):
    """The stock generic button: its three pieces and the caption let the mouse through to the button."""
    h, left, right = px(58), px(32), px(31)
    with block('BasicButton', id, x, y, wd, h, 'mouse_enabled = true;'):
        for piece, at, width in (('Left', 0, left), ('Middle', left, wd - left - right), ('Right', wd - right, right)):
            picture(f'{id}_{piece.lower()}', at, 0, width, h, sprite(f'Common/ButtonGenericNormal{piece}'))
        label(f'{id}_text', 0, 0, wd, h, text, px(24), 'rgb( 232, 207, 157 )')


def outline(id, x, y, wd, h):
    """The line around what is selected, as four bars: the game's own border is one unit wide, less than a pixel."""
    line = 3
    with block('Frame', id, x, y, wd, h, NO_MOUSE, HIDDEN):
        for side, *bar in (('top', 0, 0, wd, line), ('bottom', 0, h - line, wd, line),
                           ('left', 0, line, line, h - 2 * line), ('right', wd - line, line, line, h - 2 * line)):
            picture(f'{id}_{side}', *bar, 'background_colour = rgb( 255, 152, 50 );')


# A dark place with a thin line around it: an orb's card and a cell of the inventory.
CARD = 'background_colour = argb( 204, 10, 8, 8 );', 'pixel_border_colour = rgb( 74, 56, 34 );'

# The sizes that ForgeLayout.cs repeats; LayoutTests compares the two.
TEXT_WIDTH, NAME_HEIGHT, RANGE_HEIGHT, PLATE_LINES = 635, 32, 28, 5
CELL = 47
HINT_ROWS, POOL_ROWS, POOL_ROW, POOL_TEXT = 5, 10, 32, 455

EDGE, PLATE_WIDTH, FIELDS_TOP = 44, 800, 281
SLOT = 'InGame/Hellscape/VaalMicrowave/VaalMicrowaveSlot'
BACKING = 'InGame/Hellscape/VaalMicrowave/HellscapeMicrowaveSkillTreeBacking'


def field(id, right, y, plate_height, text_height, socket_width, socket_height, overlap):
    """A plate with the modifier's text, and its socket on the side of the bench."""
    width, height = PLATE_WIDTH + socket_width - overlap, socket_height + 6
    plate_x, socket_x = (width - PLATE_WIDTH, 0) if right else (0, width - socket_width)
    text_x = width - 80 - TEXT_WIDTH if right else 80
    plate_y = (height - plate_height) // 2
    plate = plate_x, plate_y, PLATE_WIDTH, plate_height
    socket = socket_x, 3, socket_width, socket_height
    with block('BasicButton', id, 0, y, width, height, 'mouse_enabled = true;'):
        picture(f'{id}_plate', *plate, sprite(BACKING))
        picture(f'{id}_flash', *plate, HIDDEN, 'background_colour = argb( 70, 255, 170, 90 );')
        with block('Frame', f'{id}_text', text_x, (height - text_height) // 2, TEXT_WIDTH, text_height, NO_MOUSE):
            tier = 200
            label(f'{id}_name', 0, 0, TEXT_WIDTH - tier, NAME_HEIGHT, '', 28, NAME, 'MiddleLeft')
            label(f'{id}_tier', TEXT_WIDTH - tier, 0, tier, NAME_HEIGHT, '', 28, TIER, 'MiddleRight')
            for line in range(PLATE_LINES):
                label(f'{id}_line_{line}', 0, NAME_HEIGHT, TEXT_WIDTH, 45, '', 37, MAGIC, 'MiddleLeft', 'Normal')
            label(f'{id}_range', 0, text_height - RANGE_HEIGHT, TEXT_WIDTH, RANGE_HEIGHT, '', 25, MUTED, 'MiddleLeft', 'Normal')
            label(f'{id}_empty', 0, (text_height - 46) // 2, TEXT_WIDTH, 46, '', 37, MUTED, 'MiddleLeft', 'Normal')
        picture(f'{id}_dim', *plate, HIDDEN, 'background_colour = argb( 150, 0, 0, 0 );')
        outline(f'{id}_selected', *plate)
        picture(f'{id}_socket_empty', *socket, sprite(SLOT + 'Empty'))
        picture(f'{id}_socket_filled', *socket, HIDDEN, sprite(SLOT + 'FilledDefault'))
        picture(f'{id}_socket_lit', *socket, HIDDEN, sprite(SLOT + 'FilledHighlight'))
        picture(f'{id}_socket_glow', *socket, HIDDEN, sprite(SLOT + 'ConsolePulseGlow'))
        picture(f'{id}_lock', socket_x + (socket_width - 54) // 2, (height - 61) // 2, 54, 61, HIDDEN, sprite('InGame/Sanctum/LockIcon'))


def fields():
    """Two frames for items with up to three fields per side, two for four; the client shows one pair of them."""
    for name, id, side, step, shape, hidden in (('wide', 'wide', 3, 267, (222, 166, 225, 240, 77), []),
                                                ('narrow', 'field', 4, 200, (176, 132, 176, 188, 60), [HIDDEN])):
        width = PLATE_WIDTH + shape[2] - shape[4]
        for right in (False, True):
            x = WIDTH - EDGE - width if right else EDGE
            with block('Frame', f'fields_{name}_{"right" if right else "left"}', x, FIELDS_TOP, width, 3 * 267, 'mouse_enabled = true;', *hidden):
                for i in range(side):
                    field(f'{id}_{side * right + i}', right, i * step, *shape)


def bench():
    x, y = px(523), px(92)
    for stage in (1, 2, 3):
        picture(f'bench_{stage}', x, y, px(874), px(645), *([HIDDEN] if stage > 1 else []), sprite(f'InGame/CraftingWindow/Incursion/SacrificeBench_{stage}'))
    wd, h = px(220), px(392)
    with block('BasicButton', 'altar', x + px(332), y + px(38), wd, h, 'mouse_enabled = true;'):
        with block('Frame', 'altar_text', 0, h // 2 - 45, wd, 90, NO_MOUSE):
            label('altar_text_0', 0, 0, wd, 45, 'Place an item', 35, SAND, 'MiddleCentre', 'Normal')
            label('altar_text_1', 0, 45, wd, 45, 'here', 35, SAND, 'MiddleCentre', 'Normal')
        picture('altar_art', 13, 16, wd - 26, h - 32)
        picture('altar_over', 0, 0, wd, h, HIDDEN, 'background_colour = argb( 70, 255, 106, 31 );')
    picture('socket', x + px(399), y + px(459), px(80), px(78))
    with block('BasicButton', 'forge', x + px(318), y + px(551), px(254), px(78), 'mouse_enabled = true;'):
        label('forge_text', 0, 0, px(254), px(78), 'Forge', px(38), 'rgb( 109, 93, 69 )')


PANEL_TOP, PANEL_HEIGHT, PANEL_WIDTH = px(748), px(316), px(480)
HEADING = 52, 40


def panel(id, x, wd, inner, title):
    """The frame around a list; what is in it stays off the backing's ornament, which takes a tenth of each side."""
    opened = block('Frame', id, x, PANEL_TOP, wd, PANEL_HEIGHT, 'mouse_enabled = true;', sprite(BACKING))
    label(f'{id}_title', inner, HEADING[0], wd - 2 * inner, HEADING[1], title, px(26), GOLD, 'MiddleLeft')
    return opened


def bag():
    wd, h = 12 * CELL, 5 * CELL
    x, y = (PANEL_WIDTH - wd) // 2, 124
    with panel('bag_panel', px(40), PANEL_WIDTH, x, 'Your items'):
        with block('Frame', 'bag', x, y, wd, h, 'mouse_enabled = true;'):
            for row in range(5):
                for column in range(12):
                    picture(f'bag_cell_{column}_{row}', column * CELL, row * CELL, CELL, CELL, *CARD)
            # The client puts an item into each of these: moves it over its cells, sizes it and shows it.
            for i in range(60):
                with block('BasicButton', f'bag_item_{i}', 0, 0, CELL, CELL, 'mouse_enabled = true;', HIDDEN,
                           'background_colour = rgb( 14, 12, 18 );'):  # over the lines of the cells
                    picture(f'bag_item_{i}_art', 2, 2, CELL - 4, CELL - 4)
        # After the bag, so that it lies over the items that the client puts in there.
        picture('bag_shade', x, y, CELL, CELL, HIDDEN, 'background_colour = argb( 180, 0, 0, 0 );')


def currency():
    wd, inner = px(848), 127
    with panel('currency_panel', px(536), wd, inner, 'Currency'):
        card, height, gap = 92, 108, 7
        for i in range(10):
            id, x = f'currency_{i}', inner + i * (card + gap) + (18 if i == 9 else 0)
            with block('BasicButton', id, x, 98, card, height, 'mouse_enabled = true;', *CARD):
                picture(f'{id}_art', 5, 20, card - 10, height - 24)
                picture(f'{id}_dim', 1, 1, card - 2, height - 2, HIDDEN, 'background_colour = argb( 185, 0, 0, 0 );')
                label(f'{id}_count', 6, 2, card - 12, 28, '', 25, 'rgb( 255, 255, 255 )', 'MiddleLeft', 'Normal')
                outline(f'{id}_selected', 0, 0, card, height)
        width, row = wd - 2 * inner, 34
        with block('Frame', 'hint', inner, 214, width, HINT_ROWS * row, NO_MOUSE):
            for i in range(HINT_ROWS):
                label(f'hint_{i}', 0, i * row, width, row, '', 30, GOLD, 'MiddleLeft', 'Normal')
        label('spent', inner, 214 + HINT_ROWS * row, width, 32, '', 26, SAND, 'MiddleLeft', 'Normal')


def pool():
    inner = 70
    width, height = PANEL_WIDTH - 2 * inner, POOL_ROWS * POOL_ROW
    with panel('pool_panel', WIDTH - px(40) - PANEL_WIDTH, PANEL_WIDTH, inner, 'Possible modifiers'):
        with block('Frame', 'pool', inner, 98, width, height, 'mouse_enabled = true;'):
            for i in range(POOL_ROWS):
                with block('Frame', f'pool_{i}', 0, i * POOL_ROW, width - 18, POOL_ROW, NO_MOUSE):
                    label(f'pool_{i}_text', 0, 0, POOL_TEXT, POOL_ROW, '', 26, MAGIC, 'MiddleLeft', 'Normal')
                    label(f'pool_{i}_chance', POOL_TEXT, 0, width - 18 - POOL_TEXT, POOL_ROW, '', 26, TIER, 'MiddleRight', 'Normal')
            with block('Frame', 'pool_track', width - 10, 0, 10, height, NO_MOUSE, HIDDEN, 'background_colour = rgb( 18, 11, 7 );'):
                picture('pool_thumb', 0, 0, 10, 40, 'background_colour = rgb( 107, 74, 34 );')


w('// VAALFORGED crafting forge. Generated by tools/gen_ui.py: change that and run it again.')
w('<DEFINITIONS>')
with block('Frame', 'forge_window', 0, 0, WIDTH, HEIGHT, 'aspect_mode = scaley;', 'auto_size = false;', 'mouse_enabled = true;',
           'propagate_properties = false;', 'background_colour = argb( 255, 8, 4, 4 );'):
    with block('Frame', 'content', 0, 0, WIDTH, HEIGHT, f'background = "{ART}InGame/Incursion/IncursionPyramid", stretch;'):
        label('title', LEFT + px(300), px(8), NARROW - 2 * px(300), px(76), 'VAALFORGED', px(58), 'rgb( 233, 183, 101 )')
        button('stock_bench', LEFT + px(26), px(22), px(240), 'Crafting Bench')
        button('close', RIGHT - px(26) - px(140), px(22), px(140), 'Close')
        inner, y, wd, h = px(8), px(134), 410, 50
        with block('Frame', 'prefix_head', EDGE, y, inner + wd, h + 2, NO_MOUSE):
            label('prefixes', inner, 0, 160, h, 'Prefixes', px(32), GOLD, 'MiddleLeft')
            label('prefixes_used', inner + 160, 2, 250, h, '', px(21), SAND, 'MiddleLeft', 'Normal')
        with block('Frame', 'suffix_head', WIDTH - EDGE - inner - wd, y, inner + wd, h + 2, NO_MOUSE):
            label('suffixes', wd - 160, 0, 160, h, 'Suffixes', px(32), GOLD, 'MiddleRight')
            label('suffixes_used', wd - 160 - 250, 2, 250, h, '', px(21), SAND, 'MiddleRight', 'Normal')
        fields()
        bench()
        bag()
        currency()
        pool()

OUT.parent.mkdir(parents=True, exist_ok=True)
OUT.write_bytes(b'\xff\xfe' + ('\n'.join(out) + '\n').replace('\n', '\r\n').encode('utf-16-le'))
print(f'{OUT.name}: {OUT.stat().st_size} bytes')
