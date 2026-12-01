"""Chest opening cues, one per chest kind (ChestOpen<Kind>_01..03.wav), original synthesis.

Owner request (30 Nov 2026): the new low-poly chests open with a light animation and a sound. Each kind sounds like what
it is made of, and the timing follows the lid motion (ChestLidMotion: a latch hitch, a 0.75 s eased swing, a small settle):
  Supply    pine crate: an iron hasp flips, a short dry creak, the light lid knocks against its stop
  Ember     oak and brass: a key turns in two clicks, the latch clanks, a heavy creak with a thin iron hinge squeal, a low thump
  Sealed    chained reliquary: chains slide and rattle, the padlock drops open, a deep grinding creak over a low ember breath,
            a heavy settle
  Jeweler   small walnut casket: a tiny brass clasp, a smooth little hinge squeak, a soft cushioned tap and a faint glint
Physical sketches: stick-slip impulse trains through wood-body resonances for creaks, modal partials for metal, filtered
noise for chains and breath, a small stone room on everything. Variants 2 and 3 change seeds and timing, not character.
Deterministic: the same files on every run. 48 kHz mono, written into Resources/Emberdelve/Audio/Sfx.

python Tools/Audio/synthesize_chest_open.py
"""
import numpy as np

from sfx_dsp import (RATE, SFX, glock, highpass, lowpass, modal, note, place, room, t_axis, trim_tail, finish, write)


def resonate(x, freqs, q=18.0, gains=None):
    """A wood body: a bank of two-pole resonators driven by x."""
    out = np.zeros_like(x)
    gains = gains or [1.0] * len(freqs)
    for f, g in zip(freqs, gains):
        w = 2 * np.pi * f / RATE
        r = np.exp(-w / (2 * q))
        a1, a2 = 2 * r * np.cos(w), -r * r
        y1 = y2 = 0.0
        y = np.empty_like(x)
        for i, v in enumerate(x):
            y0 = v + a1 * y1 + a2 * y2
            y[i] = y0
            y2, y1 = y1, y0
        out += g * y / (np.max(np.abs(y)) + 1e-12)
    return out


def creak(seconds, rate_from, rate_to, body, rng, jitter=.25, q=14.0, swell=.25):
    """Stick-slip friction: an irregular impulse train whose rate climbs, through the body's resonances."""
    n = int(seconds * RATE)
    x = np.zeros(n)
    t = 0.0
    while t < seconds:
        u = t / seconds
        rate = rate_from + (rate_to - rate_from) * u
        i = int(t * RATE)
        if i < n:
            x[i] += rng.uniform(.5, 1.0)
        t += (1.0 / rate) * rng.uniform(1 - jitter, 1 + jitter)
    env = np.sin(np.clip(np.arange(n) / n, 0, 1) * np.pi) ** swell
    return resonate(x, body, q) * env


def clank(f, seconds, rng, strike=1.0, bright=1.0):
    partials = [(1.0, 1.0, .09), (2.76, .6 * bright, .05), (5.40, .35 * bright, .03), (8.93, .2 * bright, .018), (13.3, .1 * bright, .01)]
    hit = modal(f, seconds, partials, rng, strike)
    burst = highpass(rng.normal(0, 1, int(.012 * RATE)), 2500) * np.exp(-np.arange(int(.012 * RATE)) / (.002 * RATE))
    out = hit.copy()
    out[:len(burst)] += .35 * burst / (np.max(np.abs(burst)) + 1e-12)
    return out


def knock(f, seconds, rng, weight=1.0):
    """A wooden knock: a low body mode and a short dull burst."""
    t = t_axis(seconds)
    body = np.sin(2 * np.pi * f * t) * np.exp(-t / (.035 * weight)) + .5 * np.sin(2 * np.pi * f * 2.3 * t) * np.exp(-t / .015)
    burst = lowpass(rng.normal(0, 1, len(t)), 1400) * np.exp(-t / .006)
    return .8 * body + .5 * burst / (np.max(np.abs(burst)) + 1e-12)


def rattle(seconds, density, f_lo, f_hi, rng, swell=True):
    """Chain links knocking: many short metal ticks."""
    n = int(seconds * RATE)
    out = np.zeros(n)
    count = int(seconds * density)
    for k in range(count):
        start = rng.uniform(0, seconds * .95)
        tick = clank(rng.uniform(f_lo, f_hi), .05, rng, strike=.7, bright=.6) * rng.uniform(.3, 1.0)
        place(out, tick, start)
    if swell:
        out *= np.sin(np.linspace(0, np.pi, n)) ** .6
    return out


def breath(seconds, cutoff, rng):
    t = t_axis(seconds)
    sig = lowpass(rng.normal(0, 1, len(t)), cutoff)
    env = np.sin(np.clip(t / seconds, 0, 1) * np.pi) ** 1.5
    return sig * env / (np.max(np.abs(sig)) + 1e-12)


def mixdown(parts, seconds, peak, room_s, wet, damping):
    out = np.zeros(int(seconds * RATE))
    for sig, start, gain in parts:
        place(out, gain * sig / (np.max(np.abs(sig)) + 1e-12), start)
    out = room(out, room_s, wet, damping)
    return finish(trim_tail(out, -58), peak)


def supply(rng, v):
    dt = (.0, .02, -.015)[v]
    parts = [
        (clank(900 + 60 * v, .08, rng, .8, .7), .01, .45),                                       # hasp flips
        (clank(1300, .05, rng, .6, .5), .05 + dt, .25),
        (creak(.42, 70, 120, [520, 1150, 2300], rng, q=12), .10, .55),                          # light pine creak
        (knock(190 + 15 * v, .18, rng), .62 + dt, .7),                                          # lid hits its stop
        (knock(320, .1, rng, .6), .70 + dt, .25),
    ]
    return mixdown(parts, 1.1, .42, .7, .16, 3800)


def ember(rng, v):
    dt = (.0, .03, -.02)[v]
    parts = [
        (clank(2100 + 90 * v, .05, rng, .7, .9), .01, .35),                                      # key, first click
        (clank(1800, .06, rng, .8, .9), .09 + dt, .4),                                          # key, second click
        (clank(620 - 30 * v, .16, rng, 1.0, .8), .17 + dt, .6),                                  # latch
        (creak(.62, 38, 72, [230, 470, 910, 1600], rng, q=16), .24, .75),                       # oak lid creak
        (creak(.45, 140, 190, [1450, 1900], rng, jitter=.1, q=30) * .4, .32, .25),              # iron hinge squeal
        (knock(130 + 10 * v, .3, rng, 1.6), .86 + dt, .85),                                     # heavy lid settles
        (clank(700, .1, rng, .5, .4), .88 + dt, .15),                                           # straps ring
    ]
    return mixdown(parts, 1.5, .48, 1.0, .2, 3200)


def sealed(rng, v):
    dt = (.0, .04, -.03)[v]
    parts = [
        (rattle(.6, 55, 1400, 3200, rng), .0, .55),                                             # chains slide off
        (clank(410 + 25 * v, .35, rng, 1.0, 1.0), .46 + dt, .8),                                 # padlock drops open
        (clank(980, .12, rng, .7, .7), .50 + dt, .3),
        (creak(.9, 24, 46, [150, 320, 690, 1300], rng, q=18, swell=.4), .62, .8),               # deep grinding creak
        (breath(1.1, 650, rng) + .6 * np.sin(2 * np.pi * 55 * t_axis(1.1)) * np.sin(np.linspace(0, np.pi, int(1.1 * RATE))),
         .58, .35),                                                                             # low ember breath
        (rattle(.4, 25, 1100, 2600, rng), 1.2 + dt, .25),                                       # chains swing
        (knock(95 + 8 * v, .45, rng, 2.2), 1.48 + dt, .9),                                      # heavy settle
        (clank(330, .25, rng, .6, .5), 1.5 + dt, .2),
    ]
    return mixdown(parts, 2.3, .52, 1.4, .26, 2800)


def jeweler(rng, v):
    dt = (.0, .015, -.01)[v]
    parts = [
        (clank(3600 + 150 * v, .03, rng, .6, .8), .01, .35),                                     # tiny clasp
        (clank(4200, .025, rng, .5, .8), .045 + dt, .25),
        (creak(.32, 130, 185, [1550, 3100], rng, jitter=.12, q=22), .09, .35),                  # little hinge squeak
        (glock(note(('D7', 'A6', 'F#7')[v]), .6, rng, .5), .16 + dt, .12),                      # a faint glint
        (knock(420, .08, rng, .5), .52 + dt, .35),                                              # cushioned tap
    ]
    return mixdown(parts, .95, .36, .5, .12, 4500)


CUES = {'ChestOpenSupply': supply, 'ChestOpenEmber': ember, 'ChestOpenSealed': sealed, 'ChestOpenJeweler': jeweler}

if __name__ == '__main__':
    for k, (name, make) in enumerate(CUES.items()):
        for v in range(3):
            rng = np.random.default_rng(20261130 + 97 * k + v)
            sig = make(rng, v)
            path = SFX / ('%s_%02d.wav' % (name, v + 1))
            write(path, sig)
            print('CHEST_SFX', path.name, '%.2f s' % (len(sig) / RATE), 'peak %.2f' % np.max(np.abs(sig)), flush=True)
