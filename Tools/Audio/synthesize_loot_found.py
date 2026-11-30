"""Loot search 'item found' cues, one per rarity tier (LootFound<Tier>_01..02.wav), original synthesis.

Owner request (30 Nov 2026, second pass; third pass: winds instead of plucked strings; fourth pass: short tails
below epic so finds in a row do not pile up, articulated and doubled low tiers): the find sounds climb in ceremony with rarity. Tiers follow the item colours:
common (white, poor shares it), uncommon (green), rare (blue), epic (purple), legendary (orange), unique (red).

Every tier keeps the key of D (the dungeon music is in D minor) and adds to the one below it, so a better find is heard
before it is read:
  Plain      one short articulated note: flute doubled an octave down by clarinet, sliding up into pitch
  Uncommon   a flute grace note into the fifth, clarinet underneath, a faint glockenspiel answer
  Rare       a quick flute run ringing on into a D major chord over horn and clarinet, a glockenspiel sparkle
  Epic       a clarinet run up the D minor mode, flutes above it, horns and a sung chord under it, celesta
  Legendary  a timpani stroke, a brass D major chord swelling in, a rising glockenspiel run and choir
  Unique     a deep double stroke, brass moving Bb -> D major (a heroic cadence), full choir, cymbal swell and a cascade

Each tier is longer and louder than the one before. A shared finish keeps them from sounding flat (owner, 30 Nov 2026):
a slow chorus for movement, warmth and air in the EQ, early reflections and a hall that grow with rarity, a faint
octave-up shimmer on the room from epic up, and gentle glue compression. Variant 2 of each tier changes the voicing and rhythm, not the key.
Deterministic: the same files on every run.

python Tools/Audio/synthesize_loot_found.py
"""
import numpy as np

from sfx_dsp import (RATE, SFX, bell_eq, brass, celesta, choir, clarinet, compress, finish, flute, glock, highpass, horn,
                     lowpass, noise_swell, note, place, room, saturate, t_axis, timpani, trim_tail, write)

TIERS = ('Plain', 'Uncommon', 'Rare', 'Epic', 'Legendary', 'Unique')
PEAKS = (.42, .52, .62, .72, .82, .9)
TARGET_RMS = (.055, .08, .105, .135, .16, .185)


def wood_touch(rng, seconds=.08):
    t = t_axis(seconds)
    burst = lowpass(rng.normal(0, 1, len(t)), 1800) * np.exp(-t / .006)
    body = np.sin(2 * np.pi * 210 * t) * np.exp(-t / .03)
    return .6 * burst / (np.max(np.abs(burst)) + 1e-9) + .5 * body


def plain(rng, v):
    # A short, articulated note: flute doubled an octave down by a soft clarinet, sliding up into pitch.
    out = np.zeros(int(.4 * RATE))
    n = note('A4' if v == 0 else 'D5')
    place(out, .3 * wood_touch(rng), 0)
    place(out, flute(n, .2, rng, attack=.012, release=.12, scoop=40, accent=.5), .004)
    place(out, .4 * clarinet(n / 2, .2, rng, attack=.015, release=.12, accent=.5), .004)
    return out


def uncommon(rng, v):
    out = np.zeros(int(.55 * RATE))
    a, b = ('D5', 'A5') if v == 0 else ('A4', 'D5')
    place(out, .25 * wood_touch(rng), 0)
    place(out, .7 * flute(note(a), .1, rng, attack=.01, release=.05, accent=.4), .004)
    place(out, flute(note(b), .3, rng, attack=.015, release=.18, scoop=30, accent=.5), .09)
    place(out, .45 * clarinet(note(b) / 2, .3, rng, attack=.02, release=.18, accent=.4), .09)
    place(out, .2 * glock(note('A6' if v == 0 else 'D6'), .35, rng, .9), .1)
    return out


def rare(rng, v):
    out = np.zeros(int(.8 * RATE))
    run = ['D5', 'F#5', 'A5', 'D6'] if v == 0 else ['A4', 'D5', 'F#5', 'A5']
    for i, n in enumerate(run):   # a quick flute run whose notes ring on into a chord, then let go together
        place(out, (.5 + .08 * i) * flute(note(n), .55 - .06 * i, rng, attack=.012, release=.25, voices=2, scoop=25, accent=.45), .055 * i)
    place(out, .4 * horn(note('D4' if v == 0 else 'A3'), .6, rng, swell=.05), 0)
    place(out, .35 * clarinet(note('A4' if v == 0 else 'F#4'), .55, rng, attack=.03, release=.25, accent=.3), .1)
    place(out, .3 * glock(note('D7' if v == 0 else 'A6'), .5, rng, 1.0), .2)
    return out


def epic(rng, v):
    out = np.zeros(int(1.25 * RATE))
    run = ['D4', 'E4', 'F4', 'A4', 'D5'] if v == 0 else ['A3', 'D4', 'F4', 'G4', 'A4']
    for i, n in enumerate(run):   # a clarinet run up the mode, the last note held
        last = i == len(run) - 1
        place(out, (.6 + .06 * i) * clarinet(note(n), .8 if last else .13, rng, attack=.015, release=.35 if last else .05,
                                             accent=.35 if last else .2), .065 * i)
    top = ['A5', 'D6'] if v == 0 else ['F5', 'A5']
    for i, n in enumerate(top):
        place(out, .35 * flute(note(n), .7 - .15 * i, rng, attack=.03, release=.3, voices=2, accent=.3), .33 + .08 * i)
    horns = np.zeros_like(out)
    for n in ['D3', 'A3', 'F4']:
        place(horns, horn(note(n), .95, rng, swell=.18), .05)
    place(out, .3 * horns / (np.max(np.abs(horns)) + 1e-9), 0)
    for i, n in enumerate(['A6', 'D7'] if v == 0 else ['F6', 'A6']):
        place(out, .18 * celesta(note(n), .7, rng), .37 + .08 * i)
    pad = np.zeros_like(out)
    for n in ['D3', 'A3', 'D4', 'F4']:
        place(pad, choir(note(n), 1.0, rng, attack=.3), .08)
    place(out, .15 * pad / (np.max(np.abs(pad)) + 1e-9), 0)
    return out


def legendary(rng, v):
    out = np.zeros(int(2.2 * RATE))
    place(out, .6 * timpani(note('D2'), 1.3, rng), 0)
    chord = ['D3', 'A3', 'D4', 'F#4'] if v == 0 else ['A2', 'D3', 'F#3', 'A3', 'D4']
    horns = np.zeros_like(out)
    for i, n in enumerate(chord):
        place(horns, brass(note(n), 1.3, rng, swell=.14, brightness=.95), .02 + .015 * i)
    place(out, .55 * horns / (np.max(np.abs(horns)) + 1e-9), 0)
    voices = np.zeros_like(out)
    for n in ['D4', 'F#4', 'A4']:
        place(voices, choir(note(n), 1.2, rng, attack=.25), .12)
    place(out, .25 * voices / (np.max(np.abs(voices)) + 1e-9), 0)
    run = ['D5', 'F#5', 'A5', 'D6'] if v == 0 else ['A5', 'D6', 'F#6', 'A6']
    for i, n in enumerate(run):
        place(out, (.25 + .05 * i) * glock(note(n), .8, rng, 1.0), .14 + .06 * i)
    return out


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
        place(horns, brass(note(n), 1.7, rng, swell=.12, brightness=1.0), .40 + .012 * i)
    place(out, .6 * horns / (np.max(np.abs(horns)) + 1e-9), 0)
    voices = np.zeros_like(out)
    for n in ['D3', 'A3', 'D4', 'F#4', 'A4']:
        place(voices, choir(note(n), 1.7, rng, attack=.25), .4)
    place(out, .3 * voices / (np.max(np.abs(voices)) + 1e-9), 0)
    # a cymbal swell into the second chord, then a falling glockenspiel cascade over it
    place(out, .18 * noise_swell(.75, 1500, 7000, rng, rise=.55), .0)
    cascade = ['D7', 'A6', 'F#6', 'D6', 'A5', 'F#5', 'D5'] if v == 0 else ['A6', 'F#6', 'D6', 'A5', 'F#5', 'D5']
    for i, n in enumerate(cascade):
        place(out, .2 * glock(note(n), 1.2, rng, 1.0), .45 + .055 * i)
    place(out, .3 * glock(note('D6'), 1.6, rng, 1.2), .42)
    return out


BUILDERS = (plain, uncommon, rare, epic, legendary, unique)


def chorus(x, rng, depth_ms=2.5, base_ms=14, rate_hz=.8, voices=2, mix=.45):
    """Slowly drifting delayed copies: the dry tone gains movement and width of sound (still mono)."""
    n = len(x)
    idx = np.arange(n)
    out = x.copy()
    for v in range(voices):
        lfo = np.sin(2 * np.pi * rate_hz * (1 + .27 * v) * idx / RATE + rng.uniform(0, 6.28))
        delay = (base_ms + 4 * v + depth_ms * lfo) * RATE / 1000
        out += mix / voices * np.interp(idx - delay, idx, x, left=0.0)
    return out


def early_reflections(x, taps=((.011, .32), (.017, .26), (.023, .2), (.031, .16), (.043, .12), (.058, .08))):
    """A few distinct first echoes off near stone: the cue sits in a place instead of in front of the ear."""
    out = np.zeros(len(x) + int(.07 * RATE))
    out[:len(x)] += x
    dark = lowpass(x, 5000)
    for at, gain in taps:
        place(out, gain * dark, at)
    return out


def shimmer(x, seconds, seed):
    """The room's tail an octave up, faint: the glow over the epic and better finds."""
    up = np.interp(np.arange(len(x) // 2) * 2.0, np.arange(len(x)), x)
    tail = room(up, seconds, 1.0, 9000, seed=seed) - np.pad(up, (0, int(seconds * RATE) - 1))
    return highpass(tail, 1200)


# Per tier: chorus mix, hall seconds, hall wet, shimmer gain, warmth dB, air dB. More space and glow as rarity rises.
# Owner, 30 Nov 2026: finds in a row must not pile into a cacophony, so the rooms are short below epic.
POLISH = [(.3, .35, .2, 0., 2.5, 2.5), (.35, .45, .24, 0., 2.5, 3.), (.4, .6, .28, 0., 2.5, 3.),
          (.45, 1.1, .34, .1, 2.5, 3.), (.4, 1.6, .4, .12, 3., 3.5), (.4, 2.1, .45, .14, 3., 3.5)]


def polish(sig, tier, rng):
    mix, hall, wet, glow, warmth, air = POLISH[tier]
    sig = chorus(sig, rng, mix=mix)
    sig = bell_eq(sig, 220, warmth, 1.6)          # body
    sig = bell_eq(sig, 480, -2.0, 1.0)            # clear the boxy middle
    sig = bell_eq(sig, 3200, 1.5, 1.2)            # presence
    sig = bell_eq(sig, 10000, air, 1.8)           # air
    sig = early_reflections(sig)
    wet_sig = room(sig, hall, wet, 6500, seed=60 + tier, predelay=.025)
    if glow:
        sh = shimmer(sig, hall, 70 + tier)
        wet_sig[:len(sh)] += glow * sh * np.max(np.abs(sig)) / (np.max(np.abs(sh)) + 1e-12)
    sig = wet_sig / (np.max(np.abs(wet_sig)) + 1e-12)
    sig = compress(sig, .45, 2.0, .01, .15)       # glue: the quiet tail and the strike sit closer together
    return saturate(sig / (np.max(np.abs(sig)) + 1e-12), 1.1)


def cue(tier, variant):
    rng = np.random.default_rng(1000 * tier + variant)
    sig = BUILDERS[tier](rng, variant)
    sig = polish(sig, tier, rng)
    sig = highpass(sig, 45)
    sig = finish(trim_tail(sig, -48 if tier < 3 else -55), PEAKS[tier], fade_out=.05 + .04 * tier)
    # Loudness climbs with rarity: scale to the tier's RMS, never above a .92 peak.
    rms = np.sqrt(np.mean(sig ** 2))
    return sig * min(TARGET_RMS[tier] / rms, .92 / np.max(np.abs(sig)))


if __name__ == '__main__':
    SFX.mkdir(parents=True, exist_ok=True)
    for tier, name in enumerate(TIERS):
        for variant in range(2):
            path = SFX / f'LootFound{name}_{variant + 1:02d}.wav'
            sig = cue(tier, variant)
            write(path, sig)
            print(f'wrote {path.name}  {len(sig) / RATE:.2f}s  rms {np.sqrt(np.mean(sig ** 2)):.3f}')
