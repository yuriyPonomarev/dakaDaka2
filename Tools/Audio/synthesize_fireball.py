"""The Ember Keeper's fireball: charge, flight and burst cues (Fireball<Cue>_01..03.wav), original synthesis.

Owner request (1 Dec 2026): sounds for the fireball's charge, its flight and its burst.
  Charge   1.8 s, the brain's windup up to the release: fire is drawn into the hand out of the brazier, a breathy roar
           swells and brightens, crackles quicken, and the throw ends it in a short forward whoosh
  Flight   2.2 s, attached to the flying ball (stopped when it bursts): a steady, flickering roar with a passing
           air whoosh and sparse crackles
  Burst    2.4 s: a low thump with a short noise blast, a blooming roar that rises and falls, then a thinning crackle
           tail in a small stone room
Physical sketches: fire is band-limited noise with a slow random flicker in amplitude and brightness; crackle is a sparse
Poisson train of short resonant clicks; the thump is a pitch-dropping sine with a noise transient. Variants 2 and 3 change
seeds and small timings, not character. Deterministic: the same files on every run. 48 kHz mono, written into
Resources/Emberdelve/Audio/Sfx.

python -X utf8 Tools/Audio/synthesize_fireball.py
"""
import numpy as np

from sfx_dsp import RATE, SFX, bell_eq, compress, finish, highpass, lowpass, place, room, saturate, t_axis, write


def flicker(n, rng, rate_hz=9.0, depth=.45, smooth_hz=14.0):
    """A slow random envelope around 1: the breathing of a flame."""
    steps = max(4, int(n / RATE * rate_hz) + 2)
    pts = rng.uniform(1 - depth, 1 + depth, steps)
    env = np.interp(np.linspace(0, steps - 1, n), np.arange(steps), pts)
    return np.maximum(lowpass(env, smooth_hz, 1), .05)


def roar(seconds, rng, lo=120.0, hi=1400.0, tilt=None):
    """Band-limited fire noise; tilt(t) in 0..1 opens the top of the band over time."""
    n = int(seconds * RATE)
    noise = rng.normal(0, 1, n)
    body = highpass(lowpass(noise, hi, 2), lo, 2)
    if tilt is not None:
        bright = highpass(lowpass(rng.normal(0, 1, n), hi * 2.6, 2), hi * .7, 2)
        body = body + bright * tilt(np.arange(n) / RATE) * .3
    return body / (np.max(np.abs(body)) + 1e-9) * flicker(n, rng)


def crackle(seconds, rng, rate_of_t, gain=1.0):
    """Sparse pops of burning material: a Poisson train whose rate follows rate_of_t(t) (per second)."""
    n = int(seconds * RATE)
    out = np.zeros(n)
    t = 0.0
    while t < seconds:
        rate = max(.5, float(rate_of_t(t)))
        t += rng.exponential(1.0 / rate)
        if t >= seconds:
            break
        length = int(rng.uniform(.002, .008) * RATE)
        f = rng.uniform(1800, 6500)
        k = np.arange(length) / RATE
        pop = np.sin(2 * np.pi * f * k + rng.uniform(0, 6.28)) * np.exp(-k / rng.uniform(.0008, .0025))
        pop += rng.normal(0, .5, length) * np.exp(-k / .0006)
        place(out, pop * rng.uniform(.25, 1.0) * gain, t)
    return out


def whoosh(seconds, rng, centre_from, centre_to, q=1.6):
    """A passing rush of air: noise through a band that sweeps (applied in short overlapping blocks)."""
    n = int(seconds * RATE)
    noise = rng.normal(0, 1, n)
    out = np.zeros(n)
    block = 2048
    window = np.hanning(block * 2)
    for start in range(0, n, block):
        seg = noise[start:start + block * 2]
        if len(seg) < 16:
            break
        u = min(1.0, start / max(1, n - 1))
        centre = centre_from * (centre_to / centre_from) ** u
        bw = centre / q
        filtered = highpass(lowpass(seg, centre + bw, 2), max(40.0, centre - bw), 2)
        out[start:start + len(seg)] += filtered * window[:len(seg)]
    return out / (np.max(np.abs(out)) + 1e-9)


def thump(seconds, rng, f0=72.0, f1=38.0):
    t = t_axis(seconds)
    phase = 2 * np.pi * np.cumsum(f1 + (f0 - f1) * np.exp(-t / .09)) / RATE
    body = np.sin(phase) * np.exp(-t / .22)
    hit = lowpass(rng.normal(0, 1, len(t)), 900, 2) * np.exp(-t / .03)
    return body + .6 * hit / (np.max(np.abs(hit)) + 1e-9)


def charge(rng, jitter):
    seconds = 1.8 + .04 * jitter
    n = int(seconds * RATE)
    t = np.arange(n) / RATE
    rise = np.clip(t / (seconds - .18), 0, 1)
    swell = rise ** 1.6
    fire = roar(seconds, rng, 90, 900 + 900 * jitter * .1, tilt=lambda x: np.clip(x / seconds, 0, 1) ** 2)
    inhale = whoosh(seconds, rng, 220, 900, q=1.3) * (rise ** 2.2) * .6           # drawn in toward the hand
    pops = lowpass(crackle(seconds, rng, lambda x: 6 + 60 * (x / seconds) ** 2, .22), 4500, 2)
    sig = fire * (.15 + .85 * swell) + inhale + pops
    # the throw: a short forward whoosh over the last 0.18 s
    throw = whoosh(.32, rng, 1100, 300, q=1.1) * np.sin(np.linspace(0, np.pi, int(.32 * RATE))) ** 1.5
    place(sig, throw * 1.3, seconds - .2)
    sig = sig * np.minimum(1, t / .25) if len(sig) == n else sig
    sig = room(compress(lowpass(sig, 6000, 2), .3, 2.5, makeup=1.2), seconds=.9, wet=.18, seed=11 + jitter)
    return finish(sig, .55, fade_out=.12)


def flight(rng, jitter):
    seconds = 2.2
    n = int(seconds * RATE)
    t = np.arange(n) / RATE
    fire = roar(seconds, rng, 140, 1600, tilt=lambda x: .5 + .5 * np.sin(2 * np.pi * x * .9 + jitter))
    air = whoosh(seconds, rng, 520, 300, q=1.4) * .5
    pops = lowpass(crackle(seconds, rng, lambda x: 20, .14), 4500, 2)
    sig = fire + air + pops
    sig *= np.minimum(1, t / .06)                       # it leaves the hand already burning
    sig = room(compress(lowpass(sig, 5500, 2), .3, 2.2), seconds=.7, wet=.12, seed=21 + jitter)
    return finish(sig, .42, fade_out=.45)


def burst(rng, jitter):
    seconds = 2.4
    n = int(seconds * RATE)
    t = np.arange(n) / RATE
    sig = np.zeros(n)
    place(sig, thump(.9, rng, 70 + 6 * jitter, 36) * 1.2, 0)
    blast = lowpass(highpass(rng.normal(0, 1, int(.25 * RATE)), 200, 2), 2500, 2) * np.exp(-np.arange(int(.25 * RATE)) / RATE / .05)
    place(sig, blast / np.max(np.abs(blast)) * .9, 0)
    bloom_env = np.clip(t / .08, 0, 1) * np.exp(-np.maximum(0, t - .12) / .55)
    fire = roar(seconds, rng, 70, 1300, tilt=lambda x: np.exp(-x / .5)) * bloom_env * 1.1
    pops = lowpass(crackle(seconds, rng, lambda x: 80 * np.exp(-x / .5) + 6 * np.exp(-x / 1.4), .3), 5000, 2) * np.exp(-t / 1.1)
    sig += fire + pops
    sig = saturate(bell_eq(lowpass(sig, 6000, 2), 90, 4.0, 1.2), 1.4)
    sig = room(compress(sig, .35, 3.0, makeup=1.1), seconds=1.6, wet=.28, seed=31 + jitter, damping_hz=3200)
    return finish(sig, .86, fade_out=.3)


def main():
    made = []
    for cue, build in (('FireballCharge', charge), ('FireballFlight', flight), ('FireballBurst', burst)):
        for variant in range(3):
            rng = np.random.default_rng(4100 + 97 * variant + len(cue))
            sig = build(rng, variant)
            path = SFX / f'{cue}_{variant + 1:02d}.wav'
            write(path, sig)
            made.append((path.name, round(len(sig) / RATE, 3), round(float(np.max(np.abs(sig))), 3)))
    for name, seconds, peak in made:
        print('WROTE', name, seconds, 's peak', peak)


if __name__ == '__main__':
    main()
