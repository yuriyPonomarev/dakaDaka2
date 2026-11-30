"""Shared numpy-only building blocks for the synthesized cues (loot finds, the Bell Keeper's bell, combat layers).

Instruments are additive or physical models (Karplus-Strong strings, modal bells and drums, formant choir, band-limited
brass), the room is a convolution with a decaying noise tail. Everything is deterministic for a given seed. 48 kHz mono.
"""
import wave
from pathlib import Path

import numpy as np

RATE = 48000
SFX = Path(__file__).resolve().parents[2] / 'Assets/Emberdelve/Resources/Emberdelve/Audio/Sfx'


def t_axis(seconds):
    return np.arange(int(RATE * seconds)) / RATE


def note(name):
    """'D4', 'F#3', 'Bb2' -> Hz (A4 = 440)."""
    names = {'C': -9, 'D': -7, 'E': -5, 'F': -4, 'G': -2, 'A': 0, 'B': 2}
    semis = names[name[0]]
    rest = name[1:]
    while rest and rest[0] in '#b':
        semis += 1 if rest[0] == '#' else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((semis + 12 * (int(rest) - 4)) / 12)


def place(out, sig, start):
    i = int(start * RATE)
    if i >= len(out): return out
    n = min(len(sig), len(out) - i)
    out[i:i + n] += sig[:n]
    return out


def adsr(n, attack, release, curve=4.0):
    """Attack ramp (seconds) then exponential-ish release over the rest, zero at the end."""
    env = np.ones(n)
    a = max(1, int(attack * RATE))
    env[:a] = np.linspace(0, 1, a) ** 1.5
    r = min(n - a, int(release * RATE))
    if r > 0:
        env[n - r:] *= np.exp(-curve * np.linspace(0, 1, r)) * np.linspace(1, 0, r) ** .5
    return env


# ---------------------------------------------------------------- filters

def one_pole_lp(x, cutoff):
    a = np.exp(-2 * np.pi * cutoff / RATE)
    y = np.empty_like(x)
    acc = 0.0
    for i, v in enumerate(x):
        acc = (1 - a) * v + a * acc
        y[i] = acc
    return y


def fft_filter(x, gain_of_hz):
    """Zero-phase static EQ: gain_of_hz(freqs) -> linear gain per bin."""
    n = len(x)
    size = 1 << int(np.ceil(np.log2(n + 1)))
    spec = np.fft.rfft(x, size)
    spec *= gain_of_hz(np.fft.rfftfreq(size, 1 / RATE))
    return np.fft.irfft(spec, size)[:n]


def highpass(x, hz, order=2):
    return fft_filter(x, lambda f: 1 / np.sqrt(1 + (hz / np.maximum(f, 1e-3)) ** (2 * order)))


def lowpass(x, hz, order=2):
    return fft_filter(x, lambda f: 1 / np.sqrt(1 + (f / hz) ** (2 * order)))


def bell_eq(x, hz, gain_db, width_oct=1.0):
    g = 10 ** (gain_db / 20) - 1
    return fft_filter(x, lambda f: 1 + g * np.exp(-0.5 * (np.log2(np.maximum(f, 1) / hz) / (width_oct / 2.355)) ** 2))


def swept_bandpass(x, centre_hz, q):
    """Time-varying state-variable band-pass; centre_hz is an array (one value per sample)."""
    y = np.empty_like(x)
    low = band = 0.0
    damp = 1.0 / q
    for i, v in enumerate(x):
        f = 2 * np.sin(np.pi * min(centre_hz[i], RATE / 6) / RATE)
        high = v - low - damp * band
        band += f * high
        low += f * band
        y[i] = band
    return y


# ---------------------------------------------------------------- dynamics

def compress(x, threshold=.25, ratio=3.0, attack=.002, release=.08, makeup=1.0):
    env = 0.0
    a_at = np.exp(-1 / (attack * RATE)); a_re = np.exp(-1 / (release * RATE))
    gain = np.empty_like(x)
    for i, v in enumerate(np.abs(x)):
        env = a_at * env + (1 - a_at) * v if v > env else a_re * env + (1 - a_re) * v
        gain[i] = 1.0 if env <= threshold else (threshold + (env - threshold) / ratio) / env
    return x * gain * makeup


def saturate(x, drive=1.5):
    return np.tanh(drive * x) / np.tanh(drive)


# ---------------------------------------------------------------- room

def room(x, seconds=1.2, wet=.25, damping_hz=4000, seed=7, predelay=.012):
    """Convolution with a decaying, darkening noise tail (a small stone hall)."""
    rng = np.random.default_rng(seed)
    t = t_axis(seconds)
    bright = rng.normal(0, 1, len(t)) * np.exp(-6.9 * t / (seconds * .45))
    dark = lowpass(rng.normal(0, 1, len(t)), damping_hz * .35) * np.exp(-6.9 * t / seconds)
    ir = .35 * bright / np.max(np.abs(bright)) + dark / np.max(np.abs(dark))
    ir = lowpass(ir, damping_hz)
    ir[:int(predelay * RATE)] = 0
    ir /= np.sqrt(np.sum(ir ** 2))
    n = len(x) + len(ir)
    size = 1 << int(np.ceil(np.log2(n)))
    tail = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)[:len(x) + len(ir) - 1]
    out = np.zeros(len(tail)); out[:len(x)] = x
    return out + wet * tail * (np.max(np.abs(x)) / (np.max(np.abs(tail)) + 1e-12))


# ---------------------------------------------------------------- instruments

def pluck(f, seconds, rng, brightness=.5, decay=.996):
    """Karplus-Strong string: a harp/lute pluck."""
    n = int(seconds * RATE)
    period = max(2, int(round(RATE / f)))
    buf = rng.uniform(-1, 1, period)
    buf = one_pole_lp(buf, 800 + 6000 * brightness)
    out = np.empty(n)
    idx = 0
    for i in range(n):
        cur = buf[idx]
        out[i] = cur
        buf[idx] = decay * (cur + buf[(idx + 1) % period]) * .5
        idx = (idx + 1) % period
    out = highpass(out, f * .5, 1)
    return out / (np.max(np.abs(out)) + 1e-12) * adsr(n, .001, min(.15, seconds * .3))


def modal(f, seconds, partials, rng, strike=1.0):
    """Sum of decaying partials: (ratio, amplitude, decay seconds[, detune Hz for beating doublets])."""
    t = t_axis(seconds)
    out = np.zeros_like(t)
    for p in partials:
        ratio, amp, dec = p[:3]
        beat = p[3] if len(p) > 3 else 0.0
        fr = f * ratio
        if fr > RATE * .45: continue
        a = amp * (strike ** min(3, ratio))   # a harder strike brings out the upper partials
        env = np.exp(-t / dec)
        ph = rng.uniform(0, 2 * np.pi, 2)
        if beat:
            out += a * env * .5 * (np.sin(2 * np.pi * (fr - beat / 2) * t + ph[0]) + np.sin(2 * np.pi * (fr + beat / 2) * t + ph[1]))
        else:
            out += a * env * np.sin(2 * np.pi * fr * t + ph[0])
    return out * np.minimum(1, t / .0015) * end_fade(len(t), min(.25, seconds * .35))


def end_fade(n, seconds):
    """1 until the last `seconds`, then a smooth fall to 0, so a cut-off ring never clicks."""
    env = np.ones(n)
    f = min(n, int(seconds * RATE))
    if f > 0: env[n - f:] = np.cos(np.linspace(0, np.pi / 2, f)) ** 2
    return env


GLOCK = [(1, 1, .9), (2.76, .35, .25), (5.40, .12, .08), (8.93, .05, .04)]
CELESTA = [(1, 1, .7), (2, .25, .35), (3, .1, .15), (4.2, .04, .06)]


def glock(f, seconds, rng, strike=1.0):
    return modal(f, seconds, GLOCK, rng, strike)


def celesta(f, seconds, rng):
    return modal(f, seconds, CELESTA, rng)


def harmonic_voice(f, seconds, weight_of_harmonic, rng, vibrato=(5.2, .004), voices=3, spread=.004, attack=.08, release=.4,
                   scoop_cents=0.0):
    """Band-limited additive tone: weight_of_harmonic(k, freq_hz, t) -> amplitude per harmonic over time t.
    scoop_cents: the note starts this far below and slides up into pitch within a few tens of milliseconds."""
    t = t_axis(seconds)
    out = np.zeros_like(t)
    for v in range(voices):
        det = 1 + spread * (v - (voices - 1) / 2)
        vib = 1 + vibrato[1] * np.sin(2 * np.pi * (vibrato[0] + .37 * v) * t + rng.uniform(0, 6.28))
        if scoop_cents: vib = vib * 2 ** (-scoop_cents / 1200 * np.exp(-t / .035))
        phase0 = 2 * np.pi * np.cumsum(f * det * vib) / RATE
        k = 1
        while f * det * k < min(9000, RATE * .45):
            out += weight_of_harmonic(k, f * det * k, t) * np.sin(k * phase0 + rng.uniform(0, 6.28))
            k += 1
    out /= voices
    return out * adsr(len(t), attack, release)


def brass(f, seconds, rng, swell=.12, brightness=1.0):
    """A brass section note: sawtooth-like spectrum whose brightness follows the swell."""
    t = t_axis(seconds)
    bright = np.clip(t / max(swell, 1e-3), 0, 1) ** .7 * np.exp(-t / (seconds * 1.6))

    def w(k, fr, tt):
        return (1 / k) * np.exp(-(k - 1) * (1.2 - .9 * brightness * bright) * .55) * (fr < 6000)
    return harmonic_voice(f, seconds, w, rng, vibrato=(5.0, .003), voices=3, spread=.005, attack=swell, release=min(.5, seconds * .4))


FORMANTS_AH = [(700, 1.0, 110), (1220, .5, 120), (2600, .25, 160), (3300, .12, 200)]


def choir(f, seconds, rng, attack=.25, formants=FORMANTS_AH):
    """Sung 'ah': harmonics shaped by vowel formants, several singers slightly apart."""
    def w(k, fr, tt):
        g = .08 / k
        for centre, amp, bw in formants:
            g += amp * np.exp(-.5 * ((fr - centre) / bw) ** 2)
        return g / np.sqrt(k)
    return harmonic_voice(f, seconds, w, rng, vibrato=(5.5, .006), voices=4, spread=.006, attack=attack, release=min(.6, seconds * .45))


def timpani(f, seconds, rng, strike=1.0):
    t = t_axis(seconds)
    bend = 1 + .03 * np.exp(-t / .05)   # the head's pitch settles after the hit
    out = np.zeros_like(t)
    for ratio, amp, dec in [(1, 1, .9), (1.5, .5, .6), (1.98, .3, .4), (2.44, .18, .3), (2.94, .1, .2)]:
        out += amp * np.exp(-t / dec) * np.sin(2 * np.pi * np.cumsum(f * ratio * bend) / RATE + rng.uniform(0, 6.28))
    mallet = lowpass(rng.normal(0, 1, len(t)), 900) * np.exp(-t / .012) * .6 * strike
    return (out + mallet) * np.minimum(1, t / .001) * end_fade(len(t), min(.4, seconds * .35))


def noise_swell(seconds, lo, hi, rng, rise=.7):
    """A rising band of noise (a suspended-cymbal swell)."""
    t = t_axis(seconds)
    centre = lo * (hi / lo) ** np.clip(t / (seconds * rise), 0, 1)
    sig = swept_bandpass(rng.normal(0, 1, len(t)), centre, 1.4)
    env = np.clip(t / (seconds * rise), 0, 1) ** 2 * np.exp(-np.maximum(0, t - seconds * rise) / .25)
    return sig * env / (np.max(np.abs(sig)) + 1e-12)


# ---------------------------------------------------------------- output

def finish(sig, peak, fade_out=.06):
    """Silent first/last samples, short fade-out, normalized to the given peak."""
    sig = np.asarray(sig, dtype=np.float64)
    sig = sig - np.mean(sig)
    n = len(sig)
    sig *= np.minimum(1, np.arange(n) / (.002 * RATE))
    f = int(fade_out * RATE)
    sig[n - f:] *= np.linspace(1, 0, f) ** 2
    sig[0] = sig[-1] = 0.0
    return sig / (np.max(np.abs(sig)) + 1e-12) * peak


def trim_tail(sig, floor_db=-60):
    env = np.abs(sig)
    thr = np.max(env) * 10 ** (floor_db / 20)
    idx = np.nonzero(env > thr)[0]
    return sig[:idx[-1] + int(.02 * RATE)] if len(idx) else sig


def write(path, sig):
    data = (np.clip(sig, -1, 1) * 32767).astype('<i2')
    with wave.open(str(path), 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data.tobytes())


# ---------------------------------------------------------------- winds

def _breath(f, seconds, rng, chiff, level, centre_ratio=2.5):
    """Air in the tone: a short 'chiff' as the note speaks, then a little steady breath."""
    t = t_axis(seconds)
    centre = np.full(len(t), min(f * centre_ratio, 9000.0))
    noise = swept_bandpass(rng.normal(0, 1, len(t)), centre, 2.0)
    env = chiff * np.exp(-t / .03) + level
    return noise / (np.max(np.abs(noise)) + 1e-9) * env * adsr(len(t), .01, min(.2, seconds * .4))


def accent_env(n, accent, decay=.08):
    """An articulated note: it blooms at the start and settles to a lower sustain (accent 0 = flat)."""
    return (1 - accent) + accent * np.exp(-np.arange(n) / RATE / decay)


def flute(f, seconds, rng, attack=.035, release=.25, breath=.1, voices=1, scoop=0.0, accent=0.0):
    """A wooden flute: nearly pure, a few soft harmonics, breathy, with a quick chiff."""
    table = {1: 1.0, 2: .32, 3: .12, 4: .05, 5: .02}

    def w(k, fr, t):
        return table.get(k, 0.0)
    tone = harmonic_voice(f, seconds, w, rng, vibrato=(5.0, .0035), voices=voices, spread=.003, attack=attack,
                          release=min(release, seconds * .6), scoop_cents=scoop)
    tone = tone / (np.max(np.abs(tone)) + 1e-9) * accent_env(len(tone), accent)
    return tone + _breath(f, seconds, rng, .5 * breath / .1, breath * .25)


def clarinet(f, seconds, rng, attack=.04, release=.3, voices=1, scoop=0.0, accent=0.0):
    """A clarinet: the odd harmonics lead (a hollow, woody tone), the even ones are faint, the top rolls off."""
    def w(k, fr, t):
        g = 1 / k ** .8 if k % 2 else .06 / k
        return g / (1 + (fr / 3200) ** 2)
    tone = harmonic_voice(f, seconds, w, rng, vibrato=(4.6, .0015), voices=voices, spread=.003, attack=attack,
                          release=min(release, seconds * .6), scoop_cents=scoop)
    tone = tone / (np.max(np.abs(tone)) + 1e-9) * accent_env(len(tone), accent)
    return tone + _breath(f, seconds, rng, .25, .02, 3.0)


def horn(f, seconds, rng, swell=.07, release=.35):
    """A French horn: brass, but round and dark, the bell turned away."""
    sig = brass(f, seconds, rng, swell=swell, brightness=.5)
    return lowpass(sig, 2800)
