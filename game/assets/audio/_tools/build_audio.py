#!/usr/bin/env python3
"""Builds game/assets/audio from the local CC0 downloads in game/assets/third_party.

Reads only CC0 sources, trims / layers / pitches / synthesises, normalises loudness per category, encodes
OGG Vorbis and writes the data tables the game loads:

  sfx.json        semantic id -> variant files, mix and voice-pool settings
  ambience.json   sound beds, weather layers, random spot sounds, positional emitters
  music.json      moods -> tracks, layers, gaps; stingers
  analysis.json   per output file: duration, peak, loudness, sources, processing (input of the audio report)

Needs numpy, scipy and soundfile (libsndfile with Vorbis), e.g.
  python3 -m venv /tmp/av && /tmp/av/bin/pip install numpy scipy soundfile
  /tmp/av/bin/python game/assets/audio/_tools/build_audio.py [--only sfx|ambience|music|stingers]

The tables are generated: change the manifest below, not the JSON, or the next build overwrites the edit.
Nothing here was auditioned by ear; choices rest on names, durations and level measurements.
"""
import json, os, shutil, sys, math
import numpy as np
import dsp
from dsp import *

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.dirname(HERE)
TP = os.path.join(os.path.dirname(OUT), 'third_party')
ONLY = sys.argv[sys.argv.index('--only') + 1] if '--only' in sys.argv else None

OGA = 'opengameart/'
PACKS = {  # alias -> (folder under third_party, file-name prefix, licence/source file, credit)
    'kr': ('kenney/rpg-audio/Audio', '', 'kenney/rpg-audio/License.txt', 'Kenney RPG Audio'),
    'ki': ('kenney/impact-sounds/Audio', '', 'kenney/impact-sounds/License.txt', 'Kenney Impact Sounds'),
    'kui': ('kenney/interface-sounds/Audio', '', 'kenney/interface-sounds/License.txt', 'Kenney Interface Sounds'),
    'kua': ('kenney/ui-audio/Audio', '', 'kenney/ui-audio/License.txt', 'Kenney UI Audio'),
    'kc': ('kenney/casino-audio/Audio', '', 'kenney/casino-audio/License.txt', 'Kenney Casino Audio'),
    'r80': (OGA + 'sfx/80-cc0-rpg-sfx', '', None, '80 CC0 RPG SFX, rubberduck'),
    'r100': (OGA + 'sfx/100-cc0-sfx', '', None, '100 CC0 SFX, rubberduck'),
    'r100b': (OGA + 'sfx/100-cc0-sfx-2', 'sfx100v2_', None, '100 CC0 SFX #2, rubberduck'),
    'rmw': (OGA + 'sfx/100-cc0-metal-and-wood-sfx', '', None, '100 CC0 metal and wood SFX, rubberduck'),
    'rloop': (OGA + 'sfx/30-cc0-sfx-loops', '', None, '30 CC0 SFX loops, rubberduck'),
    'rpg': (OGA + 'sfx/rpg-sound-pack/RPG Sound Pack', '', OGA + 'sfx/rpg-sound-pack/SOURCE.txt', 'RPG Sound Pack, artisticdude'),
    'sword': (OGA + 'sfx/20-sword-sound-effects-attacks-and-clashes/sword - StarNinjas', 'sword.', OGA + 'sfx/20-sword-sound-effects-attacks-and-clashes/SOURCE.txt', '20 Sword Sound Effects, StarNinjas'),
    'clash': (OGA + 'sfx/20-sword-sound-effects-attacks-and-clashes', 'sword_clash.', None, '20 Sword Sound Effects, StarNinjas'),
    'swish': (OGA + 'sfx/swishes-sound-pack/swishes', 'swish-', OGA + 'sfx/swishes-sound-pack/SOURCE.txt', 'Swishes Sound Pack, artisticdude'),
    'magic': (OGA + 'sfx/magic-spell-sfx', 'magical_', None, 'Magic Spell SFX, JaggedStone'),
    'mon': (OGA + 'sfx/monster-sound-pack-volume-1/Monster-Sounds-Volume-2', 'monster-', OGA + 'sfx/monster-sound-pack-volume-1/SOURCE.txt', 'Monster Sound Pack Volume 1, Ogrebane'),
    'growl': (OGA + 'sfx/16-monster-growls', 'monster.', None, '16 Monster Growls, StarNinjas'),
    'fant': (OGA + 'sfx/fantozzis-footsteps-grasssand-stone/Fantozzi-footsteps/ogg', 'Fantozzi-', OGA + 'sfx/fantozzis-footsteps-grasssand-stone/SOURCE.txt', "Fantozzi's Footsteps, Fantozzi"),
    'steps': (OGA + 'sfx/different-steps-on-wood-stone-leaves-gravel-and-mud', '', None, 'Different steps on wood, stone, leaves, gravel and mud, TinyWorlds'),
    'door': (OGA + 'sfx/door-open-door-close-set/qubodup-DoorSet/ogg', 'qubodup-', OGA + 'sfx/door-open-door-close-set/SOURCE.txt', 'Door Open / Door Close Set, qubodup'),
    'dice': (OGA + 'sfx/2-dice-roll-29-throws', 'dice-', None, '2 dice roll, 29 throws, RPG'),
    'chest': (OGA + 'sfx/open-chest-sfx', '', None, 'Open Chest SFX, Oiboo'),
    'page': (OGA + 'sfx/10-book-page-flips', 'book_flip.', None, '10 Book Page Flips, StarNinjas'),
    'bottle': (OGA + 'sfx/liquid-bottle-drink-set/qubodup-bottle-and-drink-sounds', '', OGA + 'sfx/liquid-bottle-drink-set/SOURCE.txt', 'Liquid, bottle, drink set, qubodup'),
    'amb': (OGA + 'ambience', '', None, ''),
    'mus': (OGA + 'music', '', None, ''),
}
USED_PACKS = {}   # licence file -> credit
_cache = {}

def resolve(ref):
    alias, name = ref.split(':', 1)
    folder, prefix, lic, credit = PACKS[alias]
    d = os.path.join(TP, folder, os.path.dirname(name)); stem = (prefix + os.path.basename(name)).lower()
    for f in sorted(os.listdir(d)):
        s, e = os.path.splitext(f)
        if e.lower() in ('.ogg', '.wav', '.mp3') and (s.lower() == stem or s.lower() == os.path.basename(name).lower()):
            p = os.path.join(d, f)
            if lic is None:   # OpenGameArt: SOURCE.txt sits in the pack folder (first two levels under opengameart/)
                parts = os.path.relpath(p, TP).split(os.sep); lic = '/'.join(parts[:3]) + '/SOURCE.txt'
                if not credit:
                    credit = open(os.path.join(TP, lic)).read().split('\n')[0].replace('Title: ', '') + ', ' + \
                             [l for l in open(os.path.join(TP, lic)).read().split('\n') if l.startswith('Author')][0].split(': ', 1)[1]
            USED_PACKS[lic] = credit
            return p
    raise FileNotFoundError(ref)

def S(ref, mono_=True, raw=False):
    """Load a third-party file (trimmed unless raw) and record it as a source."""
    p = resolve(ref)
    rel = os.path.relpath(p, TP)
    if rel not in dsp.SOURCES: dsp.SOURCES.append(rel)
    key = (p, mono_)
    if key not in _cache: _cache[key] = read(p, mono_)
    x = _cache[key]
    return x.copy() if raw else trim(x)

# ------------------------------------------------------------------ output bookkeeping
CATS = {   # category -> (loudness measure, target dB, peak ceiling dBFS, vorbis quality)
    'sfx':     ('wrms', -18.0, -2.0, 0.5),
    'step':    ('wrms', -23.0, -5.0, 0.5),
    'ui':      ('wrms', -22.0, -5.0, 0.5),
    'spot':    ('wrms', -22.0, -4.0, 0.5),
    'bed':     ('lufs', -24.0, -3.0, 0.35),
    'emitter': ('lufs', -22.0, -3.0, 0.35),
    'music':   ('lufs', -17.0, -1.5, 0.4),
    'stinger': ('lufs', -16.0, -2.0, 0.5),
}
ANALYSIS = {}   # relative output path -> info
SYNTH_IDS = {}  # output path -> True when no third-party sample is involved

def emit(rel, cat, fn, loop=False):
    """Evaluate recipe `fn`, normalise for `cat`, encode, verify and record. Returns rel."""
    if rel in ANALYSIS: return rel
    dsp.LOG.clear(); dsp.SOURCES.clear()
    x = fn()
    if cat in ('sfx', 'step', 'ui', 'spot', 'emitter'): x = mono(x)
    if loop: x = loopify(x)
    x = x - np.mean(x, axis=0)
    measure, target, ceil, q = CATS[cat]
    cur = lufs(x) if measure == 'lufs' else wrms_db(x)
    if cur is None: cur = wrms_db(x)
    g = target - cur
    x = x * db2lin(g)
    over = lin2db(peak(x)) - ceil
    if over > 0:
        # up to `room` dB of transient is shaved by the look-ahead limiter; anything beyond that lowers the whole clip
        room = 9.0 if cat in ('music', 'bed', 'emitter', 'stinger') else 6.0
        if over > room: x = x * db2lin(room - over); note('peak-limited gain')
        x = limiter(x, ceil, 0.005 if room > 6 else 0.003)
    path = os.path.join(OUT, rel)
    for attempt in range(4):
        write_ogg(path, x, q)
        y = read(path, mono=(x.ndim == 1))
        pk = lin2db(peak(y))
        if pk <= -0.5: break
        x = x * db2lin(-0.5 - pk - 0.3)   # Vorbis overshoot: back off and re-encode
    l = lufs(y)
    ANALYSIS[rel] = {
        'category': cat, 'duration': round(len(y) / SR, 3), 'peakDb': round(pk, 2),
        'loudness': round(l if (measure == 'lufs' and l is not None) else wrms_db(y), 2),
        'loudnessUnit': 'LUFS' if (measure == 'lufs' and l is not None) else 'dB RMS (loudest 200 ms)',
        'channels': 1 if y.ndim == 1 else 2, 'bytes': os.path.getsize(path), 'loop': loop,
        'sources': list(dsp.SOURCES), 'process': ', '.join(dsp.LOG) if dsp.LOG else 'trim, normalise',
        'synthesised': len(dsp.SOURCES) == 0,
    }
    return rel

SFX = {}
def add(id_, recipes, cat='sfx', vol=0.0, prio=50, maxi=3, cool=40, bus='SFX', jitter=None, rng_m=None, note_=None):
    """recipes: list of callables or 'alias:name' refs (plain trimmed sample)."""
    if ONLY not in (None, 'sfx'):
        return
    group = id_.split('.')[0]
    folder = 'ui' if group == 'ui' else 'sfx/' + group
    stem = id_[len(group) + 1:].replace('.', '_') if '.' in id_ else id_
    files = []
    for i, r in enumerate(recipes):
        fn = (lambda ref=r: S(ref)) if isinstance(r, str) else r
        files.append(emit('%s/%s_%d.ogg' % (folder, stem, i + 1), cat, fn))
    e = {'files': files, 'volumeDb': vol, 'priority': prio, 'maxInstances': maxi, 'cooldownMs': cool, 'bus': bus}
    if jitter is not None: e['pitchJitter'] = jitter
    if rng_m is not None: e['rangeM'] = rng_m
    if note_: e['note'] = note_
    SFX[id_] = e

def alias(id_, like, vol=None, pitch_=None, **kw):
    e = {'like': like}
    if vol is not None: e['volumeDb'] = vol
    if pitch_ is not None: e['pitch'] = pitch_
    e.update(kw); SFX[id_] = e

def refs(alias_, names): return ['%s:%s' % (alias_, n) for n in names]
def P(ref, r=1.0, g=0.0): return gain(pitch(S(ref), r), g)

# =================================================================== SFX manifest
def build_sfx():
    # ---------------- footsteps: surface x gait
    add('footstep.stone', refs('fant', ['StoneL1', 'StoneR1', 'StoneL2', 'StoneR2', 'StoneL3', 'StoneR3']) + ['steps:stone01'], 'step', -5, 20, 4, 60)
    add('footstep.wood', refs('ki', ['footstep_wood_00%d' % i for i in range(5)]) + refs('r100b', ['footstep_wood_01', 'footstep_wood_03', 'footstep_wood_04']), 'step', -5, 20, 4, 60)
    add('footstep.grass', refs('ki', ['footstep_grass_00%d' % i for i in range(5)]), 'step', -6, 20, 4, 60)
    add('footstep.dirt', refs('kr', ['footstep0%d' % i for i in range(6)]), 'step', -7, 20, 4, 60,
        note_='Kenney RPG footsteps; surface not stated by the pack, assumed packed earth')
    add('footstep.mud', [lambda: S('steps:mud02')] + [lambda n=n: lp(P('r100b:footstep_wet_0%d' % n, 0.85), 3500) for n in (1, 2, 3)], 'step', -5, 20, 4, 60)
    add('footstep.water', [lambda n=n, s=s: mix(S('r100b:footstep_wet_0%d' % n), (cut(S('r100:splash_0%d' % s), 0, 0.35, 0.2), 0.02, -6)) for n, s in ((1, 1), (2, 2), (3, 1))], 'step', -5, 20, 4, 60)
    add('footstep.snow', refs('ki', ['footstep_snow_00%d' % i for i in range(5)]), 'step', -6, 20, 4, 60)
    add('footstep.sand', refs('fant', ['SandL1', 'SandR1', 'SandL2', 'SandR2', 'SandL3', 'SandR3']), 'step', -6, 20, 4, 60)
    add('footstep.gravel', [lambda: S('steps:gravel')] + [lambda n=n: mix(hp(S('kr:footstep0%d' % n), 400), (P('r100b:stones_0%d' % (n - 5), 1.3), 0.0, -14)) for n in (6, 7, 8)], 'step', -5, 20, 4, 60)
    add('footstep.leaves', [lambda: S('steps:leaves01'), lambda: S('steps:leaves02')] + [lambda n=n: hp(P('ki:footstep_grass_00%d' % n, 1.25), 700) for n in (1, 3)], 'step', -5, 20, 4, 60)
    add('footstep.carpet', refs('ki', ['footstep_carpet_00%d' % i for i in range(5)]), 'step', -8, 20, 4, 60)
    for s in ('stone', 'wood', 'grass', 'dirt', 'mud', 'water', 'snow', 'sand', 'gravel', 'leaves', 'carpet'):
        base = SFX['footstep.' + s]['volumeDb'] if ONLY in (None, 'sfx') else 0
        alias('footstep.%s.walk' % s, 'footstep.' + s)
        alias('footstep.%s.run' % s, 'footstep.' + s, vol=base + 3, pitch_=1.07)
        alias('footstep.%s.sneak' % s, 'footstep.' + s, vol=base - 8, pitch_=0.93)
    alias('footstep', 'footstep.stone')

    # ---------------- melee
    add('melee.swing.blade', refs('sword', ['1', '3', '4', '6', '7']) + refs('rpg', ['battle/swing', 'battle/swing2']), vol=-4, prio=55)
    add('melee.swing.blunt', [lambda n=n: P('swish:%d' % n, 0.68) for n in (1, 3, 7, 9)], vol=-4, prio=55)
    add('melee.swing.pierce', [lambda n=n: P('swish:%d' % n, 1.18) for n in (10, 11, 12, 13)], vol=-6, prio=55)
    add('melee.swing.unarmed', [lambda n=n, c=c: mix(P('swish:%d' % n, 0.9, -4), (S('kr:cloth%d' % c), 0.0, -8)) for n, c in ((2, 2), (4, 3), (5, 2))], vol=-8, prio=50)
    add('melee.miss', [lambda: S('swish:6'), lambda: S('swish:8'), lambda: S('r100b:air_03'), lambda: P('swish:9', 1.1)], vol=-5, prio=50)
    alias('melee.swing', 'melee.swing.blade')

    weapon_layer = {
        'blade': [lambda: S('r80:blade_01'), lambda: S('r80:blade_02'), lambda: S('kr:knifeSlice')],
        'blunt': [lambda: S('ki:impactPunch_heavy_000'), lambda: S('ki:impactPunch_heavy_002'), lambda: S('r100:hit_03')],
        'pierce': [lambda: S('kr:knifeSlice2'), lambda: P('r80:blade_03', 1.2), lambda: S('kr:chop')],
        'unarmed': [lambda: S('ki:impactPunch_medium_000'), lambda: S('ki:impactPunch_medium_002'), lambda: S('ki:impactPunch_medium_004')],
    }
    armour_layer = {
        'flesh': [lambda: S('ki:impactSoft_heavy_000'), lambda: S('ki:impactSoft_heavy_002'), lambda: S('ki:impactSoft_heavy_004')],
        'leather': [lambda: S('kr:dropLeather'), lambda: S('ki:impactSoft_medium_001'), lambda: S('rpg:inventory/cloth-heavy')],
        'metal': [lambda: S('ki:impactMetal_heavy_000'), lambda: S('ki:impactPlate_heavy_001'), lambda: S('ki:impactMetal_medium_002')],
        'bone': [lambda: P('rmw:wood_cracking_04', 1.3), lambda: P('ki:impactWood_light_001', 1.5), lambda: P('r80:item_wood_03', 1.4)],
    }
    for w, wl in weapon_layer.items():
        for a, al in armour_layer.items():
            wg = -3 if a == 'metal' else 0            # metal armour dominates the hit
            ag = 0 if a == 'metal' else -2
            rec = [lambda i=i, wl=wl, al=al, wg=wg, ag=ag: mix((wl[i](), 0.0, wg), (al[i](), 0.008, ag)) for i in range(3)]
            if w == 'blade' and a == 'metal':
                rec = [lambda n=n: mix(S('clash:%d' % n), (S('ki:impactMetal_medium_00%d' % (n % 5)), 0.0, -8)) for n in (1, 2, 3, 5)]
            add('melee.hit.%s.%s' % (w, a), rec, prio=70)
        alias('melee.hit.%s' % w, 'melee.hit.%s.flesh' % w)
    alias('melee.hit', 'melee.hit.blade.flesh')
    add('melee.parry', refs('clash', ['4', '6', '7', '8', '9', '10']), vol=-2, prio=65)
    add('melee.crit', [lambda n=n: mix(S('ki:impactPunch_heavy_00%d' % n), (S('r80:blade_0%d' % ((n + 1) // 2 + 1)), 0.0, -2), (thump(110, 38, 0.35, 0.1), 0.0, -3)) for n in (1, 3)], vol=2, prio=80,
        note_='extra low-end layer (synthesised thump) to play on top of the normal hit for critical hits')
    add('shield.block', [lambda n=n: mix(S('ki:impactPlank_medium_00%d' % n), (S('ki:impactMetal_medium_00%d' % n), 0.0, -9)) for n in (0, 1, 3)] +
        [lambda: mix(S('ki:impactPlate_heavy_003'), (S('clash:5'), 0.0, -8))], prio=70)
    add('weapon.draw', refs('rpg', ['battle/sword-unsheathe', 'battle/sword-unsheathe2', 'battle/sword-unsheathe3', 'battle/sword-unsheathe5']), vol=-5, prio=45)
    add('weapon.sheathe', refs('kr', ['drawKnife1', 'drawKnife2', 'drawKnife3']), vol=-6, prio=45)

    # ---------------- ranged: no CC0 bow sample found, so string twang is synthesised and layered with swishes
    def twang(f, seed, heavy=False):
        g = rng(seed); dur = 0.42 if not heavy else 0.3
        t = tgrid(dur); glide = f * (1 + 0.10 * np.exp(-t / 0.012))
        ph = 2 * math.pi * np.cumsum(glide) / SR; s = np.zeros(len(t))
        for h in range(1, 11):
            s += np.sin(ph * h + g.uniform(0, 6.28)) / h ** 1.1 * np.exp(-t * (9 + 5.5 * h if not heavy else 16 + 8 * h))
        sw = noise_band(0.09, 900, 6500, seed, 0.004, 0.07)
        note('synthesised string twang')
        return mix((s, 0.0, 0.0), (sw, 0.0, -10))
    add('bow.release', [lambda i=i, f=f: mix(twang(f, i), (P('swish:%d' % (11 + i), 1.25), 0.01, -10), (S('ki:impactWood_light_00%d' % i), 0.0, -16)) for i, f in ((0, 138), (1, 152), (2, 127))], vol=-3, prio=65,
        note_='synthesised string + CC0 swish and wood tick (no CC0 bow recording available)')
    add('crossbow.release', [lambda i=i, f=f: mix(twang(f, 10 + i, True), (S('kr:metalLatch'), 0.0, -6), (S('ki:impactWood_medium_00%d' % i), 0.004, -8), (P('swish:1%d' % i, 1.1), 0.01, -8)) for i, f in ((0, 96), (1, 104))], vol=-2, prio=65,
        note_='synthesised string + CC0 latch, wood and swish layers')
    def whizz(seed):
        dur = 0.28; n = noise(dur, seed); t = tgrid(dur)
        lo = bp(n, 2500, 7000) * np.clip(1 - t / dur, 0, 1); hi = bp(n, 1200, 3500) * np.clip(t / dur, 0, 1)
        note('synthesised whizz'); return (lo + hi) * env(dur, 0.05, 0.12)
    add('arrow.fly', [lambda: mix(whizz(1), (P('swish:13', 1.45), 0.05, -6)), lambda: mix(whizz(2), (P('swish:12', 1.5), 0.04, -6))], vol=-10, prio=40)
    arrow_t = {
        'flesh': [lambda: S('ki:impactSoft_medium_000'), lambda: S('ki:impactSoft_medium_003')],
        'leather': [lambda: S('kr:dropLeather'), lambda: S('ki:impactSoft_medium_002')],
        'metal': [lambda: S('ki:impactMetal_light_000'), lambda: S('ki:impactPlate_light_002')],
        'bone': [lambda: P('rmw:wood_cracking_02', 1.4), lambda: P('ki:impactWood_light_003', 1.6)],
        'wood': [lambda: S('ki:impactWood_medium_002'), lambda: S('ki:impactPlank_medium_002')],
        'stone': [lambda: P('r80:item_stone_02', 1.2), lambda: P('ki:impactGeneric_light_001', 1.1)],
    }
    for a, tl in arrow_t.items():
        add('arrow.impact.' + a, [lambda i=i, tl=tl: mix((P('swish:13', 1.3), 0.0, -8), (P('ki:impactWood_light_00%d' % (i * 2), 1.25), 0.03, -7), (tl[i](), 0.032, 0)) for i in range(2)], vol=-2, prio=65,
            note_='layered from a swish, a wooden shaft tick and a target impact')
    alias('arrow.impact', 'arrow.impact.flesh')
    alias('thrown.release', 'melee.swing.pierce')

    # ---------------- spells: family x cast/release/impact
    A1 = lambda: S('r100b:air_01'); A2 = lambda: S('r100b:air_02'); A3 = lambda: S('r100b:air_03')
    M = lambda n: S('magic:%s' % {1: '1_0', 6: '6_0', 7: '7_0'}.get(n, str(n)))
    def zap(dur, seed):
        g = rng(seed); n = noise(dur, seed); t = tgrid(dur)
        gate = (np.sin(2 * math.pi * 110 * t) > 0.2) * (np.interp(t, np.linspace(0, dur, int(dur * 40) + 2), g.uniform(0, 1, int(dur * 40) + 2)) > 0.35)
        note('synthesised electric crackle'); return dsp._q(bp(n * gate, 900, 6000), 5000, 'low')
    def spell(fam, cast, release, impact, vol=0):
        add('spell.%s.cast' % fam, cast, vol=vol - 5, prio=60)
        add('spell.%s.release' % fam, release, vol=vol - 2, prio=68)
        add('spell.%s.impact' % fam, impact, vol=vol, prio=72)
    spell('fire',
          [lambda: S('r80:spell_fire_03'), lambda: S('r80:spell_fire_04')],
          [lambda: mix(S('r80:spell_fire_06'), (A3(), 0.0, -6)), lambda: mix(S('r80:spell_fire_05'), (P('r100b:air_03', 0.8), 0.0, -6))],
          [lambda: mix(S('r100:explosion'), (S('r80:spell_fire_07'), 0.02, -4), (thump(100, 35, 0.45, 0.12), 0.0, -4)),
           lambda: mix(P('r100:explosion', 0.8), (S('r80:spell_fire_01'), 0.02, -4), (thump(85, 32, 0.5, 0.14), 0.0, -4))])
    ice = [note_hz(n) for n in ('E6', 'B6', 'F#7', 'G#6', 'C#7')]
    spell('frost',
          [lambda: mix(reverb(shimmer(ice, 1.1, True, 3), 1.2, 0.35, seed=3), (hp(A2(), 1500), 0.0, -8))],
          [lambda: mix(P('r100b:air_03', 1.3), (P('r100b:glass_04', 1.2), 0.03, -8)), lambda: mix(P('r100b:air_03', 1.45), (P('r100:glass_02', 1.3), 0.03, -9))],
          [lambda: mix(S('r100:glass_01'), (P('r100b:glass_01', 0.8), 0.01, -4), (P('rmw:wood_cracking_03', 1.8), 0.05, -6)),
           lambda: mix(S('r100:glass_02'), (P('r100b:glass_06', 0.85), 0.01, -4), (P('rmw:wood_cracking_01', 1.9), 0.06, -6))])
    holy = [note_hz(n) for n in ('D5', 'A5', 'D6', 'F#6', 'A6')]
    spell('radiant',
          [lambda: mix(reverb(shimmer(holy, 1.4, True, 5), 1.8, 0.4, seed=5), (M(2), 0.0, -8))],
          [lambda: mix(P('r100:bell_02', 1.5), (A3(), 0.0, -5)), lambda: mix(P('r100:bell_02', 1.8), (P('r100b:air_03', 1.2), 0.0, -5))],
          [lambda: mix(reverb(P('r100:bell_03', 1.25), 1.6, 0.3, seed=6), (shimmer(holy, 0.9, False, 6), 0.0, -8), (thump(120, 50, 0.3, 0.08), 0.0, -6)),
           lambda: mix(reverb(P('r100:bell_01', 1.4), 1.6, 0.3, seed=7), (shimmer(holy[1:], 0.9, False, 7), 0.0, -8), (thump(120, 50, 0.3, 0.08), 0.0, -6))])
    spell('necrotic',
          [lambda: mix(rev(P('rpg:NPC/shade/shade8', 0.6)), (lp(tone(55, 1.6) * env(1.6, 1.0, 0.4), 200), 0.0, -8)),
           lambda: rev(P('rpg:NPC/shade/shade9', 0.62))],
          [lambda: mix(P('rpg:NPC/shade/shade12', 0.7), (P('r100b:air_02', 0.7), 0.0, -6)), lambda: mix(P('rpg:NPC/shade/shade13', 0.7), (P('r100b:air_02', 0.75), 0.0, -6))],
          [lambda: mix(P('rpg:NPC/shade/shade1', 0.5), (S('ki:impactSoft_heavy_001'), 0.0, -3), (thump(140, 28, 0.6, 0.16), 0.0, -3)),
           lambda: mix(P('rpg:NPC/shade/shade3', 0.5), (S('ki:impactSoft_heavy_003'), 0.0, -3), (thump(130, 28, 0.6, 0.16), 0.0, -3))])
    spell('thunder',
          [lambda: zap(0.9, 1) * np.linspace(0.2, 1, int(0.9 * SR)), lambda: zap(0.8, 2) * np.linspace(0.2, 1, int(0.8 * SR))],
          [lambda: mix(zap(0.35, 3), (S('r100:explosion'), 0.05, -3)), lambda: mix(zap(0.3, 4), (P('r100:explosion', 1.15), 0.04, -3))],
          [lambda: mix(cut(S('r100b:thunder_01'), 0, 2.6, 0.9), (P('r100:explosion', 0.6), 0.0, -2)),
           lambda: mix(cut(P('r100b:thunder_01', 0.85), 0, 2.8, 0.9), (P('r100:explosion', 0.55), 0.0, -2))])
    spell('force',
          [lambda: mix(M(5), (lp(tone(sweep(70, 140, 1.2), 1.2) * env(1.2, 0.8, 0.2), 400), 0.0, -10))],
          [lambda: S('r80:spell_01'), lambda: P('r80:spell_01', 1.12)],
          [lambda: mix(S('rpg:battle/magic1'), (thump(150, 45, 0.3, 0.09), 0.0, -4)), lambda: mix(P('rpg:battle/magic1', 1.1), (thump(160, 45, 0.3, 0.09), 0.0, -4))])
    heal = [note_hz(n) for n in ('A4', 'C#5', 'E5', 'A5', 'C#6')]
    spell('healing',
          [lambda: M(4)],
          [lambda: M(1)],
          [lambda: mix(reverb(sum_notes([(bell(f, 1.6, 1.6), 0.07 * i, -3 * (i == 0)) for i, f in enumerate(heal)]), 1.8, 0.35, seed=9), (M(6), 0.0, -9))], vol=-2)
    spell('buff',
          [lambda: M(7)],
          [lambda: P('r80:spell_02', 1.2)],
          [lambda: mix(reverb(shimmer([note_hz(n) for n in ('D5', 'F#5', 'A5', 'D6')], 1.0, True, 11), 1.4, 0.35, seed=11), (P('r100:bell_01', 1.5), 0.25, -10))], vol=-2)
    spell('debuff',
          [lambda: rev(P('magic:3', 0.8))],
          [lambda: P('r80:spell_02', 0.7)],
          [lambda: mix(lp(tone(sweep(420, 180, 0.9), 0.9) * tone(31, 0.9) * env(0.9, 0.02, 0.5), 2500), (P('rpg:NPC/shade/shade5', 0.8), 0.0, -8))], vol=-2)
    spell('teleport',
          [lambda: mix(rev(A1()), (shimmer(ice[:3], 1.5, True, 13), 0.6, -10))],
          [lambda: mix(A2(), (tone(sweep(300, 2400, 0.18), 0.18) * env(0.18, 0.005, 0.1), 0.0, -8))],
          [lambda: mix(rev(cut(A1(), 0, 0.7, 0.3)), (thump(130, 45, 0.3, 0.08), 0.62, -3), (A3(), 0.62, -4))])
    spell('acid',
          [lambda: mix(P('r80:creature_slime_02', 0.8), (cut(S('rloop:water_boiling', raw=True), 0, 1.0, 0.4), 0.0, -4))],
          [lambda: mix(S('r80:creature_slime_03'), (P('r100b:air_03', 0.9), 0.0, -4))],
          [lambda: mix(S('rpg:NPC/slime/slime8'), (hp(cut(S('rloop:water_boiling', raw=True), 0.5, 1.4, 0.6), 1500), 0.02, -3)),
           lambda: mix(S('rpg:NPC/slime/slime9'), (hp(cut(S('rloop:water_boiling', raw=True), 1.5, 2.4, 0.6), 1500), 0.02, -3))])
    spell('generic', ['rpg:battle/spell'], ['r80:spell_02'], [lambda: S('rpg:battle/magic1')], vol=-2)
    add('spell.fizzle', [lambda: mix(rev(A3()), (lp(P('r80:spell_02', 0.6), 1800), 0.05, -6))], vol=-6, prio=50)
    for fam, like in (('cold', 'frost'), ('lightning', 'thunder'), ('poison', 'acid'), ('psychic', 'debuff'), ('holy', 'radiant')):
        for ph in ('cast', 'release', 'impact'): alias('spell.%s.%s' % (fam, ph), 'spell.%s.%s' % (like, ph))

    # ---------------- creatures (few real animal recordings exist as CC0 here; most voices are processed monster takes)
    def crea(kind, idle, attack, hurt, death, vol=-2, note_=None):
        add('creature.%s.idle' % kind, idle, vol=vol - 6, prio=35, maxi=2, cool=300, note_=note_)
        add('creature.%s.attack' % kind, attack, vol=vol, prio=58, maxi=2, cool=120, note_=note_)
        add('creature.%s.hurt' % kind, hurt, vol=vol - 1, prio=56, maxi=2, cool=120, note_=note_)
        add('creature.%s.death' % kind, death, vol=vol, prio=66, maxi=2, cool=120, note_=note_)
    G = lambda n, r=1.0: P('rpg:NPC/gutteral beast/mnstr%d' % n, r)
    crea('wolf', [lambda: G(4, 1.1), lambda: G(11, 1.1)],
         [lambda: mix(S('rpg:NPC/misc/wolfman'), (G(1, 1.15), 0.0, -4)), lambda: G(7, 1.15), lambda: G(13, 1.15)],
         [lambda: bend(G(12, 1.5), 1.25, 0.8), lambda: bend(G(15, 1.6), 1.25, 0.8)],
         [lambda: fade(bend(G(14, 1.1), 1.1, 0.6), 0.002, 0.4)],
         note_='processed "gutteral beast" and "wolfman" takes; no CC0 wolf recording')
    Mo = lambda n, r=1.0: P('mon:%d' % n, r)
    crea('rat', [lambda: hp(Mo(10, 2.3), 1200), lambda: hp(Mo(9, 2.3), 1200)],
         [lambda: hp(Mo(8, 2.1), 1000), lambda: hp(Mo(18, 2.2), 1000)],
         [lambda: hp(Mo(4, 2.5), 1200), lambda: hp(Mo(7, 2.5), 1200)],
         [lambda: hp(bend(Mo(13, 2.0), 1.2, 0.7), 900)], vol=-5,
         note_='monster takes pitched up two octaves-ish; no CC0 rat recording')
    def chitter(seed, dur=0.5):
        g = rng(seed); out = np.zeros(int(dur * SR)); t = 0.0
        click = P('rpg:NPC/beetle/bite-small', 1.6)
        while t < dur - 0.08:
            i = int(t * SR); c = click[:int(0.05 * SR)] * g.uniform(0.4, 1.0); out[i:i + len(c)] += c[:len(out) - i]; t += g.uniform(0.03, 0.07)
        note('granular click train'); return mix(out, (noise_band(dur, 3000, 9000, seed, 0.05, 0.2), 0.0, -22))
    crea('spider', [lambda: chitter(1, 0.6), lambda: chitter(2, 0.45)],
         [lambda: mix(S('rpg:NPC/beetle/bite-small2'), (chitter(3, 0.3), 0.0, -4)), lambda: mix(S('rpg:NPC/beetle/bite-small3'), (chitter(4, 0.3), 0.0, -4))],
         [lambda: mix(P('rpg:NPC/beetle/bite-small', 1.4), (noise_band(0.4, 2500, 9000, 5, 0.01, 0.3), 0.0, -8))],
         [lambda: mix(chitter(6, 0.7) * np.linspace(1, 0.1, int(0.7 * SR)), (noise_band(0.8, 2000, 8000, 6, 0.02, 0.6), 0.0, -8))], vol=-5,
         note_='beetle bite clicks rearranged into chitter plus synthesised hiss')
    Gi = lambda n, r=1.0: P('rpg:NPC/giant/giant%d' % n, r)
    crea('zombie', [lambda: lp(Gi(1, 0.72), 3000), lambda: lp(Gi(3, 0.7), 3000), lambda: lp(Gi(5, 0.74), 3000)],
         [lambda: lp(Gi(4, 0.8), 3500), lambda: lp(P('rpg:NPC/ogre/ogre3', 0.78), 3500)],
         [lambda: lp(P('rpg:NPC/ogre/ogre2', 0.8), 3500), lambda: lp(P('rpg:NPC/ogre/ogre5', 0.75), 3500)],
         [lambda: fade(bend(Gi(2, 0.8), 1.0, 0.6), 0.002, 0.5)],
         note_='"giant" and "ogre" voice takes slowed down into groans')
    def rattle(seed, dur, n):
        g = rng(seed); out = np.zeros(int((dur + 0.4) * SR))
        srcs = ['r80:wood_01', 'r80:wood_02', 'r80:item_wood_02', 'rmw:wood_cracking_01', 'rmw:wood_cracking_02', 'rmw:wood_cracking_04']
        for k in range(n):
            c = pitch(S(srcs[g.integers(len(srcs))]), g.choice([1.5, 1.75, 2.0, 2.25]))[:int(0.12 * SR)]
            i = int(g.uniform(0, dur) ** 1.0 * SR); out[i:i + len(c)] += c * g.uniform(0.3, 1.0)
        note('granular bone rattle from wood clicks'); return hp(out, 500)
    crea('skeleton', [lambda: rattle(1, 0.5, 7), lambda: rattle(2, 0.7, 9)],
         [lambda: mix(rattle(3, 0.3, 6), (P('r80:blade_03', 0.9), 0.05, -6)), lambda: rattle(4, 0.35, 8)],
         [lambda: mix(P('rmw:wood_cracking_03', 1.4), (rattle(5, 0.25, 5), 0.02, -3)), lambda: mix(P('rmw:wood_cracking_04', 1.5), (rattle(6, 0.25, 5), 0.02, -3))],
         [lambda: mix(P('rmw:wood_falling_01', 1.5), (rattle(7, 0.9, 18), 0.05, -2), (P('rmw:wood_falling_05', 1.6), 0.35, -4))], vol=-3,
         note_='no bone recordings; wood clicks pitched up and scattered')
    crea('goblin', [lambda: cat(Mo(5, 1.35), Mo(9, 1.4), Mo(6, 1.35), gap=0.06), lambda: cat(Mo(17, 1.35), Mo(12, 1.4), gap=0.08)],
         [lambda: Mo(2, 1.3), lambda: Mo(1, 1.35), lambda: Mo(14, 1.35)],
         [lambda: Mo(16, 1.45), lambda: Mo(15, 1.45)],
         [lambda: fade(bend(Mo(3, 1.3), 1.15, 0.75), 0.002, 0.3)], vol=-3,
         note_='monster-pack takes pitched up into chatter; unverified by ear')
    crea('ogre', refs('rpg', ['NPC/ogre/ogre1', 'NPC/ogre/ogre5']), refs('rpg', ['NPC/ogre/ogre3', 'NPC/ogre/ogre4']), refs('rpg', ['NPC/ogre/ogre2']),
         [lambda: fade(bend(P('rpg:NPC/giant/giant2', 0.9), 1.0, 0.7), 0.002, 0.4)])
    crea('giant', refs('rpg', ['NPC/giant/giant1', 'NPC/giant/giant3']), refs('rpg', ['NPC/giant/giant4', 'NPC/giant/giant5']), [lambda: Gi(3, 1.1)],
         [lambda: fade(bend(Gi(2, 0.85), 1.0, 0.65), 0.002, 0.5)])
    crea('slime', refs('rpg', ['NPC/slime/slime1', 'NPC/slime/slime3', 'NPC/slime/slime6']), refs('rpg', ['NPC/slime/slime5', 'NPC/slime/slime10']) + ['r80:creature_slime_01'],
         refs('rpg', ['NPC/slime/slime2', 'NPC/slime/slime7']), [lambda: mix(S('r80:creature_slime_04'), (S('rpg:NPC/slime/slime8'), 0.25, 0))], vol=-4)
    crea('ghost', refs('rpg', ['NPC/shade/shade6', 'NPC/shade/shade10', 'NPC/shade/shade11']), refs('rpg', ['NPC/shade/shade2', 'NPC/shade/shade4', 'NPC/shade/shade14']),
         refs('rpg', ['NPC/shade/shade15', 'NPC/shade/shade5']), [lambda: reverb(S('rpg:NPC/shade/shade7'), 1.6, 0.35, seed=4)], vol=-3)
    crea('beast', refs('growl', ['6', '8', '11']), refs('growl', ['2', '3', '4', '5']) + ['r80:creature_roar_02'], refs('r80', ['creature_hurt_01', 'creature_hurt_02']),
         ['r80:creature_die_01'], note_='generic growls, used for any creature without its own voice')
    crea('bear', [lambda: P('growl:7', 0.8), lambda: P('growl:16', 0.8)], [lambda: P('r80:creature_roar_01', 0.8), lambda: P('r80:creature_roar_03', 0.8)],
         [lambda: P('growl:12', 0.8)], [lambda: fade(bend(P('r80:creature_roar_03', 0.8), 1.0, 0.7), 0.002, 0.4)], note_='generic roars pitched down')
    def buzz(dur, f, seed):
        t = tgrid(dur); g = rng(seed)
        ff = f * (1 + 0.06 * np.sin(2 * math.pi * 7 * t + g.uniform(0, 6)) + 0.03 * np.sin(2 * math.pi * 23 * t))
        ph = 2 * math.pi * np.cumsum(ff) / SR; s = sum(np.sin(ph * h) / h for h in range(1, 14))
        note('synthesised wing buzz'); return bp(s * (0.7 + 0.3 * np.sin(2 * math.pi * 31 * t)), 200, 5000) * env(dur, 0.08, 0.2)
    crea('insect', [lambda: buzz(0.8, 165, 1), lambda: buzz(0.6, 180, 2)], [lambda: buzz(0.4, 210, 3), lambda: buzz(0.35, 225, 4)],
         [lambda: buzz(0.3, 250, 5)], [lambda: bend(buzz(0.8, 200, 6), 1.0, 0.45)], vol=-8, note_='fully synthesised offline')
    def hiss(dur, seed):
        t = tgrid(dur); note('synthesised hiss')
        return bp(noise(dur, seed), 3200, 10000) * env(dur, 0.12, 0.4) * (0.8 + 0.2 * np.sin(2 * math.pi * 17 * t))
    crea('snake', [lambda: hiss(0.9, 1), lambda: hiss(0.7, 2)], [lambda: mix(hiss(0.4, 3), (P('swish:12', 1.3), 0.05, -6))], [lambda: hiss(0.35, 4)],
         [lambda: hiss(1.2, 5) * np.linspace(1, 0.2, int(1.2 * SR))], vol=-7, note_='fully synthesised offline (+ swish on attack)')
    def squeak(seed, n=3):
        g = rng(seed); parts = []
        for _ in range(n):
            d = g.uniform(0.04, 0.08); parts.append(tone(sweep(g.uniform(5200, 6800), g.uniform(3800, 4600), d), d) * env(d, 0.005, 0.02)); parts.append(np.zeros(int(g.uniform(0.03, 0.09) * SR)))
        note('synthesised chirps'); return np.concatenate(parts)
    crea('bat', [lambda: mix(squeak(1), (S('kr:cloth2'), 0.0, -8)), lambda: mix(squeak(2, 2), (S('kr:cloth3'), 0.0, -8))], [lambda: squeak(3, 4)], [lambda: squeak(4, 2)],
         [lambda: mix(bend(squeak(5, 4), 1.0, 0.6), (S('kr:cloth1'), 0.1, -6))], vol=-10, note_='synthesised chirps + CC0 cloth flutter')
    crea('humanoid', [lambda: S('kr:cloth1')], [lambda: P('rpg:NPC/ogre/ogre4', 1.3), lambda: P('rpg:NPC/ogre/ogre1', 1.3)],
         [lambda: P('rpg:NPC/ogre/ogre5', 1.35), lambda: P('rpg:NPC/ogre/ogre2', 1.3)], [lambda: fade(bend(P('rpg:NPC/giant/giant3', 1.25), 1.05, 0.8), 0.002, 0.25)], vol=-6,
         note_='stand-in: ogre grunts pitched up; no CC0 human effort voices. Unverified by ear, kept quiet')
    for ph in ('idle', 'attack', 'hurt', 'death'): alias('creature.generic.' + ph, 'creature.beast.' + ph)

    # ---------------- doors, containers, mechanisms
    add('door.wood.open', refs('door', ['DoorOpen01', 'DoorOpen03', 'DoorOpen05', 'DoorOpen07', 'DoorOpen08']) + refs('kr', ['doorOpen_1', 'doorOpen_2']), vol=-3, prio=50)
    add('door.wood.close', refs('door', ['DoorClose01', 'DoorClose04', 'DoorClose06', 'DoorClose09']) + refs('kr', ['doorClose_1', 'doorClose_2', 'doorClose_4']), vol=-3, prio=50)
    add('door.wood.locked', [lambda n=n: mix(S('r80:lock_0%d' % n), (S('rmw:wood_hit_0%d' % (n + 3)), 0.09, -6), (S('kr:metalLatch'), 0.2, -5)) for n in (1, 2, 3)], vol=-3, prio=55)
    add('door.iron.open', [lambda: mix(S('rmw:metal_open_01'), (P('kr:creak2', 0.7), 0.1, -4)), lambda: mix(P('rmw:metal_open_01', 0.9), (P('kr:creak1', 0.65), 0.1, -4))], vol=-2, prio=50)
    add('door.iron.close', [lambda: mix(S('rmw:metal_close_01'), (P('rmw:metal_slam_01', 0.8), 0.25, -2)), lambda: mix(P('kr:creak3', 0.7), (P('rmw:metal_slam_01', 0.72), 0.2, 0))], vol=-2, prio=50)
    add('door.iron.locked', [lambda n=n: mix(S('r80:lock_0%d' % n), (S('rmw:metal_hit_0%d' % (n + 1)), 0.08, -4), (P('rmw:metal_hit_0%d' % (n + 1), 1.1), 0.24, -8)) for n in (1, 2)], vol=-3, prio=55)
    def chains(seq, gap): return cat(*[P('r80:chain_0%d' % n, r) for n, r in seq], gap=gap)
    add('door.portcullis.open', [lambda: mix(chains([(1, 1.0), (2, 0.95), (1, 1.05), (3, 1.0)], 0.02), (lp(P('rmw:metal_sheet_03', 0.55), 2500), 0.2, -8)),
                                 lambda: mix(chains([(2, 1.0), (1, 0.92), (2, 1.06), (3, 0.95)], 0.02), (lp(P('rmw:metal_sheet_06', 0.55), 2500), 0.2, -8))], vol=-1, prio=55)
    add('door.portcullis.close', [lambda: mix(chains([(1, 1.1), (2, 1.1)], 0.0), (P('rmw:metal_slam_01', 0.6), 0.75, 2), (thump(80, 35, 0.4, 0.12), 0.76, -2))], vol=0, prio=55)
    add('door.portcullis.locked', [lambda: mix(S('r80:chain_02'), (S('rmw:metal_hit_04'), 0.1, -3)), lambda: mix(P('r80:chain_02', 0.9), (S('rmw:metal_hit_01'), 0.12, -3))], vol=-3, prio=55)
    add('door.stone.open', [lambda: mix(lp(P('r80:stones_03', 0.6), 3000), (lp(P('r100b:stones_02', 0.5), 2000), 0.3, -3))], vol=-2, prio=50, note_='secret door: stone rubble slowed down')
    alias('door.stone.close', 'door.stone.open', pitch_=0.92)
    for ph in ('open', 'close', 'locked'): alias('door.' + ph, 'door.wood.' + ph)
    add('chest.open', [lambda: S('chest:open_chest_0'), lambda: mix(S('r100:wooded_box_open'), (S('kr:creak1'), 0.08, -3), (S('kr:metalLatch'), 0.0, -8))], vol=-2, prio=55)
    add('chest.close', refs('rmw', ['wood_close_01', 'wood_close_02']), vol=-3, prio=50)
    alias('chest.locked', 'door.wood.locked')
    add('lever', [lambda: mix(S('r100:switch_02'), (S('kr:metalClick'), 0.05, -3), (P('kr:creak3', 1.1), 0.0, -8)), lambda: mix(S('r100:switch_01'), (S('rmw:metal_hit_05'), 0.06, -8), (P('kr:creak3', 1.2), 0.0, -8))], vol=-2, prio=55)
    add('trap.trigger', [lambda: mix(S('rmw:metal_spring_01'), (S('kr:metalClick'), 0.0, -3)), lambda: mix(S('rmw:metal_spring_02'), (S('r100b:switch_01'), 0.0, -3))], vol=0, prio=75)
    add('lock.pick', refs('rmw', ['keys_01', 'keys_04']) + refs('r100', ['key_open_02']), vol=-6, prio=45)
    add('lock.unlock', ['r100b:lock_open_01', 'rmw:lock_open_01', 'r100:key_open_01'], vol=-4, prio=50)

    # ---------------- items
    add('coins', refs('rpg', ['inventory/coin', 'inventory/coin2', 'inventory/coin3']) + refs('r80', ['item_coins_01', 'item_coins_02', 'item_coins_03']) + ['kr:handleCoins'], vol=-5, prio=45)
    add('item.pickup', refs('r80', ['item_misc_01', 'item_misc_02', 'item_misc_03', 'item_misc_04']), vol=-6, prio=45)
    add('item.drop', ['kr:dropLeather', 'kr:bookPlace1', 'kr:bookPlace2'], vol=-6, prio=40)
    add('item.gem', refs('r80', ['item_gem_01', 'item_gem_03', 'item_gem_04']), vol=-6, prio=45)
    add('item.equip.cloth', refs('kr', ['cloth1', 'cloth2', 'cloth3']) + ['rpg:inventory/cloth'], vol=-6, prio=45)
    add('item.equip.leather', refs('kr', ['clothBelt', 'clothBelt2', 'beltHandle1']) + ['rpg:inventory/armor-light'], vol=-5, prio=45)
    add('item.equip.metal', refs('rpg', ['inventory/chainmail1', 'inventory/chainmail2', 'inventory/metal-small1']), vol=-5, prio=45)
    alias('item.equip.weapon', 'weapon.draw'); alias('item.equip', 'item.equip.leather')
    add('potion.drink', [lambda a=a, b=b, o=o: cat(cut(S('bottle:bottle-open-0%d' % o), 0, 0.5, 0.1), S('bottle:swallow-0%d' % a), S('bottle:swallow-0%d' % b), gap=0.12) for o, a, b in ((3, 1, 4), (5, 3, 1))], vol=-3, prio=55)
    add('potion.pickup', ['rpg:inventory/bottle', 'bottle:bottle-shake-06'], vol=-6, prio=45)
    add('torch.ignite', [lambda: mix(S('r80:spell_fire_07'), (fade(S('amb:fire-crackling/fire-1_0')[:int(1.3 * SR)], 0.3, 0.5), 0.2, -4), (noise_band(0.25, 600, 4000, 3, 0.02, 0.2), 0.0, -10))], vol=-4, prio=50)
    add('torch.extinguish', [lambda: mix(noise_band(0.5, 2500, 9000, 8, 0.01, 0.45), (rev(S('r100b:air_03')), 0.0, -6))], vol=-8, prio=45, note_='synthesised hiss + reversed air')
    add('book.open', ['kr:bookOpen', 'r80:book_01'], vol=-6, prio=45)
    add('book.close', ['kr:bookClose', 'kr:bookPlace3'], vol=-6, prio=45)
    add('book.page', refs('page', ['1', '4', '5', '6', '8']) + refs('kr', ['bookFlip1', 'bookFlip2']), vol=-6, prio=45)
    add('scroll.read', refs('r100', ['paper_01', 'paper_02', 'paper_04']), vol=-6, prio=45)

    # ---------------- dice
    add('dice.roll', refs('dice', ['3', '5', '8', '9', '12', '19', '21', '24', '28']), vol=-2, prio=85, maxi=2, cool=80, bus='UI')
    add('dice.settle', refs('kc', ['die-throw-1', 'die-throw-2', 'die-throw-4', 'dice-throw-2']), vol=-3, prio=85, maxi=2, cool=60, bus='UI')
    add('dice.shake', refs('kc', ['dice-shake-1', 'dice-shake-2', 'dice-shake-3']), vol=-4, prio=80, maxi=1, cool=200, bus='UI')

    # ---------------- UI (non-positional, UI bus)
    U = dict(cat='ui', bus='UI', prio=90, maxi=2)
    add('ui.hover', refs('kua', ['rollover1', 'rollover2', 'rollover3']), vol=-14, cool=50, jitter=0.03, **U)
    add('ui.click', refs('kua', ['click1', 'click2', 'click3']), vol=-8, cool=30, jitter=0.03, **U)
    add('ui.confirm', refs('kui', ['confirmation_001', 'confirmation_002']), vol=-8, cool=80, jitter=0.0, **U)
    add('ui.cancel', refs('kui', ['back_001', 'back_002']), vol=-8, cool=80, jitter=0.0, **U)
    add('ui.error', refs('kui', ['error_004']), vol=-8, cool=150, jitter=0.0, **U)
    add('ui.panel_open', ['kr:bookFlip2', 'page:8'], vol=-8, cool=80, **U)
    add('ui.panel_close', ['kr:bookClose', 'kr:bookFlip3'], vol=-9, cool=80, **U)
    add('ui.message', refs('kui', ['pluck_001', 'pluck_002']), vol=-9, cool=150, jitter=0.02, **U)
    add('ui.type', refs('kui', ['tick_001', 'tick_002', 'tick_004']), vol=-24, cool=45, jitter=0.08, cat='ui', bus='UI', prio=10, maxi=1,
        note_='typewriter tick for narration text; very quiet by design')
    add('ui.tab', refs('kua', ['switch2', 'switch3']), vol=-10, cool=50, **U)
    add('ui.toggle', refs('kui', ['toggle_001', 'toggle_002']), vol=-10, cool=50, **U)
    add('ui.turn', refs('kui', ['bong_001']), vol=-9, cool=300, jitter=0.0, **U)
    add('ui.drop', refs('kui', ['drop_001', 'drop_002']), vol=-9, cool=50, **U)

    # ---------------- character moments
    add('level_up', [lambda: mix(M(3), (reverb(P('r100:bell_03', 1.5), 1.8, 0.35, seed=2), 0.15, -4),
                                 (reverb(sum_notes([(pluck(note_hz(n), 1.2), 0.07 * i, 0) for i, n in enumerate(('D4', 'F#4', 'A4', 'D5', 'F#5', 'A5'))]), 1.5, 0.3, seed=3), 0.0, -5))], vol=-2, prio=90, bus='UI')
    add('death.thud', [lambda n=n: mix(S('ki:impactSoft_heavy_00%d' % n), (S('kr:dropLeather'), 0.06, -4), (thump(75, 32, 0.45, 0.13), 0.0, -2)) for n in (0, 2, 4)], vol=0, prio=75)
    alias('body.fall', 'death.thud')
    def heartbeat():
        note('synthesised heartbeat'); return lp(mix(thump(72, 44, 0.22, 0.06), (thump(88, 50, 0.18, 0.045), 0.27, -5), (np.zeros(int(0.8 * SR)), 0.0)), 220)
    add('heartbeat', [heartbeat], vol=-4, prio=80, maxi=1, cool=300, bus='UI', jitter=0.0, note_='fully synthesised offline; looped by AudioDirector.SetLowHealth')
    add('xp.gain', ['r80:item_gem_04', 'r80:item_gem_01'], vol=-8, prio=60, bus='UI')
    add('splash', ['r100:splash_01', 'r100:splash_02'], vol=-3, prio=50)
    add('weather.thunder', [lambda: reverb(lp(S('r100b:thunder_01'), 3500), 2.5, 0.3, seed=1), lambda: reverb(lp(P('r100b:thunder_01', 0.8), 2500), 2.8, 0.35, seed=2),
                            lambda: reverb(lp(P('r100b:thunder_01', 1.12), 4500), 2.2, 0.25, seed=3)], vol=-2, prio=40, maxi=2, cool=1500, rng_m=200)

    # ---------------- ambience spot sounds (scattered at random around the listener)
    SP = dict(cat='spot', prio=10, maxi=2, cool=500)
    def drip(seed):
        g = rng(seed); f = g.uniform(900, 1400); d = 0.09
        note('synthesised water drip'); return reverb(tone(sweep(f, f * 1.7, d), d) * decay(d, 0.03), 1.8, 0.5, seed=seed)
    add('amb.drip', [lambda: drip(1), lambda: drip(2), lambda: drip(3), lambda: reverb(S('r100:plop_01'), 1.6, 0.45, seed=4), lambda: reverb(S('r100:plop_02'), 1.6, 0.45, seed=5)], vol=-10, **SP)
    add('amb.creak', refs('kr', ['creak1', 'creak2', 'creak3']) + refs('rmw', ['wood_squeak_01', 'wood_squeak_02']), vol=-12, **SP)
    add('amb.pick', [lambda n=n: reverb(S('ki:impactMining_00%d' % n), 1.4, 0.4, seed=n) for n in range(5)], vol=-10, **SP)
    add('amb.bell', [lambda: reverb(lp(P('r100:bell_03', 0.5), 3000), 3.0, 0.5, seed=1), lambda: reverb(lp(P('r100:gong_01', 0.7), 2500), 3.0, 0.5, seed=2)], vol=-12, rng_m=200, **SP)
    add('amb.hammer', refs('rmw', ['hammer_01', 'hammer_02', 'hammer_03', 'hammer_04']), vol=-12, **SP)
    add('amb.bubble', [lambda n=n: P('rpg:inventory/bubble%s' % n, 0.7) for n in ('', '2', '3')], vol=-12, **SP)
    add('amb.dishes', refs('r100', ['dishes_01', 'dishes_02', 'dishes_03', 'dishes_04', 'pot_01']), vol=-14, **SP)
    add('amb.chain', [lambda: reverb(P('r80:chain_03', 0.85), 1.8, 0.45, seed=1), lambda: reverb(P('r80:chain_01', 0.8), 1.8, 0.45, seed=2)], vol=-14, **SP)
    add('amb.stones', [lambda n=n: reverb(S('r80:stones_0%d' % n), 1.6, 0.4, seed=n) for n in (1, 2, 4)], vol=-12, **SP)
    def owl(seed):
        g = rng(seed); f = g.uniform(340, 400)
        def hoot(d):
            t = tgrid(d); ff = f * (1 - 0.05 * t / d) * (1 + 0.006 * np.sin(2 * math.pi * 5.5 * t))
            ph = 2 * math.pi * np.cumsum(ff) / SR
            return (np.sin(ph) + 0.18 * np.sin(2 * ph) + 0.05 * np.sin(3 * ph)) * np.sin(math.pi * t / d) ** 1.5
        note('synthesised owl hoot'); return reverb(lp(cat(hoot(0.34), hoot(0.18), hoot(0.42), gap=0.16), 1800), 2.2, 0.45, seed=seed)
    add('amb.owl', [lambda: owl(1), lambda: owl(2)], vol=-14, rng_m=120, note_='fully synthesised offline', **SP)
    def frog(seed):
        g = rng(seed); d = g.uniform(0.22, 0.34); t = tgrid(d); rate = g.uniform(48, 62); f = g.uniform(750, 1000)
        burst = (np.mod(t * rate, 1.0) < 0.35) * np.exp(-np.mod(t * rate, 1.0) * 9)
        note('synthesised frog croak'); return reverb(lp((np.sin(2 * math.pi * f * t) + 0.5 * np.sin(2 * math.pi * f * 2.1 * t)) * burst * np.sin(math.pi * t / d), 3500), 1.0, 0.25, seed=seed)
    add('amb.frog', [lambda: cat(frog(1), frog(2), gap=0.18), lambda: frog(3), lambda: cat(frog(4), frog(5), frog(6), gap=0.15)], vol=-14, note_='fully synthesised offline', **SP)
    add('amb.gust', [lambda: lp(S('r100b:air_01'), 1800), lambda: lp(P('r100b:air_01', 0.8), 1500)], vol=-10, rng_m=120, **SP)
    alias('amb.rat', 'creature.rat.idle', vol=-16)
    alias('amb.thunder', 'weather.thunder')

def sum_notes(parts): return mix(*parts)

# =================================================================== ambience
AMB = {}
def build_ambience():
    def bed(name, fn, cat='bed'):
        return emit('ambience/%s.ogg' % name, cat, fn, loop=True)
    L = lambda ref: S(ref, mono_=False, raw=True)
    f = {}
    f['forest_birds'] = bed('forest_birds', lambda: L('amb:forest-ambience/Forest_Ambience'))
    f['crickets'] = bed('crickets', lambda: L('amb:crickets-ambient-noise-loopable/crickets_1'))
    f['dungeon'] = bed('dungeon', lambda: L('amb:loopable-dungeon-ambience/dungeon_ambient_1_0'))
    f['dungeon_deep'] = bed('dungeon_deep', lambda: L('amb:dungeon-ambience/dungeon002_0')[:int(110 * SR)])
    f['cavern'] = bed('cavern', lambda: L('amb:dark-cavern-ambient/dark_cavern_ambient_001')[:int(90 * SR)])
    f['cavern_2'] = bed('cavern_2', lambda: L('amb:dark-cavern-ambient/dark_cavern_ambient_002')[:int(90 * SR)])
    f['drips'] = bed('drips', lambda: L('amb:dripping-water-loop/atmosbasement.mp3_'))
    f['pub'] = bed('pub', lambda: L('amb:crowded-pub/crowded_pub_2025_1'))
    f['crowd_far'] = bed('crowd_far', lambda: lp(L('amb:crowded-pub/crowded_pub_2025_1'), 900))
    f['fireplace'] = bed('fireplace', lambda: L('amb:fireplace-sound-loop/fire'))
    f['rain_light'] = bed('rain_light', lambda: L('amb:rain-loopable/4'))
    f['rain'] = bed('rain', lambda: L('amb:rain-loopable/3'))
    f['rain_heavy'] = bed('rain_heavy', lambda: L('amb:rain-loopable/2'))
    f['stream'] = bed('stream', lambda: np.concatenate([L('r100b:loop_water_03')] * 3))
    f['sewer_flow'] = bed('sewer_flow', lambda: lp(pitch(np.concatenate([L('r100b:loop_water_02')] * 3), 0.8), 3500))
    def wind(seed, dur=48.0, lo=180, hi=900, gusty=0.6):
        g = rng(seed); n = int(dur * SR); out = np.zeros((n, 2)); t = np.arange(n) / SR
        for c in range(2):
            w = g.standard_normal(n)
            a = dsp._q(dsp._q(w, hi, 'low'), lo * 0.5, 'high'); b = bp(w, hi, hi * 3.2) * 0.35
            m = np.zeros(n)
            for k in range(1, 6):   # periodic over the loop so it closes seamlessly
                m += np.sin(2 * math.pi * k * t / dur + g.uniform(0, 6.28)) / k
            m = 0.55 + gusty * 0.45 * m / 1.6
            out[:, c] = a * np.clip(m, 0.1, 1.5) + b * np.clip(m - 0.3, 0, 1.5) ** 2
        note('synthesised wind (filtered noise, slow gusts)'); return out
    f['wind_low'] = bed('wind_low', lambda: wind(1))
    f['wind_gusty'] = bed('wind_gusty', lambda: mix(wind(2, 36.0, 250, 1400, 1.0), (np.concatenate([L('amb:wind-whoosh-loop/wind_woosh_loop')] * 7)[:int(36 * SR)], 0.0, -6)))
    def room(seed, dur=30.0):
        g = rng(seed); n = int(dur * SR); t = np.arange(n) / SR; out = np.zeros((n, 2))
        for c in range(2):
            out[:, c] = dsp._q(g.standard_normal(n), 140, 'low', 3) + 0.02 * np.sin(2 * math.pi * 55 * t + c) * (1 + 0.3 * np.sin(2 * math.pi * 2 * t / dur))
        note('synthesised room tone (low-passed noise)'); return out
    f['room_tone'] = bed('room_tone', lambda: room(3))

    e = {}
    E = lambda name, fn: emit('ambience/emitters/%s.ogg' % name, 'emitter', fn, loop=True)
    Lm = lambda ref: S(ref, mono_=True, raw=True)
    e['fire'] = E('fire', lambda: Lm('amb:fireplace-sound-loop/fire')[:int(20 * SR)])
    e['torch'] = E('torch', lambda: hp(np.concatenate([Lm('amb:fire-crackling/fire-1_0'), pitch(Lm('amb:fire-crackling/fire-1'), 1.1), pitch(Lm('amb:fire-crackling/fire-1_0'), 0.92)]), 300))
    e['water'] = E('water', lambda: np.concatenate([Lm('r100b:loop_water_01')] * 2))
    e['stream'] = E('stream', lambda: np.concatenate([Lm('r100b:loop_water_03')] * 2))
    e['crowd'] = E('crowd', lambda: Lm('amb:crowded-pub/crowded_pub_2025_1'))
    e['drip'] = E('drip', lambda: Lm('amb:dripping-water-loop/atmosbasement.mp3_'))
    def forge():
        g = rng(7); dur = 12.0; out = gain(Lm('amb:fireplace-sound-loop/fire')[int(3 * SR):int((3 + dur) * SR)], -6) * 6.0
        t = 0.8
        while t < dur - 1.5:
            h = P('rmw:hammer_0%d' % g.integers(1, 5), g.uniform(0.95, 1.08)); i = int(t * SR)
            for rep in range(g.integers(2, 5)):
                j = i + int(rep * 0.42 * SR)
                if j + len(h) < len(out): out[j:j + len(h)] += h * g.uniform(0.5, 0.9) * 0.5
            t += g.uniform(2.4, 3.6)
        note('fire loop with hammer strikes placed on top'); return out
    e['forge'] = E('forge', forge)

    def lay(key, db=0.0, when=None):
        d = {'file': f[key], 'volumeDb': db}
        if when: d['when'] = when
        return d
    def spot(sfx, lo, hi, db=0.0, when=None):
        d = {'sfx': sfx, 'minS': lo, 'maxS': hi, 'volumeDb': db}
        if when: d['when'] = when
        return d
    beds = {
        'forest': {'layers': [lay('forest_birds', 0, 'day'), lay('crickets', -2, 'night'), lay('wind_low', -9)], 'spots': [spot('amb.owl', 18, 50, 0, 'night'), spot('amb.gust', 25, 60, -4)]},
        'cave': {'layers': [lay('cavern', 0), lay('drips', -7)], 'spots': [spot('amb.drip', 3, 9), spot('amb.stones', 40, 120, -4)]},
        'tavern': {'layers': [lay('pub', 0), lay('fireplace', -7)], 'spots': [spot('amb.dishes', 5, 16), spot('amb.creak', 20, 50, -3)]},
        'wind': {'layers': [lay('wind_low', 0), lay('wind_gusty', -5)], 'spots': []},
        'crypt': {'layers': [lay('dungeon_deep', 0), lay('wind_low', -15)], 'spots': [spot('amb.drip', 12, 30, -3), spot('amb.chain', 50, 140), spot('amb.creak', 40, 100, -4)]},
        'village': {'layers': [lay('forest_birds', -6, 'day'), lay('crowd_far', -5, 'day'), lay('crickets', -4, 'night'), lay('wind_low', -12)],
                    'spots': [spot('amb.hammer', 10, 30, 0, 'day'), spot('amb.bell', 70, 200, 0, 'day'), spot('amb.creak', 30, 80, -4), spot('amb.owl', 40, 100, -3, 'night')]},
        'swamp': {'layers': [lay('crickets', -3), lay('wind_low', -13), lay('forest_birds', -12, 'day')], 'spots': [spot('amb.bubble', 4, 12), spot('amb.frog', 3, 10), spot('amb.owl', 40, 90, -3, 'night')]},
        'river': {'layers': [lay('stream', 0), lay('forest_birds', -8, 'day'), lay('crickets', -8, 'night')], 'spots': [spot('splash', 30, 80, -12)]},
        'dungeon': {'layers': [lay('dungeon', 0), lay('drips', -13)], 'spots': [spot('amb.drip', 8, 25, -2), spot('amb.chain', 40, 120), spot('amb.creak', 35, 90, -4), spot('amb.stones', 60, 160, -5)]},
        'camp': {'layers': [lay('fireplace', 0), lay('crickets', -6, 'night'), lay('forest_birds', -8, 'day'), lay('wind_low', -13)], 'spots': [spot('amb.owl', 30, 80, -2, 'night')]},
        'sewer': {'layers': [lay('sewer_flow', 0), lay('drips', -5), lay('dungeon', -12)], 'spots': [spot('amb.rat', 10, 30), spot('amb.drip', 4, 12), spot('amb.bubble', 12, 35, -3)]},
        'mine': {'layers': [lay('cavern_2', 0), lay('drips', -11)], 'spots': [spot('amb.pick', 4, 14, 0), spot('amb.stones', 25, 70, -3), spot('amb.creak', 20, 60, -2)]},
        'temple': {'layers': [lay('room_tone', 0), lay('dungeon_deep', -11)], 'spots': [spot('amb.bell', 60, 180, -2)]},
        'road': {'layers': [lay('wind_low', -3), lay('forest_birds', -8, 'day'), lay('crickets', -4, 'night')], 'spots': [spot('amb.gust', 20, 50, -3)]},
        'interior': {'layers': [lay('room_tone', 0)], 'spots': [spot('amb.creak', 30, 90, -4)]},
    }
    weather = {   # played on top of the bed; indoors they go through the muffled bus at lower level
        'clear': {'layers': [], 'spots': []},
        'overcast': {'layers': [lay('wind_low', -11)], 'spots': []},
        'fog': {'layers': [], 'spots': [], 'bedDb': -3},
        'rain': {'layers': [lay('rain', -3)], 'spots': []},
        'storm': {'layers': [lay('rain_heavy', -1), lay('wind_gusty', -6)], 'spots': [spot('weather.thunder', 12, 40, 0)], 'suppressBirds': True},
        'snow': {'layers': [lay('wind_low', -7)], 'spots': [], 'bedDb': -4, 'suppressBirds': True},
    }
    manual = {  # SetAmbienceLayer(name, level)
        'fire': f['fireplace'], 'rain': f['rain'], 'rain_light': f['rain_light'], 'storm': f['rain_heavy'], 'crickets': f['crickets'], 'wind': f['wind_low'],
        'drips': f['drips'], 'crowd': f['pub'], 'water': f['stream'], 'birds': f['forest_birds'],
    }
    emitters = {
        'fire': {'file': e['fire'], 'volumeDb': -4, 'unitSize': 5, 'maxDistance': 28},
        'torch': {'file': e['torch'], 'volumeDb': -12, 'unitSize': 3, 'maxDistance': 14},
        'water': {'file': e['water'], 'volumeDb': -6, 'unitSize': 5, 'maxDistance': 30},
        'stream': {'file': e['stream'], 'volumeDb': -5, 'unitSize': 6, 'maxDistance': 34},
        'forge': {'file': e['forge'], 'volumeDb': -4, 'unitSize': 6, 'maxDistance': 36},
        'crowd': {'file': e['crowd'], 'volumeDb': -6, 'unitSize': 6, 'maxDistance': 30},
        'drip': {'file': e['drip'], 'volumeDb': -8, 'unitSize': 4, 'maxDistance': 20},
    }
    emitter_alias = {'campfire': 'fire', 'fireplace': 'fire', 'brazier': 'fire', 'hearth': 'fire', 'fire crackle': 'fire', 'fire_crackle': 'fire', 'candle': 'torch', 'lantern': 'torch',
                     'fountain': 'water', 'well': 'water', 'pond': 'water', 'river': 'stream', 'waterfall': 'stream', 'anvil': 'forge', 'smithy': 'forge',
                     'murmur': 'crowd', 'crowd murmur': 'crowd', 'crowd_murmur': 'crowd', 'market': 'crowd', 'drips': 'drip'}
    bed_alias = {'cavern': 'cave', 'town': 'village', 'city': 'village', 'market': 'village', 'inn': 'tavern', 'tomb': 'crypt', 'catacomb': 'crypt', 'ruin': 'dungeon', 'ruins': 'dungeon',
                 'castle': 'dungeon', 'keep': 'dungeon', 'woods': 'forest', 'marsh': 'swamp', 'bog': 'swamp', 'stream': 'river', 'lake': 'river', 'coast': 'river', 'campfire': 'camp',
                 'shrine': 'temple', 'church': 'temple', 'chapel': 'temple', 'mountain': 'wind', 'hills': 'wind', 'plains': 'road', 'field': 'road', 'house': 'interior', 'shop': 'interior',
                 'cellar': 'dungeon', 'tunnel': 'mine', 'sewers': 'sewer', '': ''}
    AMB.update({'version': 1, 'beds': beds, 'weather': weather, 'manualLayers': manual, 'emitters': emitters, 'emitterAliases': emitter_alias, 'bedAliases': bed_alias,
                'fallbackOutdoors': 'wind', 'fallbackIndoors': 'interior'})

# =================================================================== music
MUS = {}
def build_music():
    T = {}
    def track(name, fn, loop=False, title='', credit=''):
        rel = emit('music/%s.ogg' % name, 'music', fn, loop=False)
        T[name] = {'file': rel, 'loop': loop, 'title': title, 'credit': credit}
        return name
    Lm = lambda ref: fade(trim(S(ref, mono_=False, raw=True), -60, 0.05, 0.4), 0.01, 0.3)
    RM = 'RandomMind'
    if ONLY in (None, 'music'):
        track('exploration', lambda: Lm('mus:medieval-exploration/Exploration_0'), title='Medieval: Exploration', credit=RM)
        track('harvest_season', lambda: Lm('mus:medieval-harvest-season/harvestseason_2'), title='Medieval: Harvest Season', credit=RM)
        track('bards_tale', lambda: Lm('mus:medieval-the-bards-tale/The_Bards_Tale'), title="Medieval: The Bard's Tale", credit=RM)
        track('old_tower_inn', lambda: Lm('mus:medieval-the-old-tower-inn/The_Old_Tower_Inn'), title='Medieval: The Old Tower Inn', credit=RM)
        track('minstrel_dance', lambda: Lm('mus:medieval-minstrel-dance/Minstrel_Dance_0'), title='Medieval: Minstrel Dance', credit=RM)
        track('kings_feast', lambda: Lm('mus:medieval-kings-feast/Kings_Feast_0'), title="Medieval: King's Feast", credit=RM)
        track('market_day', lambda: Lm('mus:medieval-market-day/Market_Day'), title='Medieval: Market Day', credit=RM)
        track('rejoicing', lambda: Lm('mus:medieval-rejoicing/Rejoicing_0'), title='Medieval: Rejoicing', credit=RM)
        track('battle', lambda: Lm('mus:medieval-battle/battle_8'), title='Medieval: Battle', credit=RM)
        track('victory', lambda: Lm('mus:medieval-victory-theme/victory_0'), title='Medieval: Victory Theme', credit=RM)
        track('defeat', lambda: Lm('mus:medieval-defeat-theme/defeat_0'), title='Medieval: Defeat Theme', credit=RM)
        track('lament', lambda: Lm('mus:fantasy-lament-for-a-warriors-soul/Lament_for_a_Warriors_Soul_REUPLOAD'), title="Fantasy: Lament for a Warrior's Soul", credit=RM)
        track('town_theme', lambda: Lm('mus:town-theme-rpg/TownTheme'), title='Town Theme RPG', credit='cynicmusic')
        track('tavern_tune', lambda: Lm('mus:tavern-0/Tavern_0'), title='Tavern', credit='yd')

        # ---- procedural pieces for the moods no CC0 track covers (rendered offline, deterministic)
        H = note_hz
        def chords_pad(prog, bar, nh=7, roll=1.5, seed=0, xf=2.5):
            """prog: list of note-name lists; each lasts `bar` seconds, overlapping by xf; wraps so the result loops."""
            total = len(prog) * bar; n = int(total * SR); out = np.zeros((n, 2))
            for i, ch in enumerate(prog):
                p = pad([H(x) for x in ch], bar + xf, nh, roll, 7.0, xf, xf, seed + i)
                s = int(i * bar * SR) - int(xf * SR / 2)
                idx = (np.arange(len(p)) + s) % n
                np.add.at(out, idx, p)
            return out
        def scatter(out, ev):
            n = len(out)
            for x, t, db, pan in ev:    # events are levelled like dsp.mix parts: db is relative to -18 dB RMS
                xs = stereo(x) * db2lin(db - 18.0 - wrms_db(x, 0.1)) * np.array([1 - max(0, pan), 1 + min(0, pan)])
                idx = (np.arange(len(xs)) + int(t * SR)) % n
                np.add.at(out, idx, xs)
            return out
        def lvl(x, db=0.0): return x * db2lin(db - 18.0 - rms_db(x))
        def wet(x, t60, w, seed):   # looping reverb: wrap the tail around
            n = len(x); r = reverb(x, t60, w, seed=seed)
            y = r[:n].copy(); tail = r[n:]; y[:len(tail)] += tail[:n]; return y

        def mystery():
            g = rng(21); bar = 12.0
            prog = [['D2', 'A2', 'D3', 'F3', 'E4'], ['Bb1', 'F2', 'D3', 'A3', 'E4'], ['G1', 'D2', 'Bb2', 'E3', 'D4'], ['A1', 'E2', 'A2', 'D3', 'E4'],
                    ['D2', 'A2', 'F3', 'C4', 'E4'], ['Bb1', 'Bb2', 'D3', 'F3', 'A3'], ['C2', 'G2', 'E3', 'G3', 'D4'], ['A1', 'E2', 'A2', 'C#3', 'E4']]
            out = lvl(chords_pad(prog, bar, 6, 1.7, 100))
            scale = ['D4', 'E4', 'F4', 'A4', 'C5', 'D5', 'E5', 'A5']
            ev = []; t = 3.0
            while t < len(prog) * bar - 4:
                ev.append((bell(H(scale[g.integers(len(scale))]), 4.0, 1.8), t, g.uniform(-9, -3), g.uniform(-0.6, 0.6)))
                if g.uniform() < 0.4: ev.append((bell(H(scale[g.integers(len(scale))]), 4.0, 1.8), t + g.uniform(0.4, 0.9), g.uniform(-12, -7), g.uniform(-0.6, 0.6)))
                t += g.uniform(4.0, 9.5)
            note('procedural: modal pad progression in D minor with sparse bell tones'); return wet(scatter(out, ev), 4.0, 0.45, 21)
        track('mystery_pad', mystery, loop=True, title='Mystery (procedural)', credit='generated by build_audio.py')

        def sacred():
            bar = 10.0
            prog = [['D2', 'D3', 'A3', 'D4', 'F#4'], ['C2', 'C3', 'G3', 'C4', 'E4'], ['G1', 'G2', 'D3', 'G3', 'B3'], ['D2', 'D3', 'A3', 'D4', 'F#4'],
                    ['B1', 'B2', 'F#3', 'B3', 'D4'], ['G1', 'G2', 'D3', 'G3', 'B3'], ['A1', 'A2', 'E3', 'A3', 'D4'], ['A1', 'A2', 'E3', 'A3', 'C#4']]
            out = lvl(chords_pad(prog, bar, 5, 1.15, 200, 3.0))     # hollow, organ-like
            out += lvl(chords_pad([[c[-1].replace('4', '5').replace('3', '4')] for c in prog], bar, 3, 2.2, 300, 3.5), -9)   # high voice an octave up
            note('procedural: slow organ-like chorale in D'); return wet(out, 5.0, 0.5, 22)
        track('sacred_pad', sacred, loop=True, title='Sacred (procedural)', credit='generated by build_audio.py')

        def dread():
            g = rng(23); dur = 88.0; n = int(dur * SR); t = np.arange(n) / SR
            out = (chords_pad([['D1', 'D2', 'A2'], ['D1', 'D2', 'Ab2'], ['D1', 'Eb2', 'A2'], ['D1', 'D2', 'F2']], 22.0, 9, 1.25, 400, 5.0)); out = lvl(out)
            sub = np.sin(2 * math.pi * 36.7 * t) * (0.5 + 0.5 * np.sin(2 * math.pi * 3 * t / dur)); sub = lvl(sub, -8)
            breath = np.zeros((n, 2))
            for c in range(2):
                m = 0.5 + 0.5 * np.sin(2 * math.pi * 5 * t / dur + c * 1.3)
                breath[:, c] = dsp._q(dsp._q(g.standard_normal(n), 500, 'low'), 120, 'high') * m ** 2
            breath = lvl(breath, -15)
            ev = [(thump(60, 26, 2.0, 0.5), tt, -3, 0.0) for tt in (11.0, 33.5, 52.0, 71.0)]
            ev += [(pad([H('Eb4'), H('E4')], 7.0, 4, 2.0, 12.0, 3.0, 3.5, 500 + i)[:, 0], tt, -9, g.uniform(-0.5, 0.5)) for i, tt in enumerate((18.0, 44.0, 63.0, 80.0))]
            note('procedural: low drone on D with semitone swells, sub booms and noise breath'); return wet(scatter(out + sub[:, None] + breath, ev), 4.5, 0.4, 23)
        track('dread_drone', dread, loop=True, title='Dread (procedural)', credit='generated by build_audio.py')

        def tension():
            g = rng(24); bpm = 72.0; beat = 60 / bpm; bars = 24; dur = bars * 4 * beat
            out = (chords_pad([['D2', 'A2', 'D3', 'F3'], ['D2', 'A2', 'D3', 'F3'], ['Bb1', 'F2', 'D3', 'F3'], ['D2', 'Ab2', 'D3', 'F3'],
                              ['D2', 'A2', 'E3', 'F3'], ['C2', 'G2', 'Eb3', 'G3'], ['Bb1', 'F2', 'D3', 'E3'], ['A1', 'E2', 'C#3', 'E3']], dur / 8, 6, 1.6, 600, 3.0)); out = lvl(out)
            ev = []
            for b in range(bars):
                t0 = b * 4 * beat
                ev.append((lp(thump(70, 40, 0.5, 0.14), 300), t0, -2, 0.0)); ev.append((lp(thump(66, 40, 0.4, 0.1), 300), t0 + 0.5 * beat, -7, 0.0))
                if b % 2 == 1: ev.append((lp(thump(70, 40, 0.5, 0.14), 300), t0 + 2.5 * beat, -6, 0.0))
                if b % 4 >= 2:
                    for k in (0, 1.5, 3):
                        ev.append((pluck(H(['D3', 'F3', 'A3', 'E3'][g.integers(4)]), 1.6, 0.4), t0 + k * beat, -8, g.uniform(-0.4, 0.4)))
                if b % 8 == 7: ev.append((rev(bell(H('A5'), 3.0, 2.0)), t0 + 4 * beat - 3.0, -14, 0.3))
            trem = pad([H('A5'), H('D6')], dur, 2, 2.5, 10.0, 6.0, 6.0, 700)[:, :] * (0.6 + 0.4 * np.sin(2 * math.pi * 6.3 * tgrid(dur)))[:, None]; trem = lvl(trem, -21)
            note('procedural: 72 BPM pulse under a D-minor pad with plucked figures'); return wet(scatter(out + trem[:len(out)], ev), 3.0, 0.35, 24)
        track('tension_pulse', tension, loop=True, title='Tension (procedural)', credit='generated by build_audio.py')

        def war_drums():
            g = rng(25); bpm = 104.0; beat = 60 / bpm; bars = 32; dur = bars * 4 * beat; s = beat / 4
            n = int(dur * SR); out = np.zeros((n, 2))
            big = lambda v=0: mix(thump(95 + v, 42, 0.7, 0.2, 0.25, v), (noise_band(0.12, 80, 900, v, 0.002, 0.1), 0.0, -12))
            tom = lambda f, v=0: mix(thump(f, f * 0.6, 0.3, 0.09, 0.3, v), (noise_band(0.05, 300, 2500, v, 0.001, 0.04), 0.0, -14))
            rim = lambda v=0: noise_band(0.05, 1500, 6000, v, 0.001, 0.04)
            ev = []
            pats = ['x..x..x.x..x..x.', 'x..x..x.x.x.x.xx', 'x.x...x.x..x.x..', 'x..x..x.x..xxxxx']
            toms = ['..t...t...t.tt..', '..t..t....t.t.t.', '.t..t..t.t..t...', '..tt..t...t.tttt']
            for b in range(bars):
                sect = (b // 8) % 4; p = pats[(b % 4 == 3) * 1 + (sect % 2) * 2 if b % 4 == 3 or sect % 2 else 0]; tp = toms[(b + sect) % 4]
                for i in range(16):
                    t0 = (b * 16 + i) * s
                    if p[i] == 'x': ev.append((big(i), t0, 0 if i == 0 else -3 - 2 * g.uniform(), 0.0))
                    if tp[i] == 't' and sect >= 1: ev.append((tom(150 + 30 * (i % 3), i), t0, -7 - 3 * g.uniform(), (i % 3 - 1) * 0.5))
                    if sect >= 2 and i % 2 == 0: ev.append((rim(i), t0, -17 - 3 * (i % 4 != 0), 0.4))
                if b % 4 == 0:
                    ch = [['D2', 'A2', 'D3'], ['Bb1', 'F2', 'Bb2'], ['C2', 'G2', 'C3'], ['D2', 'A2', 'F3']][(b // 4) % 4]
                    ev.append((sum(brass(H(x), 4 * beat * 3.6, 0.25, 1.2, 900) for x in ch), b * 4 * beat, -12, 0.0))
            note('procedural: 104 BPM war drums (synthesised taiko, toms, rims) with low brass chords'); return wet(scatter(out, ev), 1.8, 0.22, 25)
        track('war_drums', war_drums, loop=True, title='War Drums (procedural)', credit='generated by build_audio.py')

    moods = {
        'explore_calm': {'tracks': ['exploration', 'harvest_season'], 'gapMinS': 12, 'gapMaxS': 40, 'volumeDb': -3, 'fadeS': 3.0},
        'explore_tense': {'tracks': ['tension_pulse'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -4, 'fadeS': 2.5, 'layers': [{'track': 'dread_drone', 'minIntensity': 0.6, 'volumeDb': -10}]},
        'town': {'tracks': ['town_theme', 'market_day', 'rejoicing'], 'gapMinS': 10, 'gapMaxS': 30, 'volumeDb': -5, 'fadeS': 3.0},
        'tavern': {'tracks': ['old_tower_inn', 'tavern_tune', 'minstrel_dance', 'kings_feast'], 'gapMinS': 4, 'gapMaxS': 12, 'volumeDb': -6, 'fadeS': 2.5},
        'mystery': {'tracks': ['mystery_pad'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -4, 'fadeS': 4.0},
        'sacred': {'tracks': ['sacred_pad'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -5, 'fadeS': 4.0},
        'dread': {'tracks': ['dread_drone'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -3, 'fadeS': 4.0, 'layers': [{'track': 'tension_pulse', 'minIntensity': 0.7, 'volumeDb': -9}]},
        'combat': {'tracks': ['battle', 'war_drums'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -3, 'fadeS': 1.2, 'layers': [{'track': 'dread_drone', 'minIntensity': 0.65, 'volumeDb': -9}]},
        'combat_boss': {'tracks': ['war_drums'], 'gapMinS': 0, 'gapMaxS': 0, 'volumeDb': -1, 'fadeS': 1.0, 'layers': [{'track': 'dread_drone', 'minIntensity': 0.0, 'volumeDb': -6}]},
        'victory': {'tracks': ['victory'], 'once': True, 'then': 'previous', 'volumeDb': -3, 'fadeS': 0.8},
        'defeat': {'tracks': ['defeat', 'lament'], 'once': True, 'then': 'silence', 'volumeDb': -3, 'fadeS': 1.5},
        'title': {'tracks': ['bards_tale', 'lament'], 'gapMinS': 3, 'gapMaxS': 8, 'volumeDb': -2, 'fadeS': 2.0},
        'silence': {'tracks': [], 'fadeS': 3.0},
    }

    # ---- stingers: short composed phrases, rendered offline
    ST = {}
    if ONLY in (None, 'stingers', 'music'):
        H = note_hz
        def st(name, fn): ST[name] = {'file': emit('music/stingers/%s.ogg' % name, 'stinger', lambda: fade(trim(fn(), -42, 0.01, 0.1), 0.002, 0.25)), 'duckDb': -7}
        def arp(names, step, bright=0.8, dur=1.8): return mix(*[(pluck(H(n), dur, bright), i * step, -1.5 * (i % 2)) for i, n in enumerate(names)])
        def tag(s): note('procedural stinger: ' + s)
        def discovery():
            tag('rising harp arpeggio, D add9'); return reverb(mix(arp(['D4', 'F#4', 'A4', 'D5', 'E5', 'A5'], 0.09), (bell(H('A5'), 2.5, 1.8), 0.5, -14)), 2.4, 0.4, seed=1)
        def danger():
            tag('low brass cluster with timpani'); x = sum(brass(H(n), 1.7, 0.03, 1.0, 700) for n in ('D2', 'Eb2', 'A2', 'D3'))
            return reverb(mix((x, 0.0, -2), (thump(85, 40, 0.8, 0.25, 0.2), 0.0, 0), (thump(85, 40, 0.8, 0.25, 0.2), 0.32, -4), (stereo(pad([H('Eb4'), H('E4'), H('Bb4')], 2.0, 4, 1.8, 14, 1.2, 0.6, 3)).mean(axis=1), 0.2, -8)), 2.0, 0.3, seed=2)
        def quest():
            tag('horn call D-A-D over a major chord')
            call = mix((brass(H('D4'), 0.28, 0.02, 0.08, 1800), 0.0), (brass(H('D4'), 0.2, 0.02, 0.08, 1800), 0.3), (brass(H('A4'), 0.5, 0.02, 0.15, 2000), 0.52), (brass(H('D5'), 1.5, 0.03, 0.9, 2200), 1.05))
            return reverb(mix((call, 0.0, 0), (sum(brass(H(n), 1.9, 0.2, 1.0, 900) for n in ('D3', 'A3', 'F#4')), 1.0, -9), (arp(['D4', 'A4', 'D5', 'F#5'], 0.07), 1.05, -8)), 2.2, 0.35, seed=3)
        def level_up():
            tag('fast rising D major arpeggio into a bell chord')
            return reverb(mix(arp(['D4', 'F#4', 'A4', 'D5', 'F#5', 'A5', 'D6'], 0.065, 1.0), (bell(H('D5'), 3.0, 1.5), 0.46, -8), (bell(H('F#5'), 3.0, 1.5), 0.5, -10), (bell(H('A5'), 3.0, 1.5), 0.54, -10),
                              (shimmer([H('D6'), H('A6'), H('F#7')], 1.6, True, 4), 0.5, -16), (sum(brass(H(n), 2.0, 0.3, 1.2, 1000) for n in ('D3', 'A3')), 0.45, -12)), 2.6, 0.4, seed=4)
        def death():
            tag('low bell toll with a falling minor line')
            line = mix((pad([H('A3')], 1.6, 5, 1.6, 6, 0.3, 0.8, 1), 0.3), (pad([H('F3')], 1.6, 5, 1.6, 6, 0.3, 0.8, 2), 1.3), (pad([H('D3'), H('D2')], 3.0, 6, 1.5, 6, 0.4, 2.0, 3), 2.3))
            return reverb(mix((stereo(lp(bell(H('D3'), 4.5, 0.8), 2500)), 0.0, 0), (line, 0.0, -5), (stereo(thump(60, 28, 1.2, 0.35)), 0.0, -4)), 3.5, 0.45, seed=5)
        def roll_success():
            tag('two rising plucks, a fourth'); return reverb(mix((pluck(H('A4'), 0.9, 0.9), 0.0), (pluck(H('D5'), 1.1, 0.9), 0.11), (bell(H('D6'), 1.2, 2.0), 0.11, -16)), 1.2, 0.3, seed=6)
        def roll_failure():
            tag('two falling dull plucks, minor third'); return reverb(lp(mix((pluck(H('F3'), 0.9, 0.3), 0.0), (pluck(H('D3'), 1.2, 0.3), 0.14), (thump(70, 40, 0.3, 0.1), 0.14, -10)), 1500), 1.2, 0.3, seed=7)
        def crit():
            tag('reversed swell into a bright bell hit')
            sw = noise_band(0.45, 2500, 9000, 8, 0.42, 0.02)
            return reverb(mix((sw, 0.0, -10), (thump(110, 42, 0.5, 0.14, 0.4), 0.45, 0), (bell(H('D5'), 1.8, 1.2), 0.45, -4), (bell(H('A5'), 1.8, 1.2), 0.45, -7), (bell(H('D6'), 1.6, 1.2), 0.47, -9),
                              (noise_band(0.5, 4000, 11000, 9, 0.002, 0.45), 0.45, -14)), 1.8, 0.35, seed=8)
        for nm, fn in (('discovery', discovery), ('danger', danger), ('quest', quest), ('level_up', level_up), ('death', death), ('roll_success', roll_success), ('roll_failure', roll_failure), ('crit', crit)):
            st(nm, fn)
        ST['roll_success']['duckDb'] = -3; ST['roll_failure']['duckDb'] = -3; ST['crit']['duckDb'] = -4
    MUS.update({'version': 1, 'tracks': T, 'moods': moods, 'stingers': ST})

# =================================================================== main
def main():
    apath = os.path.join(OUT, 'analysis.json')
    old = json.load(open(apath)) if (ONLY and os.path.exists(apath)) else {}
    if ONLY in (None, 'sfx'):
        build_sfx()
        json.dump({'version': 1, 'note': 'Generated by _tools/build_audio.py. Paths are relative to res://assets/audio/.', 'sounds': SFX},
                  open(os.path.join(OUT, 'sfx.json'), 'w'), indent=1)
    if ONLY in (None, 'ambience'):
        build_ambience(); json.dump(AMB, open(os.path.join(OUT, 'ambience.json'), 'w'), indent=1)
    if ONLY in (None, 'music', 'stingers'):
        build_music()
        mp = os.path.join(OUT, 'music.json')
        if ONLY == 'stingers' and os.path.exists(mp):
            m = json.load(open(mp)); m['stingers'] = MUS['stingers']; MUS.clear(); MUS.update(m)
        json.dump(MUS, open(mp, 'w'), indent=1)
    old.update(ANALYSIS)
    # licences: one file per third-party pack actually used
    used = {}
    for rel, info in old.items():
        for s in info['sources']:
            used[s] = True
    lic_dir = os.path.join(OUT, 'licenses'); os.makedirs(lic_dir, exist_ok=True)
    packs = {}
    for s in used:
        parts = s.split('/')
        if parts[0] == 'kenney': key, lic = parts[1], os.path.join(TP, 'kenney', parts[1], 'License.txt')
        else: key, lic = parts[2], os.path.join(TP, parts[0], parts[1], parts[2], 'SOURCE.txt')
        packs.setdefault(key, {'licence': lic, 'files': 0, 'kind': parts[0]})['files'] += 1
    for key, p in packs.items():
        shutil.copyfile(p['licence'], os.path.join(lic_dir, ('kenney-' if p['kind'] == 'kenney' else 'oga-') + key + '.txt'))
    json.dump({'files': old, 'packs': {k: {'sourceFilesUsed': v['files'], 'kind': v['kind']} for k, v in sorted(packs.items())}}, open(apath, 'w'), indent=1)
    tot = sum(v['bytes'] for v in old.values())
    print('files: %d  total: %.1f MB  packs: %d' % (len(old), tot / 1e6, len(packs)))
    bad = [(k, v['peakDb']) for k, v in old.items() if v['peakDb'] > -0.3]
    print('peaks above -0.3 dBFS:', bad)

if __name__ == '__main__':
    main()
