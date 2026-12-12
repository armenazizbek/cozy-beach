"""
Makes the Steam achievement icons in steam/achievements: <API_NAME>.png (earned) and <API_NAME>_locked.png, 256 x 256.

    python unity/Tools/Icon/make_achievement_icons.py            only the icons that are missing
    python unity/Tools/Icon/make_achievement_icons.py KITE CART  just these, made again

The look is the one the first 31 icons were made in: a Fluent 3D emoji (Microsoft, MIT, github.com/microsoft/fluentui-emoji,
the same set the game's own emoji come from) 160 px wide in the middle of a peach tile with a brown frame, over a soft shadow;
the locked icon has the emoji in grey on a grey tile. The two empty tiles are achievement_tile.png and
achievement_tile_locked.png next to this script.

To give a new achievement its icon, add a line to ICONS with its API name (as in STEAM.md), the emoji's Fluent folder name
(its CLDR short name, as on github.com/microsoft/fluentui-emoji/tree/main/assets) and its code points, then run the script.
The 3D pictures are downloaded once into a cache in the temp folder. Each one is checked against Fluent's own metadata, so
the wrong picture is never used. Needs Pillow and numpy.
"""
import json
import os
import re
import sys
import tempfile
import urllib.parse
import urllib.request

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, '..', '..', '..', 'steam', 'achievements'))
CACHE = os.path.join(tempfile.gettempdir(), 'fluent3d-cache')
RAW = 'https://raw.githubusercontent.com/microsoft/fluentui-emoji/main/'
UA = {'User-Agent': 'emoji-icon-tool'}

SIZE, EMOJI, AT = 256, 160, 48           # the tile, the emoji's width, its top-left corner
SHADOW_BLUR, SHADOW_DROP, SHADOW = 5, 3, 0.147   # a soft shadow a little below the emoji, darkening the tile by up to 15%
GREY, GREY_LIFT = 0.797, -0.4            # locked: the emoji's luminance (Rec. 709) at about 80%

# API name -> (Fluent folder, code points). The first 31 achievements' icons were made before this script, in the same look.
ICONS = {
    'JEWEL': ('Ring', '1f48d'),
    'RECYCLE': ('Recycling symbol', '267b'),
    'BOTTLES': ('Lotion bottle', '1f9f4'),
    'TOP_TIER': ('Toolbox', '1f9f0'),
    'KITE': ('Kite', '1fa81'),
    'PHOTO': ('Camera', '1f4f7'),
    'MONTH': ('Spiral calendar', '1f5d3'),
    'BOOK': ('Notebook with decorative cover', '1f4d4'),
    'CASTLE_GRAND': ('Triangular flag', '1f6a9'),
    'CASTLE_FIRM': ('Bucket', '1faa3'),
    'CASTLE_MOAT': ('Droplet', '1f4a7'),
    'CASTLE_TALL': ('Tokyo tower', '1f5fc'),
    'CASTLE_LEGEND': ('Sports medal', '1f3c5'),
    'CASTLE_WISHES': ('Thought balloon', '1f4ad'),
    'CASTLE_SUNDAY': ('Ribbon', '1f380'),
    'SKIM': ('Rock', '1faa8'),
    'SKIM_5': ('Star', '2b50'),
    'SKIM_10': ('Glowing star', '1f31f'),
    'SURF_RIDE': ('Call me hand', '1f919'),
    'SURF_LONG': ('Person surfing', '1f3c4'),
    'SURF_TUBE': ('Water wave', '1f30a'),
    'SURF_DUCK': ('Duck', '1f986'),
    'SURF_QUIVER': ('Trophy', '1f3c6'),
    'DARTS_BULL': ('Bullseye', '1f3af'),
    'DARTS_T20': ('Pushpin', '1f4cc'),
    'DARTS_TON': ('Hundred points', '1f4af'),
    'DARTS_150': ('High voltage', '26a1'),
    'ARCHERY': ('Bow and arrow', '1f3f9'),
    'DOG_LOST': ('Paw prints', '1f43e'),
    'CRAB_CATCHER': ('Crab', '1f980'),
    'CRAB_WIN': ('Chequered flag', '1f3c1'),
    'GULL_FRIENDS': ('Dove', '1f54a'),
    'CART': ('Auto rickshaw', '1f6fa'),
    'DOLPHINS': ('Dolphin', '1f42c'),
    'LAGOON': ('Beach with umbrella', '1f3d6'),
    'EMBER': ('Volcano', '1f30b'),
    'LIGHTHOUSE': ('Light bulb', '1f4a1'),
    'STARGAZER': ('Telescope', '1f52d'),
    'FISH_FIRST': ('Fishing pole', '1f3a3'),
    'FISH_25': ('Tropical fish', '1f420'),
    'FISH_ALL': ('Blowfish', '1f421'),
    'FISH_BIG': ('Fish', '1f41f'),
    'FISH_TEN': ('Chair', '1fa91'),
    'FISH_OLD_ONE': ('Crown', '1f451'),
    'GOLDFISH': ('Yellow heart', '1f49b'),
    'AQUARIUM_ALL': ('Octopus', '1f419'),
    'AQUARIUM_DECOR': ('Coral', '1fab8'),
    'DOOR_OPEN': ('Sun', '2600'),
    'HOARD': ('Pirate flag', '1f3f4 200d 2620'),
    'GILDED': ('Coin', '1fa99'),
}

_tree = None


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60).read()


def fluent_png(folder, cps):
    """The 256 x 256 3D picture of one emoji, from the cache or else from Fluent's repository."""
    global _tree
    path = os.path.join(CACHE, '%s.png' % cps.replace(' ', '-'))
    if os.path.exists(path):
        return Image.open(path).convert('RGBA')
    if _tree is None:
        tree = json.loads(get('https://api.github.com/repos/microsoft/fluentui-emoji/git/trees/main?recursive=1'))['tree']
        _tree = {}
        for e in tree:
            m = re.match(r'assets/([^/]+)/(?:Default/)?3D/[^/]+\.png$', e['path'])  # Default: the yellow skin tone
            if m:
                _tree.setdefault(m.group(1).lower(), (m.group(1), e['path']))
    hit = _tree.get(folder.lower())
    if not hit:
        sys.exit('No Fluent 3D emoji called "%s"' % folder)
    meta = json.loads(get(RAW + urllib.parse.quote('assets/%s/metadata.json' % hit[0])))
    have = [c for c in meta.get('unicode', '').lower().replace('-', ' ').split() if c != 'fe0f']
    if have != cps.split():
        sys.exit('Fluent\'s "%s" is %s, not %s' % (hit[0], ' '.join(have), cps))
    os.makedirs(CACHE, exist_ok=True)
    with open(path, 'wb') as fh:
        fh.write(get(RAW + urllib.parse.quote(hit[1])))
    return Image.open(path).convert('RGBA')


def compose(tile, emoji):
    """The emoji, 160 px wide, over its soft shadow in the middle of the tile."""
    layer = Image.new('RGBA', (SIZE, SIZE), (0, 0, 0, 0))
    layer.paste(emoji.resize((EMOJI, EMOJI), Image.LANCZOS), (AT, AT))
    shade = Image.new('L', (SIZE, SIZE), 0)
    shade.paste(layer.split()[3], (0, SHADOW_DROP))
    shade = np.asarray(shade.filter(ImageFilter.GaussianBlur(SHADOW_BLUR)), dtype=float) / 255
    base = np.asarray(tile.convert('RGB'), dtype=float) * (1 - SHADOW * shade[..., None])
    out = Image.fromarray(np.clip(np.round(base), 0, 255).astype(np.uint8)).convert('RGBA')
    out.alpha_composite(layer)
    return out


def greyed(emoji):
    a = np.asarray(emoji, dtype=float)
    lum = 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]
    g = np.clip(np.round(GREY * lum + GREY_LIFT), 0, 255)
    return Image.fromarray(np.dstack([g, g, g, a[..., 3]]).astype(np.uint8), 'RGBA')


def main():
    asked = [a.upper() for a in sys.argv[1:]]
    for a in asked:
        if a not in ICONS:
            sys.exit('%s is not in ICONS' % a)
    tile = Image.open(os.path.join(HERE, 'achievement_tile.png'))
    tile_locked = Image.open(os.path.join(HERE, 'achievement_tile_locked.png'))
    made = 0
    for api, (folder, cps) in ICONS.items():
        earned, locked = (os.path.join(OUT, api + s + '.png') for s in ('', '_locked'))
        if asked and api not in asked or not asked and os.path.exists(earned) and os.path.exists(locked):
            continue
        emoji = fluent_png(folder, cps)
        compose(tile, emoji).convert('RGB').save(earned, optimize=True)
        compose(tile_locked, greyed(emoji)).convert('RGB').save(locked, optimize=True)
        made += 1
        print('  %s  (%s)' % (api, folder))
    print('%d icons made in %s' % (made, OUT))


if __name__ == '__main__':
    main()
