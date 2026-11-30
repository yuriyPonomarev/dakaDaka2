"""Loot search 'item found' cues by rarity (LootFound<Tier>_01..02.wav), original synthesis.

Owner request (30 Nov 2026): items in the loot window appear one at a time, with a sound that depends on the rarity of the
item found. The tiers climb from a dull wooden knock to a shimmering three-note figure, so a good find is heard before it is
read. Bell-like tones reuse the inharmonic partial idea of synthesize_bell_toll.py, kept short and soft for UI use. The two
variants of each tier differ slightly in pitch. Deterministic: the same files on every run.

python Tools/Audio/synthesize_loot_found.py
"""
import wave
from pathlib import Path

import numpy as np

RATE = 48000  # the project Foley rate (GameAudioTests)
OUT = Path(__file__).resolve().parents[2] / 'Assets/Emberdelve/Resources/Emberdelve/Audio/Sfx'
CHIME = [(1.00, 1.00, 0.55), (2.00, 0.45, 0.30), (2.76, 0.22, 0.18), (4.07, 0.10, 0.10)]  # ratio, amplitude, decay s


def knock(rng, seconds, body_hz, gain):
    """A muffled knock on wood: filtered noise burst plus a low damped body tone."""
    t = np.arange(int(RATE * seconds)) / RATE
    noise = rng.normal(0, 1, len(t))
    # one-pole low-pass for a dull, woody burst
    filtered = np.empty_like(noise)
    acc = 0.0
    for i, x in enumerate(noise):
        acc += 0.18 * (x - acc)
        filtered[i] = acc
    burst = filtered * np.exp(-t / 0.018)
    body = np.sin(2 * np.pi * body_hz * t) * np.exp(-t / 0.06)
    return gain * (0.9 * burst / (np.max(np.abs(burst)) + 1e-9) + 0.6 * body)


def chime(t, f, start, gain, rng):
    out = np.zeros_like(t)
    on = t >= start
    tt = t[on] - start
    for ratio, amp, decay in CHIME:
        phase = rng.uniform(0, 2 * np.pi)
        out[on] += amp * np.exp(-tt / decay) * np.sin(2 * np.pi * f * ratio * tt + phase)
    out[on] *= np.minimum(1, tt / 0.003)
    return gain * out


def cue(tier, variant):
    rng = np.random.default_rng(100 * tier + variant)
    pitch = (1.0, 1.03)[variant]
    if tier == 0:   # plain: a dull knock
        sig = knock(rng, 0.22, 170 * pitch, 1.0)
    elif tier == 1:  # uncommon: knock and a soft low tone
        t = np.arange(int(RATE * 0.5)) / RATE
        sig = np.zeros_like(t)
        k = knock(rng, 0.22, 190 * pitch, 0.8)
        sig[:len(k)] += k
        sig += chime(t, 523.25 * pitch, 0.02, 0.45, rng)
    elif tier == 2:  # rare: one clear bell
        t = np.arange(int(RATE * 0.8)) / RATE
        sig = chime(t, 783.99 * pitch, 0.0, 1.0, rng)
    elif tier == 3:  # epic: two rising notes
        t = np.arange(int(RATE * 1.0)) / RATE
        sig = chime(t, 659.25 * pitch, 0.0, 0.8, rng) + chime(t, 987.77 * pitch, 0.11, 1.0, rng)
    else:            # legendary: a three-note arpeggio with a shimmering top
        t = np.arange(int(RATE * 1.4)) / RATE
        sig = (chime(t, 587.33 * pitch, 0.0, 0.7, rng) + chime(t, 880.0 * pitch, 0.09, 0.85, rng)
               + chime(t, 1174.66 * pitch, 0.18, 1.0, rng))
        shimmer = np.sin(2 * np.pi * 2349.3 * pitch * t) * np.exp(-np.maximum(0, t - 0.18) / 0.5) * (t >= 0.18)
        sig += 0.12 * shimmer * (1 + 0.5 * np.sin(2 * np.pi * 7 * t))
    fade = np.minimum(1, (t_end(sig) - np.arange(len(sig))) / (0.05 * RATE))
    sig = sig * fade * np.minimum(1, np.arange(len(sig)) / (0.002 * RATE))   # silent first and last samples
    peak = (0.55, 0.62, 0.7, 0.78, 0.85)[tier]
    return sig / np.max(np.abs(sig)) * peak


def t_end(sig):
    return len(sig) - 1


def write(path, sig):
    data = (np.clip(sig, -1, 1) * 32767).astype('<i2')
    with wave.open(str(path), 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(data.tobytes())


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    for tier, name in enumerate(('Plain', 'Uncommon', 'Rare', 'Epic', 'Legendary')):
        for variant in range(2):
            path = OUT / f'LootFound{name}_{variant + 1:02d}.wav'
            write(path, cue(tier, variant))
            print('wrote', path)
