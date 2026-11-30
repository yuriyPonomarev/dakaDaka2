"""Attack and damage cues, rebuilt (owner request, 30 Nov 2026: the previous ones were disliked).

Cues: Swing, BluntSwing (attacks), Impact, BluntImpact, Stab (a hit landing on a body), Hurt (the player taking damage),
EnemyHurt (an enemy taking damage). Three variants each, 48 kHz mono, same filenames and Unity GUIDs as before.

Why the old ones fell flat: the recorded air passes were single 0.1 s takes, several of them dominated by the wind pop
of the blade passing the microphone; the hits were whole one-second recordings with their room; the voices were picked
from takes of uneven loudness, the enemy ones high yelps. Nothing was compressed, so they sat under the music.

Each cue is now layered the way game Foley is built, from the committed CC0 originals in SourceArt/Audio/RecordedFoley
(see LICENSES.md there) plus a few designed layers, then compressed and lightly saturated so it reads in a fight:
  Swing        a swept band of air (rises to the blade's pass, falls away), a recorded dagger pass with its wind pop
               filtered off, a breath of cloth for the body
  BluntSwing   the same, lower and longer, with a low 'whoom', recorded axe passes and a leather creak
  Impact       the recorded body hit cut to its transient, the same hit an octave and a bit down for weight, a short
               bright slice
  BluntImpact  heavier: the hit further down, a recorded crunch, less slice
  Stab         tighter: a smaller hit with a recorded blade scrape and a narrow slice
  Hurt         one performer's short pained grunts (unchanged pitch, as recorded), evened out, over a dull body thud
  EnemyHurt    a different, lower performer, cut short and slightly roughened, over a body thud

Requires numpy and PyAV (pip install av) to read the flac/wav originals. Deterministic.

python Tools/Audio/build_combat_sfx.py
"""
import json
from pathlib import Path

import av
import numpy as np

from sfx_dsp import (RATE, SFX, bell_eq, compress, end_fade, highpass, lowpass, place, saturate, swept_bandpass,
                     t_axis, write)

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / 'SourceArt/Audio/RecordedFoley'
_cache = {}


def load(rel):
    if rel not in _cache:
        c = av.open(str(SRC / rel))
        rs = av.AudioResampler(format='flt', layout='mono', rate=RATE)
        out = []
        for f in c.decode(audio=0):
            for g in rs.resample(f): out.append(g.to_ndarray().reshape(-1))
        for g in rs.resample(None): out.append(g.to_ndarray().reshape(-1))
        c.close()
        x = np.concatenate(out).astype(np.float64)
        _cache[rel] = x - np.mean(x)
    return _cache[rel]


def window(x, start, end, fade=.004):
    seg = x[int(start * RATE):int(end * RATE)].copy()
    f = max(1, int(fade * RATE))
    seg[:f] *= np.linspace(0, 1, f)
    seg[-f:] *= np.linspace(1, 0, f)
    return seg


def norm(x):
    return x / (np.max(np.abs(x)) + 1e-12)


def transient(x, before=.012, after=.32):
    """The strongest moment of a recording and what follows it (drops the lead-in and most of the room)."""
    env = np.convolve(np.abs(x), np.ones(96) / 96, 'same')
    p = int(np.argmax(env))
    seg = x[max(0, p - int(before * RATE)):p + int(after * RATE)].copy()
    seg[:int(.002 * RATE)] *= np.linspace(0, 1, int(.002 * RATE))
    seg *= end_fade(len(seg), after * .6)
    return seg


def repitch(x, factor):
    """Play back slower (factor < 1: lower and longer), like a varispeed tape."""
    n = int(len(x) / factor)
    return np.interp(np.arange(n) * factor, np.arange(len(x)), x)


def voice_cut(x, start, end):
    seg = window(x, start, end, .006)
    return seg * end_fade(len(seg), min(.12, (end - start) * .35))


def air(seconds, lo, peak_hz, hi_end, peak_at, rng, q=1.6):
    """A blade's air: noise through a band that rises to the pass and falls away, loudest at the pass."""
    t = t_axis(seconds)
    rise = np.clip(t / (seconds * peak_at), 0, 1)
    fall = np.clip((t - seconds * peak_at) / (seconds * (1 - peak_at)), 0, 1)
    centre = np.where(t < seconds * peak_at, lo * (peak_hz / lo) ** (rise ** 1.4), peak_hz * (hi_end / peak_hz) ** (fall ** .8))
    noise = rng.normal(0, 1, len(t))
    body = swept_bandpass(noise, centre, q)
    edge = swept_bandpass(rng.normal(0, 1, len(t)), centre * 2.3, q * 1.4)
    env = np.where(t < seconds * peak_at, rise ** 2.2, np.exp(-4.5 * fall)) * end_fade(len(t), seconds * .25)
    return (norm(body) + .35 * norm(edge)) * env


def slice_layer(rng, centre=5000, seconds=.07, decay=.016):
    t = t_axis(seconds)
    s = swept_bandpass(rng.normal(0, 1, len(t)), centre * (1 - .4 * np.clip(t / seconds, 0, 1)), 2.2)
    return norm(s) * np.exp(-t / decay) * np.minimum(1, t / .0008)


def punch(sig, tau, hold=.012):
    """An impact's shape: full for the first moment, then a clean exponential fall."""
    t = np.arange(len(sig)) / RATE
    return sig * np.exp(-np.maximum(0, t - hold) / tau)


def master(sig, hp=60, threshold=.3, ratio=3.5, drive=1.3, peak=.8):
    sig = highpass(sig, hp)
    sig = norm(sig)
    sig = compress(sig, threshold, ratio, .001, .06)
    sig = saturate(norm(sig) * .95, drive)
    n = len(sig)
    sig *= np.minimum(1, np.arange(n) / (.0015 * RATE))
    sig *= end_fade(n, min(.06, n / RATE * .2))
    sig[0] = sig[-1] = 0.0
    return norm(sig) * peak


def hit(i):
    return load(f'independent-hits/hits/hit{i:02}.mp3.flac')


CLOTH = 'wareya-foley/foley - clothes.wav'
TAKE = 37800 / 44100   # the Wareya recordings are evenly spaced takes


def cloth(take, length=.3):
    return highpass(window(load(CLOTH), take * TAKE, take * TAKE + length), 220)


def swing(v):
    rng = np.random.default_rng(500 + v)
    seconds, peak_at, peak_hz = [(.36, .45, 2400), (.40, .5, 2800), (.44, .42, 2100)][v]
    out = np.zeros(int((seconds + .05) * RATE))
    place(out, air(seconds, 450, peak_hz, 900, peak_at, rng), 0)
    dagger = highpass(window(load('medieval-2/Dagger Swing.wav'), *[(0.98, 1.18), (1.51, 1.72), (2.58, 2.82)][v]), 500)
    place(out, .55 * norm(dagger), max(0, seconds * peak_at - .06))
    place(out, .14 * norm(cloth(v, .25)), 0)
    return master(out, hp=180, threshold=.35, ratio=3, drive=1.2, peak=.63)


def blunt_swing(v):
    rng = np.random.default_rng(600 + v)
    seconds, peak_at = [(.52, .5), (.58, .55), (.5, .45)][v]
    out = np.zeros(int((seconds + .06) * RATE))
    place(out, air(seconds, 180, 950, 320, peak_at, rng, q=1.1), 0)
    t = t_axis(seconds)
    whoom = lowpass(rng.normal(0, 1, len(t)), 170) * np.exp(-((t - seconds * peak_at) / (seconds * .22)) ** 2)
    place(out, .7 * norm(whoom), 0)
    axe = highpass(window(load('medieval-2/Axe Swing.wav'), *[(1.55, 1.86), (2.44, 2.70), (5.16, 5.42)][v]), 160)
    place(out, .5 * norm(axe), max(0, seconds * peak_at - .1))
    creak = highpass(window(load(f'vehicle-weapons/sfx/quiver-leather-squeeze-{(1, 2, 4)[v]:02}.wav'), 0, .3), 300)
    place(out, .12 * norm(creak), 0)
    return master(out, hp=50, threshold=.35, ratio=3, drive=1.25, peak=.63)


def impact(v):
    rng = np.random.default_rng(700 + v)
    h = transient(hit([2, 7, 9][v]), after=.3)
    out = np.zeros(int(.4 * RATE))
    place(out, norm(h), .002)
    place(out, .8 * norm(lowpass(repitch(h, .58), 260)), 0)
    place(out, .3 * slice_layer(rng, [5200, 4600, 5800][v]), .0)
    return master(punch(out, .085), hp=45, threshold=.5, ratio=2.5, drive=1.4, peak=.82)


def blunt_impact(v):
    rng = np.random.default_rng(800 + v)
    h = transient(hit([1, 5, 7][v]), after=.34)
    out = np.zeros(int(.5 * RATE))
    place(out, .9 * norm(h), .002)
    place(out, 1.0 * norm(lowpass(repitch(h, .45), 200)), 0)
    crunch = transient(window(load('wareya-foley/foley - crunchy impacts.wav'), (v + 3) * TAKE, (v + 4) * TAKE), .005, .22)
    place(out, .3 * norm(highpass(crunch, 400)), .004)
    place(out, .1 * slice_layer(rng, 2600, .05, .012), 0)
    return master(punch(out, .12, .02), hp=40, threshold=.45, ratio=3, drive=1.5, peak=.82)


def stab(v):
    rng = np.random.default_rng(900 + v)
    h = transient(hit([4, 10, 11][v]), after=.24)
    out = np.zeros(int(.32 * RATE))
    place(out, norm(h), .004)
    place(out, .5 * norm(lowpass(repitch(h, .7), 300)), .002)
    scrape = highpass(window(load(f'vehicle-weapons/sfx/knife-sheathe-{v + 1:02}.wav'), 0, .16), 1500)
    place(out, .3 * norm(scrape) * end_fade(len(scrape), .08), 0)
    place(out, .35 * slice_layer(rng, [6500, 6000, 7000][v], .05, .01), 0)
    return master(punch(out, .065), hp=60, threshold=.5, ratio=2.5, drive=1.3, peak=.82)


def body_thud(rng, i, factor=.5, gain=.35):
    return gain * norm(lowpass(repitch(transient(hit(i), after=.2), factor), 170))


def hurt(v):
    rng = np.random.default_rng(1100 + v)
    name, start, end = [('3grunt1', .53, .88), ('3yell3', .25, .58), ('3yell4', .22, .64)][v]
    g = voice_cut(load(f'hael-voices/yelling sounds/{name}.wav'), start, end)
    g = bell_eq(highpass(g, 110), 2600, 3, 1.2)   # a little presence so it cuts through combat
    out = np.zeros(len(g) + int(.04 * RATE))
    place(out, norm(g), .02)
    place(out, body_thud(rng, [6, 2, 9][v]), 0)
    place(out, .08 * norm(cloth(v + 3, .2)), 0)
    return master(out, hp=90, threshold=.4, ratio=2.5, drive=1.15, peak=.7)


def enemy_hurt(v):
    rng = np.random.default_rng(1200 + v)
    name, start, end = [('2yell1', .43, .80), ('2yell9', .31, .74), ('2yell11', .35, .80)][v]
    g = voice_cut(load(f'hael-voices/yelling sounds/{name}.wav'), start, end)
    g = bell_eq(highpass(g, 100), 1800, 2.5, 1.4)
    out = np.zeros(len(g) + int(.04 * RATE))
    place(out, norm(g), .02)
    place(out, body_thud(rng, [10, 1, 5][v], .45, .4), 0)
    return master(out, hp=80, threshold=.4, ratio=2.5, drive=1.5, peak=.7)


CUES = {'Swing': swing, 'BluntSwing': blunt_swing, 'Impact': impact, 'BluntImpact': blunt_impact, 'Stab': stab,
        'Hurt': hurt, 'EnemyHurt': enemy_hurt}

if __name__ == '__main__':
    report = {}
    for cue, build in CUES.items():
        for v in range(3):
            sig = build(v)
            path = SFX / f'{cue}_{v + 1:02d}.wav'
            write(path, sig)
            report[path.name] = dict(seconds=round(len(sig) / RATE, 3), rms=round(float(np.sqrt(np.mean(sig ** 2))), 3),
                                     peak=round(float(np.max(np.abs(sig))), 3))
            print(path.name, report[path.name])
