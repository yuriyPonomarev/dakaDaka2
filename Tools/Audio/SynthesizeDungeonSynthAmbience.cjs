// Original deterministic dungeon-synth score for the raid: an exploration loop and a combat loop.
// No external samples, models or services. Style target (owner reference): slow minor-key keyboard
// music, choir/string pads, lo-fi lead, plucked arpeggios, distant bell and timpani, a very large hall
// and tape wear. Both loops share tempo, harmony, length and the sustained bed, so the game can
// cross-fade between them at any moment while they play sample-locked.
// Usage: node Tools/Audio/SynthesizeDungeonSynthAmbience.cjs <outDir> [--speed 0.5] [--demo <transition-preview.wav>] [--metrics <file.json>]
// --speed is a tape-speed factor applied to the composed score before the hall and tape stages:
// 0.5 plays everything twice as slow and an octave lower (owner request, 30 Nov).
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const outDir = process.argv[2];
if (!outDir) throw new Error('Usage: node Tools/Audio/SynthesizeDungeonSynthAmbience.cjs <outDir> [--demo <file.wav>]');
const demoArg = process.argv.indexOf('--demo');
const demoPath = demoArg > 0 ? process.argv[demoArg + 1] : null;
const metricsArg = process.argv.indexOf('--metrics');
const metricsPath = metricsArg > 0 ? process.argv[metricsArg + 1] : null;
const speedArg = process.argv.indexOf('--speed');
const SPEED = speedArg > 0 ? Number(process.argv[speedArg + 1]) : .75;
if (!(SPEED > .2 && SPEED <= 1)) throw new Error('--speed must be in (0.2, 1]');

const rate = 48000, tau = Math.PI * 2;
const bpm = 58, beat = 60 / bpm, barLen = beat * 4, bars = 24, step16 = beat / 4;
const frames = Math.round(bars * barLen * rate);
const L = frames / rate;
const hz = m => 440 * 2 ** ((m - 69) / 12);
const wrap = i => ((i % frames) + frames) % frames;
// Continuous oscillators complete whole cycles inside the loop, so the seam has no phase jump.
const loopFreq = f => Math.max(1, Math.round(f * L)) / L;

function rng(seed) {
    let a = seed >>> 0;
    return () => {
        a = (a + 0x6D2B79F5) >>> 0;
        let t = a;
        t = Math.imul(t ^ (t >>> 15), t | 1);
        t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
        return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
}

// ---------- buses ----------
const mkBus = () => ({ dl: new Float32Array(frames), dr: new Float32Array(frames), sl: new Float32Array(frames), sr: new Float32Array(frames), energy: {} });
const BUS = { explore: mkBus(), combat: mkBus() };
const BOTH = ['explore', 'combat'], EXPLORE = ['explore'], COMBAT = ['combat'];
let targets = BOTH, tgain = [1, 1], stem = 'misc';
function put(i, v, gl, gr, send) {
    const j = wrap(i), e = gl * gl + gr * gr;
    for (let k = 0; k < targets.length; k++) {
        const w = v * tgain[k];
        if (w === 0) continue;
        const b = BUS[targets[k]];
        b.dl[j] += w * gl; b.dr[j] += w * gr;
        b.sl[j] += w * gl * send; b.sr[j] += w * gr * send;
        b.energy[stem] = (b.energy[stem] || 0) + w * w * e;
    }
}
const panGains = p => [Math.sqrt((1 - p) * .5), Math.sqrt((1 + p) * .5)];
// `gains` scales one render per loop, e.g. a shared part that sits lower in the exploration mix.
const at = (who, name, fn, gains) => { targets = who; tgain = gains || who.map(() => 1); stem = name; fn(); targets = BOTH; tgain = [1, 1]; };

// ---------- wavetables ----------
const TS = 4096;
function makeTable(amps) {
    const d = new Float32Array(TS + 1);
    for (let h = 0; h < amps.length; h++) {
        const a = amps[h];
        if (!a) continue;
        for (let i = 0; i <= TS; i++) d[i] += a * Math.sin(tau * (h + 1) * i / TS);
    }
    let m = 0;
    for (const v of d) m = Math.max(m, Math.abs(v));
    for (let i = 0; i <= TS; i++) d[i] /= m;
    return d;
}
function look(t, ph) {
    const p = (ph - Math.floor(ph)) * TS, i = p | 0;
    return t[i] + (t[i + 1] - t[i]) * (p - i);
}
const cache = new Map();
function cached(key, build) {
    if (!cache.has(key)) cache.set(key, build());
    return cache.get(key);
}
// Filtered saw: the string-machine pad of the genre. Two cutoffs are morphed per note for a moving filter.
const stringTab = (m, cutoff = 1500) => cached(`s${m}_${cutoff}`, () => {
    const f = hz(m), amps = [];
    for (let h = 1; h * f < 15000; h++) amps.push((1 / h) / (1 + (h * f / cutoff) ** 2));
    return makeTable(amps);
});
// Vowel formants between "ah" and "oh" for a synthetic choir.
const FORMANTS = [[620, 1, 170], [1040, .42, 190], [2600, .13, 260], [3400, .06, 320]];
const choirTab = m => cached(`c${m}`, () => {
    const f = hz(m), amps = [];
    for (let h = 1; h * f < 14000; h++) {
        const x = h * f;
        let a = .002 / h;
        for (const [F, A, W] of FORMANTS) a += A * Math.exp(-(((x - F) / W) ** 2));
        amps.push(a / h ** .3);
    }
    return makeTable(amps);
});
const fluteTab = makeTable([1, .22, .1, .045, .02]);
// Clarinet: mostly odd harmonics. Bassoon: reedy spectrum with a low formant.
const clarinetTab = makeTable([1, .04, .5, .03, .28, .02, .14, .01, .07, 0, .035]);
const bassoonTab = m => cached(`b${m}`, () => {
    const f = hz(m), amps = [];
    for (let h = 1; h * f < 9000; h++) {
        const x = h * f;
        amps.push((.25 / h + Math.exp(-(((x - 480) / 220) ** 2)) + .5 * Math.exp(-(((x - 1150) / 300) ** 2)) + .12 * Math.exp(-(((x - 2500) / 450) ** 2))) / h ** .25);
    }
    return makeTable(amps);
});
const hornTab = (m, cutoff = 950) => cached(`h${m}_${cutoff}`, () => {
    const f = hz(m), amps = [];
    for (let h = 1; h * f < 12000; h++) amps.push((h === 2 ? 1.4 : 1) / h / (1 + (h * f / cutoff) ** 2.2));
    return makeTable(amps);
});

function env(t, a, s, r) {
    if (t < 0) return 0;
    let e = t < a ? Math.sin(.5 * Math.PI * t / a) ** 2 : 1;
    if (t > s) {
        const k = (t - s) / r;
        if (k >= 1) return 0;
        e *= Math.cos(.5 * Math.PI * k) ** 2;
    }
    return e;
}

// ---------- instruments ----------
// Polyphonic-ensemble note. Options: dark/bright table morph with a slow per-note filter LFO and a
// bloom after the attack, a breathing swell across the note, string-ensemble chorus and tremolo.
function padNote(tab, midi, start, sus, gain, pan, o) {
    const r = rng(o.seed), f = hz(midi), off = Math.round(start * rate);
    const n = Math.round((sus + o.release) * rate), count = o.detune.length, total = sus + o.release;
    const voices = o.detune.map((c, k) => {
        const p = Math.max(-1, Math.min(1, pan + (o.spread || 0) * (count > 1 ? k / (count - 1) * 2 - 1 : 0)));
        const [gl, gr] = panGains(p);
        const g = gain / Math.sqrt(count);
        return {
            ratio: 2 ** (c / 1200), ph: r(), vph: r() * tau, vr: o.vibRate * (.8 + .4 * r()),
            cph: r() * tau, cr: .35 + .55 * r(), gl: gl * g, gr: gr * g,
        };
    });
    const swell = r() * tau, mph = r() * tau, mRate = .06 + .08 * r();
    const bright = o.bright || null, chorus = o.chorus || 0, breathAmt = o.breath || 0;
    const [bl, br] = panGains(pan);
    let bn = 0, bnHp = 0;
    for (let i = 0; i < n; i++) {
        const t = i / rate;
        let e = env(t, o.attack, sus, o.release);
        if (e === 0) { if (t > sus) break; continue; }
        if (o.swell) e *= 1 - o.swell + o.swell * Math.sin(swell + tau * .11 * t) ** 2;
        if (o.breathe) e *= 1 - o.breathe + o.breathe * Math.sin(Math.PI * Math.min(1, t / total)) ** .7;
        if (o.trem) e *= .3 + .7 * Math.abs(Math.sin(Math.PI * t / o.trem)) ** .6;
        let mix = 0;
        if (bright) {
            const bloom = o.bloom ? o.bloom * Math.exp(-Math.max(0, t - o.attack * .6) / 2.2) * Math.min(1, t / (o.attack * .6 + .01)) : 0;
            mix = Math.max(0, Math.min(1, o.brightBase + o.brightDepth * Math.sin(mph + tau * mRate * t) + bloom + (o.brassy || 0) * e));
        }
        if (breathAmt) {
            bn += .3 * ((r() * 2 - 1) - bn);
            bnHp += .03 * (bn - bnHp);
            put(off + i, (bn - bnHp) * breathAmt * e * gain, bl, br, o.send);
        }
        for (const v of voices) {
            v.ph += f * v.ratio * (1 + o.vib * Math.sin(v.vph + tau * v.vr * t) + chorus * Math.sin(v.cph + tau * v.cr * t)) / rate;
            let s = look(tab, v.ph);
            if (bright) s += (look(bright, v.ph) - s) * mix;
            put(off + i, s * e, v.gl, v.gr, o.send);
        }
    }
}

// Monophonic phrase with glide, articulation dips, delayed vibrato, breath and a tape-style echo.
function phrase(tab, notes, start, gain, pan, o) {
    const r = rng(o.seed), off = Math.round(start * rate);
    const events = [];
    let t0 = 0;
    for (const [m, b, acc] of notes) { events.push({ m, t0, t1: t0 + b * beat, acc: acc || 1 }); t0 += b * beat; }
    const end = t0, n = Math.round((end + 3) * rate);
    const [gl, gr] = panGains(pan), [el, er] = panGains(-pan * .6 - .35), [fl, fr] = panGains(pan * .6 + .35);
    const glide = 1 - Math.exp(-1 / (o.glide * rate));
    const atk = 1 - Math.exp(-1 / (o.attack * rate)), rel = 1 - Math.exp(-1 / (o.release * rate));
    const first = events.find(e => e.m !== null);
    let lf = Math.log2(hz(first.m + o.transpose)), amp = 0, ph = r(), breath = 0, breathHp = 0, k = 0, prevNote = false;
    const d1 = Math.round(beat * .75 * rate), d2 = Math.round(beat * 1.5 * rate);
    for (let i = 0; i < n; i++) {
        const t = i / rate;
        while (k < events.length && t >= events[k].t1) { prevNote = events[k].m !== null; k++; }
        const ev = events[k];
        let target = 0, depth = 0;
        if (ev && ev.m !== null) {
            lf += (Math.log2(hz(ev.m + o.transpose)) - lf) * glide;
            const since = t - ev.t0;
            target = ev.acc * (prevNote ? 1 - .38 * Math.exp(-since / .05) : 1);
            if (ev.t1 - t < .06) target *= .7;
            depth = o.vib * Math.min(1, Math.max(0, (since - .3) / .6));
        } else if (!ev && amp < 1e-5) break;
        amp += (target - amp) * (target > amp ? atk : rel);
        const f = 2 ** lf * (1 + depth * Math.sin(tau * o.vibRate * t));
        ph += f / rate;
        const white = r() * 2 - 1;
        breath += .25 * (white - breath);
        breathHp += .02 * (breath - breathHp);
        const s = (look(tab, ph) + o.breath * (breath - breathHp)) * amp * gain;
        put(off + i, s, gl, gr, o.send);
        put(off + i + d1, s * .26, el, er, o.send * 1.3);
        put(off + i + d2, s * .11, fl, fr, o.send * 1.5);
    }
}

// Karplus-Strong pluck with fractional-delay tuning (lute/harp register of the genre).
function pluck(midi, start, gain, pan, seed, bright = .45, dur = 3.6) {
    const r = rng(seed), period = rate / hz(midi);
    const N = Math.floor(period - .5), frac = period - .5 - N, C = (1 - frac) / (1 + frac);
    const buf = new Float32Array(N);
    let lp = 0, mean = 0, peak = 0;
    for (let k = 0; k < N; k++) { lp += bright * ((r() * 2 - 1) - lp); buf[k] = lp; mean += lp; }
    mean /= N;
    for (let k = 0; k < N; k++) { buf[k] -= mean; peak = Math.max(peak, Math.abs(buf[k])); }
    for (let k = 0; k < N; k++) buf[k] /= peak || 1;
    const [gl, gr] = panGains(pan), off = Math.round(start * rate), n = Math.round(dur * rate);
    let idx = 0, apx = 0, apy = 0;
    for (let i = 0; i < n; i++) {
        const o = buf[idx];
        const next = .5 * (o + buf[(idx + 1) % N]) * .99996;
        const y = C * next + apx - C * apy;
        apx = next; apy = y; buf[idx] = y;
        idx = (idx + 1) % N;
        const t = i / rate, fade = t > dur - .4 ? Math.cos(.5 * Math.PI * (t - dur + .4) / .4) ** 2 : 1;
        put(off + i, o * gain * fade, gl, gr, .45);
    }
}

function bell(midi, start, gain, pan) {
    const f = hz(midi), [gl, gr] = panGains(pan), off = Math.round(start * rate), n = Math.round(11 * rate);
    const partials = [[.5, 1, 9], [1, .8, 6], [1.183, .5, 4.5], [1.506, .35, 3.5], [2, .4, 3],
        [2.514, .22, 2.2], [2.662, .15, 2], [3.011, .18, 1.6], [4.166, .1, 1.1], [5.433, .06, .8]];
    for (let i = 0; i < n; i++) {
        const t = i / rate, a = Math.min(1, t / .003);
        let s = 0;
        for (const [ratio, amp, decay] of partials) s += amp * Math.exp(-t / decay) * Math.sin(tau * f * ratio * t);
        const tail = t > 10 ? Math.cos(.5 * Math.PI * (t - 10)) ** 2 : 1;
        put(off + i, s * a * tail * gain, gl, gr, .9);
    }
}

// Tuned membrane: timpani with long decay, war drum with a short one and more skin noise.
function drum(midi, start, gain, pan, seed, o = {}) {
    const r = rng(seed), f = hz(midi), [gl, gr] = panGains(pan), off = Math.round(start * rate);
    const len = o.len || 2.6, scale = o.decay || 1, noiseAmt = o.noise ?? 2.2, n = Math.round(len * rate);
    const partials = [[1, 1, 1.3], [1.5, .45, .85], [1.98, .3, .65], [2.44, .18, .45], [2.9, .1, .3]];
    let noise = 0;
    const phases = partials.map(() => 0);
    for (let i = 0; i < n; i++) {
        const t = i / rate, bend = 1 + (o.bend || .045) * Math.exp(-t / .045);
        let s = 0;
        partials.forEach(([ratio, amp, decay], p) => {
            phases[p] += f * ratio * bend / rate;
            s += amp * Math.exp(-t / (decay * scale)) * Math.sin(tau * phases[p]);
        });
        noise += .08 * ((r() * 2 - 1) - noise);
        s += noiseAmt * noise * Math.exp(-t / .025);
        const tail = t > len - .3 ? Math.cos(.5 * Math.PI * (t - len + .3) / .3) ** 2 : 1;
        put(off + i, s * Math.min(1, t / .002) * tail * gain, gl, gr, o.send ?? .5);
    }
}
const timp = (midi, start, gain, pan, seed) => drum(midi, start, gain, pan, seed);

// Frame drum / snare: band-limited skin noise with a short body tone.
function frame(start, gain, pan, seed) {
    const r = rng(seed), [gl, gr] = panGains(pan), off = Math.round(start * rate), n = Math.round(.45 * rate);
    let a = 0, b = 0, ph = 0;
    for (let i = 0; i < n; i++) {
        const t = i / rate, w = r() * 2 - 1;
        a += .35 * (w - a);
        b += .03 * (a - b);
        const skin = (a - b) * Math.exp(-t / .09);
        ph += 185 * (1 + .25 * Math.exp(-t / .02)) / rate;
        const body = Math.sin(tau * ph) * Math.exp(-t / .06);
        const tail = t > .35 ? Math.cos(.5 * Math.PI * (t - .35) / .1) ** 2 : 1;
        put(off + i, (1.6 * skin + .8 * body) * Math.min(1, t / .001) * tail * gain, gl, gr, .35);
    }
}

// Continuous drone whose partials all close their cycles at the loop seam.
function drone(midi, gain, pan, send) {
    const tab = stringTab(midi, 700), [gl, gr] = panGains(pan);
    const rates = [-6, 0, 5].map(c => loopFreq(hz(midi) * 2 ** (c / 1200)));
    const lfo = loopFreq(.07), lfo2 = loopFreq(.031);
    for (let i = 0; i < frames; i++) {
        const t = i / rate;
        let s = 0;
        for (const fr of rates) s += look(tab, fr * t);
        const e = .75 + .25 * Math.sin(tau * lfo * t) * Math.sin(tau * lfo2 * t + 1);
        put(i, s / 3 * gain * e, gl, gr, send);
    }
}

// Cavern air: slowly breathing filtered noise, cross-faded over the seam.
function wind(gain, seed) {
    const r = rng(seed), F = Math.round(3 * rate), n = frames + F;
    const ch = [[0, 0, 0, 0], [0, 0, 0, 0]];
    const lfoA = loopFreq(.045), lfoB = loopFreq(.017);
    for (let i = 0; i < n; i++) {
        const t = i / rate;
        const cut = 240 + 360 * (.5 + .5 * Math.sin(tau * lfoA * t) * Math.sin(tau * lfoB * t + .6));
        const c = 1 - Math.exp(-tau * cut / rate);
        const amp = gain * (.55 + .45 * Math.sin(tau * lfoB * t + 2) ** 2);
        const fade = i < F ? Math.sin(.5 * Math.PI * i / F) : i >= frames ? Math.cos(.5 * Math.PI * (i - frames) / F) : 1;
        const v = [];
        for (const s of ch) {
            s[0] += .02 * ((r() * 2 - 1) - s[0]); // brownish source
            s[1] += c * (s[0] * 8 - s[1]);
            s[2] += c * (s[1] - s[2]);
            v.push(s[2] * amp * fade);
        }
        put(i, v[0], 1, 0, .25);
        put(i, v[1], 0, 1, .25);
    }
}

// ---------- arrangement ----------
const CH = {
    Dm: { root: 38, third: 3, voicing: [50, 57, 62, 65] },
    C: { root: 36, third: 4, voicing: [48, 55, 60, 64] },
    Bb: { root: 46, third: 4, voicing: [46, 53, 58, 62] },
    Gm: { root: 43, third: 3, voicing: [43, 55, 58, 62] },
    A: { root: 45, third: 4, voicing: [45, 57, 61, 64] },
    F: { root: 41, third: 4, voicing: [53, 57, 60, 65] },
};
const A_SECTION = ['Dm', 'Dm', 'Bb', 'C', 'Dm', 'Gm', 'Bb', 'A'];
const B_SECTION = ['Dm', 'C', 'Bb', 'C', 'Dm', 'Bb', 'Gm', 'A'];
const C_SECTION = ['Gm', 'Dm', 'Bb', 'F', 'Gm', 'Dm', 'C', 'Dm'];
const progression = [...A_SECTION, ...B_SECTION, ...C_SECTION];
const barStart = b => b * barLen;

// Merge consecutive equal pitches into held spans: [midi, startHalfBar, endHalfBar].
function spansOf(slots) {
    const spans = [], open = new Map();
    slots.forEach((set, s) => {
        for (const [m, st] of open) if (!set.has(m)) { spans.push([m, st, s]); open.delete(m); }
        for (const m of set) if (!open.has(m)) open.set(m, s);
    });
    for (const [m, st] of open) spans.push([m, st, slots.length]);
    return spans;
}

// Shared bed: drone, air, bass, string pad. Identical in both loops so a cross-fade never dips.
at(BOTH, 'drone', () => { drone(38, .055, -.15, .3); drone(45, .035, .2, .3); });
at(BOTH, 'wind', () => wind(.03, 901));

// String pad. In the opening the top voice becomes a moving line with suspensions (half-bar steps);
// every note morphs between a dark and a bright filter, blooms after its attack and breathes.
// Top line for bars 1-8, two half-bar notes per bar, over Dm Dm Bb C Dm Gm Bb A.
const OPENING_LINE = [69, 69, 67, 65, 65, 62, 64, 67, 69, 72, 70, 67, 65, 62, 64, 69];
const half = barLen / 2, slots = [], lineSlots = [];
{
    progression.forEach((name, b) => {
        const v = CH[name].voicing;
        for (let h = 0; h < 2; h++) {
            const opening = b < 8;
            slots.push(new Set(opening ? v.slice(0, 3) : v));
            lineSlots.push(new Set(opening ? [OPENING_LINE[b * 2 + h]] : []));
        }
    });
}
const stringCommon = { detune: [-9, 0, 8], spread: .45, vib: .0012, vibRate: 4.1, chorus: .0022, send: .55 };
at(BOTH, 'strings', () => spansOf(slots).forEach(([m, s, e], k) => padNote(stringTab(m, 900), m, s * half, (e - s) * half + .25, .052, (k % 3 - 1) * .3,
    { ...stringCommon, attack: 1.5, release: 2.8, bright: stringTab(m, 2800), brightBase: .3, brightDepth: .28, bloom: .35, breathe: .35, seed: 100 + k })), [.5, 1]);
at(BOTH, 'strings', () => spansOf(lineSlots).forEach(([m, s, e], k) => padNote(stringTab(m, 1100), m, s * half, (e - s) * half + .15, .062, .15 * (k % 2 ? 1 : -1),
    { ...stringCommon, vib: .0032, vibRate: 5, attack: .7, release: 1.6, bright: stringTab(m, 3400), brightBase: .35, brightDepth: .3, bloom: .45, breathe: .3, seed: 160 + k })), [.25, 1]);

// ---------- exploration winds ----------
// Horn section: chord tones in staggered, swelling entries; brighter as it gets louder, like real brass.
at(EXPLORE, 'winds', () => {
    const r = rng(9100);
    progression.forEach((name, b) => {
        const v = CH[name].voicing, notes = b < 8 ? v.slice(0, 3) : v.slice(1, 3);
        const level = b < 8 ? .05 : b < 16 ? .036 : .026;
        notes.forEach((m, k) => {
            const late = r() * .35 * beat;
            padNote(hornTab(m, 700), m, barStart(b) + late, barLen - late + .1, level, (k - 1) * .4,
                { attack: .9 + r() * .6, release: 1.8, detune: [-6, 0, 5], spread: .25, vib: .0018, vibRate: 4.4, chorus: .001,
                  bright: hornTab(m, 2400), brightBase: .05, brightDepth: .05, brassy: .75, breathe: .6, swell: .2, breath: .05, send: .6, seed: 9200 + b * 4 + k });
        });
    });
});
// Clarinet carries the opening's moving top line.
at(EXPLORE, 'winds', () => {
    const line = [];
    OPENING_LINE.forEach(m => { const last = line[line.length - 1]; if (last && last[0] === m) last[1] += 2; else line.push([m, 2]); });
    line[line.length - 1][1] -= .5;
    line.push([null, .5]);
    phrase(clarinetTab, line, 0, .085, .3, { transpose: 0, glide: .06, attack: .12, release: .3, vib: .0025, vibRate: 5, breath: .22, send: .55, seed: 9300 });
});
// Bassoon: an unhurried walking bass in detached half notes through the whole loop.
// Off since 30 Nov: with horns and clarinet the owner found the mix too busy; the bass line already carries the root.
const BASSOON_ON = false;
const BASSOON = [
    50, 45, 50, 53, 46, 50, 48, 43, 50, 57, 55, 50, 46, 53, 45, 49,
    50, 53, 48, 52, 46, 50, 48, 55, 50, 57, 58, 53, 55, 50, 45, 52,
    43, 50, 50, 45, 46, 53, 41, 48, 43, 46, 50, 45, 48, 43, 50, 50,
];
if (BASSOON_ON) at(EXPLORE, 'winds', () => {
    const notes = [];
    BASSOON.forEach((m, k) => { if (k === BASSOON.length - 1 && m === BASSOON[k - 1]) { notes[notes.length - 2][1] += 2; return; } notes.push([m, 1.65], [null, .35]); });
    phrase(bassoonTab(48), notes, 0, .1, -.3, { transpose: 0, glide: .03, attack: .06, release: .18, vib: .0015, vibRate: 4.8, breath: .18, send: .45, seed: 9400 });
});

// Bass line, an octave below the chord root.
at(BOTH, 'bass', () => progression.forEach((name, b) => padNote(stringTab(CH[name].root, 600), CH[name].root, barStart(b), barLen + .2, .07, 0,
    { attack: .9, release: 2.2, detune: [-4, 4], vib: 0, vibRate: 1, breathe: .2, send: .25, seed: 200 + b })));

// Choir: exploration builds it through the sections; combat keeps a full choir throughout.
function choir(levelOf, highFrom, seedBase) {
    progression.forEach((name, b) => {
        const level = levelOf(b);
        if (!level) return;
        const v = CH[name].voicing.slice(1);
        v.forEach((m, k) => padNote(choirTab(m), m, barStart(b), barLen + .3, level, (k - 1) * .45,
            { attack: 1.4, release: 2.6, detune: [-11, -3, 4, 12], spread: .3, vib: .0035, vibRate: 5.2, swell: .25, send: .75, seed: seedBase + b * 7 + k }));
        if (b >= highFrom) padNote(choirTab(v[2] + 12), v[2] + 12, barStart(b), barLen + .3, level * .45, .15,
            { attack: 1.8, release: 2.6, detune: [-8, 0, 9], spread: .4, vib: .004, vibRate: 5.5, swell: .3, send: .85, seed: seedBase + 90 + b });
    });
}
at(EXPLORE, 'choir', () => choir(b => b < 4 ? 0 : b < 8 ? .04 : b < 16 ? .048 : .085, 16, 300));
at(COMBAT, 'choir', () => choir(b => b < 16 ? .07 : .085, 8, 400));

// Exploration: plucked arpeggios, eighths in A and a calmer quarter pattern under C.
at(EXPLORE, 'harp', () => {
    const r = rng(77);
    for (let b = 0; b < 8; b++) {
        const c = CH[progression[b]], base = c.voicing[0];
        const shape = [0, 7, 12, c.third + 12, 19, c.third + 12, 12, 7];
        shape.forEach((iv, k) => pluck(base + iv, barStart(b) + k * beat * .5 + (r() - .5) * .02,
            (k === 0 ? .16 : .11) * (.85 + .3 * r()) * (b < 1 ? .6 : 1), (k % 2 ? .35 : -.25), 500 + b * 8 + k, .4 + .2 * r()));
    }
    for (let b = 16; b < 24; b++) {
        const c = CH[progression[b]], base = c.voicing[0];
        [0, 7, 12, c.third + 12].forEach((iv, k) => pluck(base + iv, barStart(b) + k * beat + (r() - .5) * .02,
            .09 * (.85 + .3 * r()), (k % 2 ? .4 : -.3), 700 + b * 4 + k, .35));
    }
});

// Melodies. The B theme is a flute when exploring and a low horn in combat; the C horn theme is shared.
const fluteOpts = { transpose: 0, glide: .045, attack: .07, release: .22, vib: .0042, vibRate: 5.3, breath: .35, send: .5 };
const hornOpts = { transpose: -12, glide: .07, attack: .22, release: .4, vib: .0025, vibRate: 4.6, breath: .08, send: .5 };
const B_THEME = [
    [74, 1.5], [72, .5], [69, 2],
    [67, 1], [69, 1], [64, 2],
    [65, 1.5], [67, .5], [62, 2],
    [64, 1], [67, 1], [72, 2],
    [74, 1.5], [76, .5], [77, 2, 1.1],
    [74, 1], [72, 1], [70, 2],
    [69, 1], [70, 1], [67, 2],
    [69, 3], [null, 1],
];
const C_THEME = [
    [74, 2], [70, 2],
    [69, 2], [65, 2],
    [70, 1], [69, 1], [65, 2],
    [72, 4, 1.1],
    [70, 2], [74, 2],
    [69, 3], [67, 1],
    [64, 2], [67, 2],
    [62, 3], [null, 1],
];
at(EXPLORE, 'lead', () => {
    phrase(fluteTab, [[74, 1.5], [72, .5], [69, 2], [70, 3], [null, 1]], barStart(4) + beat * 2, .07, .25, { ...fluteOpts, seed: 11 });
    phrase(fluteTab, B_THEME, barStart(8), .11, .2, { ...fluteOpts, seed: 12 });
    phrase(fluteTab, C_THEME.slice(8), barStart(20), .06, .35, { ...fluteOpts, seed: 14 });
});
at(BOTH, 'horn', () => phrase(hornTab(62), C_THEME, barStart(16), .12, -.2, { ...hornOpts, seed: 13 }));
at(COMBAT, 'horn', () => phrase(hornTab(62, 1300), B_THEME, barStart(8), .14, -.1, { ...hornOpts, attack: .12, seed: 15 }));

// Bells and the exploration timpani (roll into C, downbeats under it).
at(BOTH, 'bell', () => { bell(50, 0, .11, -.35); bell(50, barStart(16), .08, .4); });
at(EXPLORE, 'timp', () => {
    const r = rng(31), rollStart = barStart(15) + beat, rollEnd = barStart(16);
    for (let t = rollStart, k = 0; t < rollEnd - .05; t += .11, k++) {
        const x = (t - rollStart) / (rollEnd - rollStart);
        timp(38, t + (r() - .5) * .01, (.025 + .1 * x * x) * (.85 + .3 * r()), -.1, 1000 + k);
    }
    for (let b = 16; b < 24; b++) {
        const root = CH[progression[b]].root, m = root > 45 ? root - 12 : root;
        timp(m, barStart(b), b === 16 ? .2 : .085, -.1, 1200 + b);
        if (b % 2 === 1) timp(m, barStart(b) + beat * 3.5, .05, -.1, 1300 + b);
    }
});

// ---------- combat layer ----------
// War drums in sixteenths: low drum K/k, frame drum S/s, one pattern per section, fills every fourth bar.
const PATTERNS = [
    { K: [0, 10], k: [3, 6, 8, 13], S: [4, 12], s: [15] },
    { K: [0, 6, 10], k: [3, 8, 11, 13, 14], S: [4, 12], s: [2, 7, 15] },
    { K: [0, 3, 6, 8, 10, 13], k: [11, 14, 15], S: [4, 12], s: [1, 7, 9] },
];
at(COMBAT, 'drums', () => {
    const r = rng(2024);
    const hum = () => (r() - .5) * .012;
    for (let b = 0; b < bars; b++) {
        const p = PATTERNS[Math.floor(b / 8)], t0 = barStart(b), fill = b % 4 === 3;
        for (const s of p.K) drum(38, t0 + s * step16 + hum(), (s === 0 ? .26 : .19) * (.9 + .2 * r()), -.05, 3000 + b * 16 + s,
            { len: .9, decay: .35, noise: 3, bend: .09, send: .35 });
        for (const s of p.k) if (!(fill && s >= 12)) drum(33, t0 + s * step16 + hum(), .13 * (.85 + .3 * r()), .1, 3400 + b * 16 + s,
            { len: .7, decay: .3, noise: 2.5, bend: .07, send: .3 });
        for (const s of p.S) frame(t0 + s * step16 + hum(), .2 * (.9 + .2 * r()), .2, 3800 + b * 16 + s);
        for (const s of p.s) if (!(fill && s >= 12)) frame(t0 + s * step16 + hum(), .065 * (.8 + .4 * r()), .3, 4200 + b * 16 + s);
        if (fill) {
            for (let k = 0; k < 8; k++) frame(t0 + (12 + k * .5) * step16 + hum(), (.06 + .03 * k) * (.9 + .2 * r()), .25 - k * .06, 4600 + b * 8 + k);
            drum(38, t0 + 14 * step16, .2, -.05, 5000 + b, { len: .9, decay: .35, noise: 3, bend: .09, send: .35 });
        }
    }
});

// Galloping low-string ostinato on the chord root and fifth, with an octave-lower pulse under it.
at(COMBAT, 'ostinato', () => {
    const gallop = [0, 2, 3, 4, 6, 7, 8, 10, 11, 12, 14, 15];
    for (let b = 0; b < bars; b++) {
        const c = CH[progression[b]], root = c.voicing[0] > 47 ? c.voicing[0] - 12 : c.voicing[0];
        for (const s of gallop) {
            const m = s === 6 || s === 7 ? root + 7 : s === 12 ? root + 12 : root;
            const accent = s % 4 === 0 ? 1 : .72;
            padNote(stringTab(m, 2200), m, barStart(b) + s * step16, .1, .16 * accent, s % 2 ? .2 : -.2,
                { attack: .004, release: .09, detune: [-6, 6], spread: .3, vib: 0, vibRate: 1, send: .3, seed: 6000 + b * 16 + s });
        }
        for (const s of [0, 4, 8, 12]) padNote(stringTab(root - 12, 900), root - 12, barStart(b) + s * step16, .16, .1, 0,
            { attack: .006, release: .14, detune: [0], vib: 0, vibRate: 1, send: .2, seed: 6600 + b * 4 + s });
    }
});

// Brass chord stabs on the downbeat, plus a syncopated push from the second section on.
at(COMBAT, 'brass', () => {
    for (let b = 0; b < bars; b++) {
        const v = CH[progression[b]].voicing, hits = b < 8 ? [[0, .5]] : [[0, .45], [10, .3]];
        for (const [s, len] of hits)
            v.forEach((m, k) => padNote(hornTab(m, 1600), m, barStart(b) + s * step16, len, s ? .055 : .075, (k - 1.5) * .25,
                { attack: .025, release: .35, detune: [-7, 5], spread: .2, vib: .002, vibRate: 5, send: .45, seed: 7000 + b * 40 + s * 4 + k }));
    }
});

// High tremolo strings over the first and last sections.
at(COMBAT, 'tremolo', () => {
    for (let b = 0; b < bars; b++) {
        if (b >= 8 && b < 16) continue;
        const v = CH[progression[b]].voicing;
        [v[2] + 12, v[3] + 12].forEach((m, k) => padNote(stringTab(m, 3000), m, barStart(b), barLen, .045, k ? .5 : -.5,
            { attack: .3, release: .5, detune: [-5, 6], spread: .2, vib: .002, vibRate: 5.8, trem: step16 / 2, send: .5, seed: 8000 + b * 2 + k }));
    }
});

// ---------- tape speed: stretch the composed score (lower and longer), circularly ----------
const N = Math.round(frames / SPEED);
const wrapN = i => ((i % N) + N) % N;
const loopFreqN = f => Math.max(1, Math.round(f * N / rate)) / (N / rate);
function stretch(x) {
    // Catmull-Rom read of the circular buffer; slowing only lowers content, the tape low-pass removes the images.
    const y = new Float32Array(N), k0 = frames / N;
    for (let i = 0; i < N; i++) {
        const p = i * k0, k = Math.floor(p), f = p - k;
        const a = x[wrap(k - 1)], b = x[wrap(k)], c = x[wrap(k + 1)], d = x[wrap(k + 2)];
        y[i] = b + .5 * f * (c - a + f * (2 * a - 5 * b + 4 * c - d + f * (3 * (b - c) + d - a)));
    }
    return y;
}
for (const name of BOTH) {
    const b = BUS[name];
    b.dl = stretch(b.dl); b.dr = stretch(b.dr); b.sl = stretch(b.sl); b.sr = stretch(b.sr);
}

// ---------- hall reverb (Freeverb topology, processed twice around the loop) ----------
function reverb(inL, inR, room, damp) {
    const scale = rate / 44100 * 1.25;
    const combT = [1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617], apT = [556, 441, 341, 225];
    const mk = (n) => ({ b: new Float32Array(Math.round(n * scale)), i: 0, f: 0 });
    const sides = [0, 23].map(spread => ({ combs: combT.map(n => mk(n + spread)), aps: apT.map(n => mk(n + spread)) }));
    const fb = room * .28 + .7, d1 = damp, d2 = 1 - damp;
    const outL = new Float32Array(N), outR = new Float32Array(N);
    const pre = Math.round(.045 * rate);
    for (let pass = 0; pass < 2; pass++)
        for (let i = 0; i < N; i++) {
            const j = wrapN(i - pre), x = (inL[j] + inR[j]) * .015;
            for (let sIdx = 0; sIdx < 2; sIdx++) {
                const side = sides[sIdx];
                let s = 0;
                for (const c of side.combs) {
                    const o = c.b[c.i];
                    c.f = o * d2 + c.f * d1;
                    c.b[c.i] = x + c.f * fb;
                    if (++c.i >= c.b.length) c.i = 0;
                    s += o;
                }
                for (const a of side.aps) {
                    const o = a.b[a.i];
                    a.b[a.i] = s + o * .5;
                    if (++a.i >= a.b.length) a.i = 0;
                    s = o - s;
                }
                if (pass === 1) (sIdx ? outR : outL)[i] = s;
            }
        }
    return [outL, outR];
}
const rms = a => { let s = 0; for (let i = 0; i < a.length; i++) s += a[i] * a[i]; return Math.sqrt(s / a.length); };

// One wet gain for both loops keeps the shared bed equally reverberant in each.
const wet = {};
for (const name of BOTH) wet[name] = reverb(BUS[name].sl, BUS[name].sr, .93, .38);
const wetGain = .85 * (rms(BUS.explore.dl) + rms(BUS.explore.dr)) / (rms(wet.explore[0]) + rms(wet.explore[1]) || 1);

function circularFilter(x, step) {
    const y = new Float32Array(N), st = { a: 0, b: 0, c: 0, d: 0 };
    for (let pass = 0; pass < 2; pass++)
        for (let i = 0; i < N; i++) { const v = step(x[i], st); if (pass) y[i] = v; }
    return y;
}
const lpC = 1 - Math.exp(-tau * 9000 / rate), hpC = 1 - Math.exp(-tau * 30 / rate);
const tapeFilter = (v, s) => {
    s.a += lpC * (v - s.a);
    s.b += lpC * (s.a - s.b);
    s.c += hpC * (s.b - s.c);
    s.d += hpC * ((s.b - s.c) - s.d);
    return s.b - s.c - s.d;
};
// Identical wow/flutter in both loops keeps them phase-aligned for the cross-fade.
function tape(name) {
    const b = BUS[name], [wl, wr] = wet[name];
    const mL = new Float32Array(N), mR = new Float32Array(N);
    for (let i = 0; i < N; i++) {
        mL[i] = b.dl[i] * .8 + wetGain * (wl[i] * .85 + wr[i] * .15);
        mR[i] = b.dr[i] * .8 + wetGain * (wr[i] * .85 + wl[i] * .15);
    }
    const wow = loopFreqN(.31), flutter = loopFreqN(6.1), tL = new Float32Array(N), tR = new Float32Array(N);
    for (let i = 0; i < N; i++) {
        const t = i / rate;
        const d = 70 + 36 * Math.sin(tau * wow * t) + .4 * Math.sin(tau * flutter * t);
        const p = i - d, k = Math.floor(p), fr = p - k, a = wrapN(k), c = wrapN(k + 1);
        tL[i] = mL[a] + (mL[c] - mL[a]) * fr;
        tR[i] = mR[a] + (mR[c] - mR[a]) * fr;
    }
    return [circularFilter(tL, tapeFilter), circularFilter(tR, tapeFilter)];
}
const mixes = {};
for (const name of BOTH) mixes[name] = tape(name);

// Common gain staging: the louder combat loop sets the drive, so the pair keeps its level relation.
let pre = 0;
for (const name of BOTH) for (const ch of mixes[name]) for (let i = 0; i < N; i++) pre = Math.max(pre, Math.abs(ch[i]));
const drive = 1.4, norm = 1 / Math.tanh(drive);
for (const name of BOTH) {
    const r = rng(name === 'explore' ? 4242 : 4343);
    let pl = 0, pr = 0;
    const [mL, mR] = mixes[name];
    for (let i = 0; i < N; i++) {
        mL[i] = Math.tanh(drive * mL[i] / pre) * norm;
        mR[i] = Math.tanh(drive * mR[i] / pre) * norm;
        const nl = r() * 2 - 1, nr = r() * 2 - 1;
        mL[i] += (nl - pl) * .0016; // first-difference = high-passed tape hiss
        mR[i] += (nr - pr) * .0016;
        pl = nl; pr = nr;
    }
}
let post = 0;
for (const name of BOTH) for (const ch of mixes[name]) for (let i = 0; i < N; i++) post = Math.max(post, Math.abs(ch[i]));
const gainOut = 10 ** (-3 / 20) / post;

// ---------- write ----------
function writeWav(file, l, r, n) {
    const buf = Buffer.alloc(44 + n * 4);
    buf.write('RIFF', 0); buf.writeUInt32LE(36 + n * 4, 4); buf.write('WAVE', 8);
    buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20); buf.writeUInt16LE(2, 22);
    buf.writeUInt32LE(rate, 24); buf.writeUInt32LE(rate * 4, 28); buf.writeUInt16LE(4, 32); buf.writeUInt16LE(16, 34);
    buf.write('data', 36); buf.writeUInt32LE(n * 4, 40);
    for (let i = 0; i < n; i++) { buf.writeInt16LE(l[i], 44 + i * 4); buf.writeInt16LE(r[i], 46 + i * 4); }
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, buf);
}
const FILES = { explore: 'DungeonSynthExplore.wav', combat: 'DungeonSynthCombat.wav' };
const pcm = {};
for (const name of BOTH) {
    const dither = rng(name === 'explore' ? 99 : 98);
    const toInt = v => Math.max(-32768, Math.min(32767, Math.round(v * 32767 + dither() - dither())));
    const [mL, mR] = mixes[name], l = new Int16Array(N), r = new Int16Array(N);
    for (let i = 0; i < N; i++) { l[i] = toInt(mL[i] * gainOut); r[i] = toInt(mR[i] * gainOut); }
    pcm[name] = [l, r];
    writeWav(path.join(outDir, FILES[name]), l, r, N);
}

// ---------- metrics ----------
const db = v => 20 * Math.log10(Math.max(v, 1e-9));
function measure(name) {
    const [l, r] = pcm[name];
    const sec = (b0, b1) => {
        const s = Math.round(barStart(b0) / SPEED * rate), e = Math.round(barStart(b1) / SPEED * rate);
        let acc = 0;
        for (let i = s; i < e; i++) acc += (l[i] / 32768) ** 2 + (r[i] / 32768) ** 2;
        return +db(Math.sqrt(acc / ((e - s) * 2))).toFixed(2);
    };
    let peak = 0, sumStep = 0;
    for (let i = 0; i < N; i++) {
        peak = Math.max(peak, Math.abs(l[i]), Math.abs(r[i]));
        if (i) sumStep += Math.abs(l[i] - l[i - 1]);
    }
    const seam = Math.max(Math.abs(l[0] - l[N - 1]), Math.abs(r[0] - r[N - 1]));
    const e = BUS[name].energy, total = Object.values(e).reduce((a, b) => a + b, 0);
    return {
        file: FILES[name], peakDbfs: +db(peak / 32768).toFixed(2), rmsDbfs: sec(0, bars),
        sectionRmsDbfs: { A: sec(0, 8), B: sec(8, 16), C: sec(16, 24) },
        seamStep: seam, meanStep: +(sumStep / N).toFixed(1),
        stemShare: Object.fromEntries(Object.entries(e).map(([k, v]) => [k, +(v / total).toFixed(3)])),
    };
}
const metrics = { seconds: +(N / rate).toFixed(4), frames: N, rate, channels: 2, speed: SPEED, composedBpm: bpm, playedBpm: +(bpm * SPEED).toFixed(2), bars, explore: measure('explore'), combat: measure('combat') };

// ---------- optional transition preview, using the runtime blend rule ----------
if (demoPath) {
    // Mirrors CombatMusicBlend defaults: 1.5 s rise, 8 s hold after the last combat fact, 6 s release.
    const seconds = 150, n = seconds * rate, l = new Int16Array(n), r = new Int16Array(n);
    let mix = 0, hold = 0;
    const facts = [];
    for (let t = 38; t <= 92; t += 3) facts.push(t);
    let next = 0;
    for (let i = 0; i < n; i++) {
        const t = i / rate, dt = 1 / rate;
        while (next < facts.length && facts[next] <= t) { hold = 8; next++; }
        hold = Math.max(0, hold - dt);
        mix = hold > 0 ? Math.min(1, mix + dt / 1.5) : Math.max(0, mix - dt / 6);
        const ge = Math.cos(mix * Math.PI / 2), gc = Math.sin(mix * Math.PI / 2), j = i % N;
        l[i] = Math.max(-32768, Math.min(32767, Math.round(pcm.explore[0][j] * ge + pcm.combat[0][j] * gc)));
        r[i] = Math.max(-32768, Math.min(32767, Math.round(pcm.explore[1][j] * ge + pcm.combat[1][j] * gc)));
    }
    writeWav(demoPath, l, r, n);
    metrics.transitionPreview = { file: demoPath, seconds, combatFactsFrom: 38, combatFactsTo: 92, riseSeconds: 1.5, holdSeconds: 8, releaseSeconds: 6 };
}
if (metricsPath) fs.writeFileSync(metricsPath, JSON.stringify(metrics, null, 2));
console.log(JSON.stringify(metrics, null, 2));
