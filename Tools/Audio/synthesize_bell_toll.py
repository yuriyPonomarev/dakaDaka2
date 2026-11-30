"""The Bell Keeper's hand bell (BellToll_01..03.wav), original synthesis. One clapper strike per file.

Owner request (30 Nov 2026, second pass): a new bell. A cast bronze hand bell modelled from its partials, the way a
tuned bell is described: hum (an octave below), prime, the minor-third tierce that gives a bell its sombre colour, quint,
nominal (the strike note, strongest at first), and the upper partials. Each partial is a beating doublet (a real bell is
never perfectly round), decays at its own rate (high partials die first, the hum lingers), and is excited more or
less by the strike. The clapper's hit is a short bright metallic tick with a dull knock under it.

The three variants are the same bell (the runtime varies pitch a little per strike): a firm strike, a softer one, and a
firm strike whose clapper bounces back for a quiet second touch. A small stone room is added; the runtime adds the rest.
48 kHz mono, deterministic.

python Tools/Audio/synthesize_bell_toll.py
"""
import numpy as np

from sfx_dsp import RATE, SFX, end_fade, finish, lowpass, modal, place, room, swept_bandpass, t_axis, trim_tail, write

PRIME = 415.3   # G#4: the nominal (strike note) sits an octave above, G#5
PARTIALS = [  # ratio to the prime, amplitude, decay seconds, beat Hz between the doublet halves
    (0.50, .30, 1.5, .55), (1.00, .55, 1.25, .8), (1.19, .50, 1.0, 1.1), (1.50, .18, .8, 1.3),
    (2.00, .85, .85, 1.6), (2.51, .22, .5, 2.1), (2.66, .30, .45, 1.9), (3.01, .20, .35, 2.4),
    (4.05, .16, .25, 3.0), (5.33, .10, .14, 0), (6.78, .06, .08, 0), (8.21, .04, .05, 0)]


def clapper(rng, strength):
    t = t_axis(.06)
    tick = swept_bandpass(rng.normal(0, 1, len(t)), np.full(len(t), 5200.0), 3.0) * np.exp(-t / .004)
    knock = lowpass(rng.normal(0, 1, len(t)), 700) * np.exp(-t / .008)
    return strength * (.5 * tick / (np.max(np.abs(tick)) + 1e-9) + .35 * knock / (np.max(np.abs(knock)) + 1e-9))


def strike(rng, strength, seconds=3.4):
    ring = modal(PRIME, seconds, PARTIALS, rng, strike=.75 + .35 * strength)
    ring = ring / (np.max(np.abs(ring)) + 1e-9) * strength
    out = np.zeros(int(seconds * RATE))
    place(out, ring, 0)
    place(out, .55 * clapper(rng, strength), 0)
    return out


def toll(variant):
    rng = np.random.default_rng(4100 + variant)
    if variant == 0:
        sig = strike(rng, 1.0)
    elif variant == 1:
        sig = strike(rng, .7)
    else:
        sig = strike(rng, 1.0)
        place(sig, .3 * strike(rng, .35, 3.2), .085)   # the clapper bounces back
    sig = room(sig, 1.1, .14, 5000, seed=41 + variant)
    sig = trim_tail(sig, -55)
    sig *= end_fade(len(sig), .4)
    return finish(sig, .89, fade_out=.1)


if __name__ == '__main__':
    for variant in range(3):
        path = SFX / f'BellToll_{variant + 1:02d}.wav'
        sig = toll(variant)
        write(path, sig)
        print(f'wrote {path.name}  {len(sig) / RATE:.2f}s  rms {np.sqrt(np.mean(sig ** 2)):.3f}')
