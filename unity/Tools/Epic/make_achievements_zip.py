"""
Makes epic/achievements-import.zip, the file the Epic Developer Portal's Bulk Import takes
(your product > Epic Online Services > Achievements > Create achievement > Bulk Import).

    python unity/Tools/Epic/make_achievements_zip.py           make the zip and check everything
    python unity/Tools/Epic/make_achievements_zip.py --camel   the same, with camel case IDs (firstDig for FIRST_DIG)

Nothing is typed twice: the list of achievements and which are secret come from Achievements.cs, the names and
descriptions from the game's own translation files, and the icons are the ones made for Steam (steam/achievements).
It only reads those; the game and the Steam files are not changed.

What goes in the zip (Epic's format, all files at the top level, UTF-8, no empty lines):
    stats.csv                      header only: every achievement is unlocked by the game itself, none by a stat
    achievementDefinitions.csv     name,hidden,statThresholds
    achievementLocalizations.csv   one row for the default text (English, empty locale) and one per language
    <ID>.png, <ID>_locked.png      the earned and the not-yet-earned icon, 256 x 256

Languages: Epic has no Armenian, so Armenian players see the English text there. The game's Spanish goes in as both
es-ES and es-MX, and its Chinese as zh-Hans.

Secret achievements are marked hidden, and their not-yet-earned text is the game's own "Secret" and
"Keep exploring to find out."

XP is not part of the import. On Epic it is typed in for each achievement when it is linked to the store, and it
cannot be changed once the achievements are pushed to Stage. The planned values are in epic/achievements_xp.csv;
this script checks them against Epic's rules (1,000 in total, each a multiple of 5 from 5 to 200) so the list can
be trusted when typing it in.

IDs: by default they are the same as on Steam (FIRST_DIG), so the game unlocks both stores with one name. Epic's
bulk import page says names "must be in camel case" while its portal only forbids the % sign; if the import refuses
the Steam names, run with --camel and unlock on Epic with the same conversion (camel() below).

Importing replaces every achievement definition already in that deployment. Players' progress is not touched.
"""
import csv
import io
import json
import os
import re
import struct
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
SOURCE = os.path.join(ROOT, 'unity', 'Assets', 'Scripts', 'Core', 'Achievements.cs')
LANGS = os.path.join(ROOT, 'unity', 'Assets', 'Resources', 'Localization')
ICONS = os.path.join(ROOT, 'steam', 'achievements')
XP_FILE = os.path.join(ROOT, 'epic', 'achievements_xp.csv')
OUT = os.path.join(ROOT, 'epic', 'achievements-import.zip')

# the game's language file -> Epic's locale tags ('' is the default row, shown where no translation exists)
LOCALES = [
    ('en', ['']),
    ('de', ['de']),
    ('es', ['es-ES', 'es-MX']),
    ('fr', ['fr']),
    ('ja', ['ja']),
    ('ko', ['ko']),
    ('pt-BR', ['pt-BR']),
    ('ru', ['ru']),
    ('zh-CN', ['zh-Hans']),
]
NOT_ON_EPIC = ['hy']  # languages the game has and Epic's achievement import does not

XP_TOTAL, XP_STEP, XP_MIN, XP_MAX = 1000, 5, 5, 200
ICON_SIZE, ICON_MAX_BYTES = 256, 256 * 1024
BAD_IN_FILE_NAME = set('\\{^}%`]>[~<#|&$@=;:+,? ')


def achievements():
    """(id, secret) for every achievement, in the game's order."""
    with open(SOURCE, encoding='utf-8') as fh:
        text = fh.read()
    out = []
    for block in re.findall(r'new AchievementDef\s*\{(.*?)\}', text, re.S):
        m = re.search(r'\bid\s*=\s*"([^"]+)"', block)
        if not m:
            sys.exit('An achievement in Achievements.cs has no id:\n' + block.strip())
        out.append((m.group(1), re.search(r'\bsecret\s*=\s*true\b', block) is not None))
    return out


def camel(api):
    """FIRST_DIG -> firstDig, FINDS_10 -> finds10"""
    parts = api.lower().split('_')
    return parts[0] + ''.join(p.capitalize() for p in parts[1:])


def png_size(path):
    with open(path, 'rb') as fh:
        head = fh.read(24)
    if head[:8] != b'\x89PNG\r\n\x1a\n':
        return None
    return struct.unpack('>II', head[16:24])


def as_csv(rows):
    """Standard CSV (a value with a comma or a quote is put in quotes), no empty line at the end."""
    buf = io.StringIO()
    csv.writer(buf, lineterminator='\n').writerows(rows)
    return buf.getvalue().rstrip('\n').encode('utf-8')


def read_xp(ids):
    problems, xp = [], {}
    with open(XP_FILE, encoding='utf-8', newline='') as fh:
        for row in csv.DictReader(fh):
            if row['id'] in xp:
                problems.append('%s is listed twice' % row['id'])
            xp[row['id']] = int(row['xp'])
    for i in ids:
        if i not in xp:
            problems.append('%s has no XP' % i)
    for i, v in xp.items():
        if i not in ids:
            problems.append('%s is not an achievement in the game' % i)
        if v % XP_STEP or not XP_MIN <= v <= XP_MAX:
            problems.append('%s: %d XP is not a multiple of %d from %d to %d' % (i, v, XP_STEP, XP_MIN, XP_MAX))
    total = sum(v for i, v in xp.items() if i in ids)
    if total != XP_TOTAL:
        problems.append('the XP adds up to %d, Epic wants exactly %d' % (total, XP_TOTAL))
    return xp, problems


def main():
    use_camel = '--camel' in sys.argv[1:]
    name_of = camel if use_camel else (lambda api: api)
    achs = achievements()
    ids = [a for a, _ in achs]
    problems = []
    if len(set(ids)) != len(ids):
        problems.append('an achievement id is used twice in Achievements.cs')
    if len(set(name_of(a) for a in ids)) != len(ids):
        problems.append('two achievements get the same Epic name')

    texts = {}
    for lang, _ in LOCALES:
        with open(os.path.join(LANGS, lang + '.json'), encoding='utf-8') as fh:
            texts[lang] = json.load(fh)

    def text(lang, key):
        v = (texts[lang].get(key) or '').strip()
        if not v:
            problems.append('%s.json has no text for %s' % (lang, key))
        if '\n' in v or '\r' in v:
            problems.append('%s.json: %s has a line break' % (lang, key))
        return v

    definitions = [['name', 'hidden', 'statThresholds']]
    localizations = [['name', 'locale', 'lockedTitle', 'lockedDescription', 'unlockedTitle', 'unlockedDescription',
                      'flavorText', 'lockedIcon', 'unlockedIcon']]
    icons = []
    for api, secret in achs:
        earned, locked = api + '.png', api + '_locked.png'
        for f in (earned, locked):
            path = os.path.join(ICONS, f)
            if BAD_IN_FILE_NAME & set(f):
                problems.append('%s: Epic does not take this file name' % f)
            if not os.path.exists(path):
                problems.append('%s is missing in steam/achievements' % f)
                continue
            if png_size(path) != (ICON_SIZE, ICON_SIZE):
                problems.append('%s is not a %d x %d PNG' % (f, ICON_SIZE, ICON_SIZE))
            if os.path.getsize(path) > ICON_MAX_BYTES:
                problems.append('%s is over %d KB' % (f, ICON_MAX_BYTES // 1024))
            icons.append((f, path))
        definitions.append([name_of(api), 'TRUE' if secret else 'FALSE', ''])
        for lang, tags in LOCALES:
            title, desc = text(lang, 'ach.%s.name' % api), text(lang, 'ach.%s.desc' % api)
            locked_title = text(lang, 'ach.secret') if secret else title
            locked_desc = text(lang, 'ach.secret_desc') if secret else desc
            for tag in tags:
                localizations.append([name_of(api), tag, locked_title, locked_desc, title, desc, '', locked, earned])

    xp, xp_problems = read_xp(ids)
    problems += xp_problems

    if problems:
        print('Not made, %d thing(s) to fix:' % len(problems))
        for p in problems:
            print('  - ' + p)
        sys.exit(1)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with zipfile.ZipFile(OUT, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('stats.csv', as_csv([['name', 'aggregationType']]))
        z.writestr('achievementDefinitions.csv', as_csv(definitions))
        z.writestr('achievementLocalizations.csv', as_csv(localizations))
        for f, path in icons:
            z.write(path, f)

    tiers = {'bronze (under 50)': 0, 'silver (50 to 95)': 0, 'gold (100 and up)': 0}
    for a in ids:
        tiers['bronze (under 50)' if xp[a] < 50 else 'silver (50 to 95)' if xp[a] < 100 else 'gold (100 and up)'] += 1
    langs = sum(len(t) for _, t in LOCALES)
    print('%d achievements (%d secret), %d language rows each, %d icons' % (len(ids), sum(s for _, s in achs), langs, len(icons)))
    print('IDs: %s' % ('camel case, e.g. %s' % camel(ids[0]) if use_camel else 'the same as on Steam, e.g. %s' % ids[0]))
    print('XP: %d in total; %s' % (XP_TOTAL, ', '.join('%d %s' % (n, t) for t, n in tiers.items())))
    print('Not on Epic: %s (those players see English)' % ', '.join(NOT_ON_EPIC))
    print('Made %s (%d KB)' % (OUT, os.path.getsize(OUT) // 1024))


if __name__ == '__main__':
    main()
