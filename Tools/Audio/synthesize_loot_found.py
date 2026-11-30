"""Loot search 'item found' cues, one per rarity tier (LootFound<Tier>_01..02.wav), original synthesis.

Owner request (30 Nov 2026, second pass): the find sounds climb in ceremony with rarity. Tiers follow the item colours:
common (white, poor shares it), uncommon (green), rare (blue), epic (purple), legendary (orange), unique (red).

Every tier keeps the key of D (the dungeon music is in D minor) and adds to the one below it, so a better find is heard
before it is read:
  Plain      a soft lute pluck on D with a wooden touch, dry and short
  Uncommon   two rising plucks (D, A) and a faint glockenspiel answer
  Rare       a bright major arpeggio on the harp with a glockenspiel sparkle and a little room
  Epic       a modal harp run with celesta, a sung chord swelling under it, a larger room
  Legendary  a timpani stroke, a brass D major chord swelling in, a rising glockenspiel run and choir
  Unique     a deep double stroke, brass moving Bb -> D major (a heroic cadence), full choir, cymbal swell and a cascade

Each tier is longer and louder than the one before. Variant 2 of each tier changes the voicing and rhythm, not the key.
Deterministic: the same files on every run.

python Tools/Audio/synthesize_loot_found.py
"""
import numpy as np

from sfx_dsp import (RATE, SFX, brass, celesta, choir, finish, glock, highpass, lowpass, noise_swell, note, place,
                     pluck, room, t_axis, timpani, trim_tail, write)

TIERS = ('Plain', 'Uncommon', 'Rare', 'Epic', 'Legendary', 'Unique')
PEAKS = (.42, .52, .62, .72, .82, .9)


def wood_touch(rng, seconds=.08):
    t = t_axis(seconds)
    burst = lowpass(rng.normal(0, 1, len(t)), 1800) * np.exp(-t / .006)
    body = np.sin(2 * np.pi * 210 * t) * np.exp(-t / .03)
    return .6 * burst / (np.max(np.abs(burst)) + 1e-9) + .5 * body


def plain(rng, v):
    out = np.zeros(int(.55 * RATE))
    place(out, .5 * wood_touch(rng), 0)
    place(out, pluck(note('D4' if v == 0 else 'A3'), .5, rng, brightness=.35, decay=.994), .005)
    return room(out, .5, .12, 3500, seed=11)


def uncommon(rng, v):
    out = np.zeros(int(.8 * RATE))
    a, b = ('D4', 'A4') if v == 0 else ('A3', 'D4')
    place(out, .4 * wood_touch(rng), 0)
    place(out, pluck(note(a), .6, rng, .45), .005)
    place(out, pluck(note(b), .7, rng, .5), .075)
    place(out, .22 * glock(note('A5' if v == 0 else 'D6'), .6, rng, .8), .08)
    return room(out, .7, .16, 4500, seed=12)


def rare(rng, v):
    out = np.zeros(int(1.1 * RATE))
    run = ['D4', 'F#4', 'A4', 'D5'] if v == 0 else ['A3', 'D4', 'F#4', 'A4']
    for i, n in enumerate(run):
        place(out, (.7 + .1 * i) * pluck(note(n), .9 - .1 * i, rng, .6, .996), .055 * i)
    place(out, .35 * glock(note('D6' if v == 0 else 'A5'), .9, rng, 1.0), .2)
    place(out, .2 * glock(note('F#6' if v == 0 else 'D6'), .7, rng, .9), .26)
    return room(out, .9, .2, 5500, seed=13)


def epic(rng, v):
    out = np.zeros(int(1.6 * RATE))
    run = ['D4', 'E4', 'F4', 'A4', 'D5'] if v == 0 else ['A3', 'D4', 'F4', 'G4', 'A4']
    for i, n in enumerate(run):
        place(out, (.6 + .08 * i) * pluck(note(n), 1.1 - .1 * i, rng, .65, .997), .05 * i)
    for i, n in enumerate(['A5', 'D6', 'F6'] if v == 0 else ['F5', 'A5', 'D6']):
        place(out, .3 * celesta(note(n), 1.0, rng), .26 + .07 * i)
    pad = np.zeros_like(out)
    for n in ['D3', 'A3', 'D4', 'F4']:
        place(pad, choir(note(n), 1.35, rng, attack=.35), .05)
    place(out, .22 * pad / (np.max(np.abs(pad)) + 1e-9), 0)
    return room(out, 1.4, .3, 5000, seed=14)


def legendary(rng, v):
    out = np.zeros(int(2.2 * RATE))
    place(out, .6 * timpani(note('D2'), 1.8, rng), 0)
    chord = ['D3', 'A3', 'D4', 'F#4'] if v == 0 else ['A2', 'D3', 'F#3', 'A3', 'D4']
    horns = np.zeros_like(out)
    for i, n in enumerate(chord):
        place(horns, brass(note(n), 1.8, rng, swell=.16, brightness=.95), .02 + .015 * i)
    place(out, .55 * horns / (np.max(np.abs(horns)) + 1e-9), 0)
    voices = np.zeros_like(out)
    for n in ['D4', 'F#4', 'A4']:
        place(voices, choir(note(n), 1.7, rng, attack=.3), .12)
    place(out, .25 * voices / (np.max(np.abs(voices)) + 1e-9), 0)
    run = ['D5', 'F#5', 'A5', 'D6'] if v == 0 else ['A5', 'D6', 'F#6', 'A6']
    for i, n in enumerate(run):
        place(out, (.25 + .05 * i) * glock(note(n), 1.0, rng, 1.0), .14 + .06 * i)
    return room(out, 1.8, .32, 6000, seed=15)


def unique(rng, v):
    out = np.zeros(int(2.9 * RATE))
    # a deep double stroke: low timpani and a lower boom under it
    place(out, .7 * timpani(note('D2'), 2.2, rng, 1.2), 0)
    place(out, .3 * lowpass(timpani(note('D1'), 2.2, rng, .6), 200), 0)
    place(out, .5 * timpani(note('A1'), 1.8, rng), .16 if v == 0 else .12)
    # brass: Bb major, then D major (bVI -> I)
    horns = np.zeros_like(out)
    first = ['Bb2', 'F3', 'Bb3', 'D4'] if v == 0 else ['Bb2', 'D3', 'F3', 'Bb3']
    second = ['D3', 'A3', 'D4', 'F#4', 'A4'] if v == 0 else ['D3', 'F#3', 'A3', 'D4', 'F#4']
    for i, n in enumerate(first):
        place(horns, brass(note(n), .46, rng, swell=.08, brightness=.9), .02 + .01 * i)
    for i, n in enumerate(second):
        place(horns, brass(note(n), 2.3, rng, swell=.12, brightness=1.0), .40 + .012 * i)
    place(out, .6 * horns / (np.max(np.abs(horns)) + 1e-9), 0)
    voices = np.zeros_like(out)
    for n in ['D3', 'A3', 'D4', 'F#4', 'A4']:
        place(voices, choir(note(n), 2.3, rng, attack=.25), .4)
    place(out, .3 * voices / (np.max(np.abs(voices)) + 1e-9), 0)
    # a cymbal swell into the second chord, then a falling glockenspiel cascade over it
    place(out, .18 * noise_swell(.75, 1500, 7000, rng, rise=.55), .0)
    cascade = ['D7', 'A6', 'F#6', 'D6', 'A5', 'F#5', 'D5'] if v == 0 else ['A6', 'F#6', 'D6', 'A5', 'F#5', 'D5']
    for i, n in enumerate(cascade):
        place(out, .2 * glock(note(n), 1.2, rng, 1.0), .45 + .055 * i)
    place(out, .3 * glock(note('D6'), 1.6, rng, 1.2), .42)
    return room(out, 2.2, .35, 6500, seed=16)


BUILDERS = (plain, uncommon, rare, epic, legendary, unique)


def cue(tier, variant):
    rng = np.random.default_rng(1000 * tier + variant)
    sig = BUILDERS[tier](rng, variant)
    sig = highpass(sig, 45)
    return finish(trim_tail(sig, -58), PEAKS[tier], fade_out=.08 + .04 * tier)


if __name__ == '__main__':
    SFX.mkdir(parents=True, exist_ok=True)
    for tier, name in enumerate(TIERS):
        for variant in range(2):
            path = SFX / f'LootFound{name}_{variant + 1:02d}.wav'
            sig = cue(tier, variant)
            write(path, sig)
            print(f'wrote {path.name}  {len(sig) / RATE:.2f}s  rms {np.sqrt(np.mean(sig ** 2)):.3f}')
