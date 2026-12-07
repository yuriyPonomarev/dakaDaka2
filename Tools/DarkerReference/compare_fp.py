"""Compare the reference first-person weapon path (player_fp_study.py output) with ours (our_fp_motion.py port).

usage: python compare_fp.py (numpy from the user site, so no -I) <study root D:/DarkAndDarker-study> <out dir>
Writes <out>/compare_<weapon>.md, .json and .svg (screen paths, each game in its own field of view).
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import our_fp_motion as our  # noqa: E402

REF_TAN_X = math.tan(math.radians(53.0))
REF_TAN_Y = REF_TAN_X * 9 / 16
OUR_TAN_Y = math.tan(math.radians(34.0))  # GameConfig.fieldOfView 68 (vertical)
OUR_TAN_X = OUR_TAN_Y * 16 / 9

PAIRS = [  # our weapon asset, reference folder, reference chain
    ('Weapon_ArmingSword.asset', 'ArmingSword', ['AM_ArmingSword_Stand_Attack_01', 'AM_ArmingSword_Stand_Attack_02', 'AM_ArmingSword_Stand_Attack_03']),
    ('Weapon_AshenShortSword.asset', 'ShortSword', ['AM_ShortSword_Attack_01', 'AM_ShortSword_Attack_02', 'AM_ShortSword_Attack_03']),
    ('Weapon_EmberRapier.asset', 'Rapier', ['AM_Rapier_Stand_Attack_01', 'AM_Rapier_Stand_Attack_02', 'AM_Rapier_Stand_Attack_03', 'AM_Rapier_Stand_Attack_4']),
    ('Weapon_TwoHandedSword.asset', 'Zweihander', ['AM_Zweihander_Stand_Attack_01', 'AM_Zweihander_Stand_Attack_02', 'AM_Zweihander_Stand_Attack_03']),
]


def view_angles(d):
    return math.degrees(math.atan2(d[0], d[2])), math.degrees(math.atan2(d[1], math.hypot(d[0], d[2])))


def screen(p, tx, ty):
    if p[2] <= 0.01:
        return None
    return p[0] / p[2] / tx, p[1] / p[2] / ty


def seen(s):
    return s is not None and abs(s[0]) <= 1 and abs(s[1]) <= 1


def ref_chain(study, names, mirror=False):
    """Montages played back to back, each next one starting at the previous one's Transition. mirror: a left-hand
    weapon (the reference short sword is an off-hand weapon) shown as if held in the right hand (x negated)."""
    by = {m['name']: m for m in study['montages']}
    rows, t0 = [], 0.0
    for i, n in enumerate(names):
        m = by.get(n)
        if not m:
            continue
        tr = [x['time'] for x in m['marks'] if x['tag'] == 'Event.Attack.Transition']
        last = i == len(names) - 1 or not tr
        end = m['length'] if last else tr[0]
        w = m['hit_windows'][0] if m['hit_windows'] else None
        for s in m['samples']:
            if s['t'] > end + 1e-6:
                break
            ph = 'idle' if not w else 'wind-up' if s['t'] < w['open'] else 'active' if s['t'] <= w['close'] else 'recovery'
            if last and tr and s['t'] > tr[0]:
                ph = 'return'
            g = s['grip']['local']
            tip = s['tip']['local']
            d = [tip[k] - g[k] for k in range(3)]
            if mirror:
                g, d = [-g[0], g[1], g[2]], [-d[0], d[1], d[2]]
            rows.append({'t': round(t0 + s['t'], 4), 'step': i, 'name': n, 'phase': ph,
                         'grip': [g[0] / 100, g[1] / 100, g[2] / 100], 'blade': d})
        t0 += end
    return rows


def describe(rows, tx, ty, blade_len):
    """Per step and phase: grip start/end (m), screen start/end, share of frames with the grip and the tip on screen."""
    out = []
    keys = []
    for r in rows:
        k = (r['step'], r['phase'])
        if k not in keys:
            keys.append(k)
    for k in keys:
        rs = [r for r in rows if (r['step'], r['phase']) == k]
        g0, g1 = rs[0]['grip'], rs[-1]['grip']
        vis_g = sum(seen(screen(r['grip'], tx, ty)) for r in rs) / len(rs)
        tips = [[r['grip'][i] + our.norm(r['blade'])[i] * blade_len for i in range(3)] for r in rs]
        vis_t = sum(seen(screen(p, tx, ty)) for p in tips) / len(rs)
        a0, a1 = view_angles(our.norm(rs[0]['blade'])), view_angles(our.norm(rs[-1]['blade']))
        out.append({'step': k[0], 'phase': k[1], 'from': rs[0]['t'], 'to': rs[-1]['t'],
                    'grip_start': [round(x, 2) for x in g0], 'grip_end': [round(x, 2) for x in g1],
                    'grip_screen_start': screen(g0, tx, ty), 'grip_screen_end': screen(g1, tx, ty),
                    'grip_seen': round(vis_g, 2), 'tip_seen': round(vis_t, 2),
                    'blade_start': [round(a0[0]), round(a0[1])], 'blade_end': [round(a1[0]), round(a1[1])]})
    return out


def svg(weapon, ref_rows, our_rows, blade_len, path):
    W, H, pad = 480, 270, 24
    steps = sorted({r['step'] for r in ref_rows} | {r['step'] for r in our_rows})
    cols = len(steps)
    width = cols * (W + pad) + pad
    height = 2 * (H + pad) + 60
    colors = {'wind-up': '#3b82f6', 'active': '#ef4444', 'recovery': '#22c55e', 'return': '#a3a3a3', 'idle': '#a3a3a3'}
    out = ['<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d" font-family="sans-serif" font-size="12">' % (width, height, width, height),
           '<rect width="100%" height="100%" fill="#111"/>',
           '<text x="%d" y="18" fill="#eee" font-size="15">%s: grip path (dots) and blade (lines) as each game shows it. Top: reference (FOV 106 h). Bottom: ours (FOV 68 v). Blue wind-up, red active, green recovery, grey return.</text>' % (pad, weapon)]
    for row, (label, rows, tx, ty) in enumerate((('reference', ref_rows, REF_TAN_X, REF_TAN_Y), ('ours', our_rows, OUR_TAN_X, OUR_TAN_Y))):
        for c, st in enumerate(steps):
            x0, y0 = pad + c * (W + pad), 40 + row * (H + pad)
            out.append('<rect x="%d" y="%d" width="%d" height="%d" fill="#1d1d1d" stroke="#555"/>' % (x0, y0, W, H))
            out.append('<line x1="%d" y1="%d" x2="%d" y2="%d" stroke="#333"/>' % (x0 + W / 2, y0, x0 + W / 2, y0 + H))
            out.append('<line x1="%d" y1="%d" x2="%d" y2="%d" stroke="#333"/>' % (x0, y0 + H / 2, x0 + W, y0 + H / 2))
            rs = [r for r in rows if r['step'] == st]
            name = rs[0].get('name') or rs[0].get('pattern') if rs else ''
            out.append('<text x="%d" y="%d" fill="#bbb">%s %d: %s</text>' % (x0 + 4, y0 + 14, label, st + 1, name))

            def px(s):
                return x0 + W / 2 + s[0] * W / 2, y0 + H / 2 - s[1] * H / 2
            for r in rs:
                g = r['grip']
                d = our.norm(r['blade'])
                tip = [g[i] + d[i] * blade_len for i in range(3)]
                sg, stp = screen(g, tx, ty), screen(tip, tx, ty)
                col = colors.get(r['phase'], '#fff')
                if sg and stp and abs(sg[0]) < 6 and abs(sg[1]) < 6 and abs(stp[0]) < 6 and abs(stp[1]) < 6:
                    a, b = px(sg), px(stp)
                    out.append('<line x1="%.1f" y1="%.1f" x2="%.1f" y2="%.1f" stroke="%s" stroke-opacity="0.35"/>' % (a[0], a[1], b[0], b[1], col))
                if sg and abs(sg[0]) < 6 and abs(sg[1]) < 6:
                    a = px(sg)
                    out.append('<circle cx="%.1f" cy="%.1f" r="3" fill="%s"/>' % (a[0], a[1], col))
    out.append('</svg>')
    with open(path, 'w', encoding='utf-8') as f:
        f.write('\n'.join(out))


def fmt_xy(s):
    return '(%+.2f, %+.2f)%s' % (s[0], s[1], '' if seen(s) else ' off') if s else 'behind'


def main():
    study_root, out_dir = sys.argv[1], sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    for asset, ref, names in PAIRS:
        sp = os.path.join(study_root, 'Player', ref, 'fp_study.json')
        if not os.path.exists(sp):
            print('no study for', ref)
            continue
        study = json.load(open(sp, encoding='utf-8'))
        blade_len = (study['weapon_mesh'].get('length_cm') or 80) / 100
        pats, steps, two, ripo = our.weapon_chain(asset)
        ours = our.chain([pats[i] for i in steps], two)
        for r in ours:
            r['grip'] = list(r['hand'])
            r['blade'] = list(r['blade'])
        refs = ref_chain(study, names, mirror=study.get('attach') == 'weapon_l')
        res = {'weapon': asset, 'reference': ref, 'chain_ref': names, 'chain_ours': [pats[i].id for i in steps],
               'two_handed': two, 'blade_len': blade_len,
               'ref': describe(refs, REF_TAN_X, REF_TAN_Y, blade_len), 'ours': describe(ours, OUR_TAN_X, OUR_TAN_Y, blade_len),
               'ref_total': refs[-1]['t'] if refs else None, 'ours_total': ours[-1]['t'] if ours else None}
        base = os.path.join(out_dir, 'compare_' + ref)
        json.dump(res, open(base + '.json', 'w', encoding='utf-8'), indent=1, default=list)
        svg(ref, refs, ours, blade_len, base + '.svg')
        png(ref, refs, ours, blade_len, base + '.png')
        L = ['# %s vs our %s (first person)' % (ref, asset), '',
             'Reference chain: %s. Ours: %s%s.' % (', '.join(names), ', '.join(res['chain_ours']), ', two-handed' if two else ''),
             'Grip in the aim frame (m: right, up, forward); screen in each game\'s own field of view (-1..1); blade yaw/pitch in the view (deg; yaw + right, pitch + up).', '',
             '| step | phase | who | s | grip start -> end (m) | screen start -> end | grip seen | tip seen | blade start -> end |',
             '|---|---|---|---|---|---|---|---|---|']
        for who, rows in (('ref', res['ref']), ('ours', res['ours'])):
            pass
        steps_all = sorted({d['step'] for d in res['ref']} | {d['step'] for d in res['ours']})
        for st in steps_all:
            for ph in ('idle', 'wind-up', 'active', 'recovery', 'return'):
                for who in ('ref', 'ours'):
                    for d in res[who]:
                        if d['step'] == st and d['phase'] == ph:
                            L.append('| %d | %s | %s | %.2f-%.2f | %s -> %s | %s -> %s | %d%% | %d%% | %s/%s -> %s/%s |' % (
                                st + 1, ph, who, d['from'], d['to'], d['grip_start'], d['grip_end'],
                                fmt_xy(d['grip_screen_start']), fmt_xy(d['grip_screen_end']), d['grip_seen'] * 100, d['tip_seen'] * 100,
                                d['blade_start'][0], d['blade_start'][1], d['blade_end'][0], d['blade_end'][1]))
        open(base + '.md', 'w', encoding='utf-8').write('\n'.join(L) + '\n')
        print(ref, 'ref total %.2f s, ours %.2f s ->' % (res['ref_total'] or 0, res['ours_total'] or 0), base)



# ---------------------------------------------------------------- PNG (no plotting library on this machine)
def write_png(path, img):
    import struct
    import zlib
    import numpy as np
    h, w, _ = img.shape
    raw = b''.join(b'\x00' + img[y].astype(np.uint8).tobytes() for y in range(h))

    def chunk(t, d):
        return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    with open(path, 'wb') as f:
        f.write(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 2, 0, 0, 0))
                + chunk(b'IDAT', zlib.compress(raw, 6)) + chunk(b'IEND', b''))


def png(weapon, ref_rows, our_rows, blade_len, path, cell=(480, 270), pad=16):
    import numpy as np
    W, H = cell
    steps = sorted({r['step'] for r in ref_rows} | {r['step'] for r in our_rows})
    img = np.full((2 * (H + pad) + pad, len(steps) * (W + pad) + pad, 3), 17, dtype=np.float32)
    cols = {'wind-up': (59, 130, 246), 'active': (239, 68, 68), 'recovery': (34, 197, 94), 'return': (160, 160, 160), 'idle': (160, 160, 160)}

    def blend(x, y, c, a):
        if 0 <= y < img.shape[0] and 0 <= x < img.shape[1]:
            img[y, x] = img[y, x] * (1 - a) + np.array(c) * a

    def line(p, q, c, a, x0, y0):
        n = int(max(abs(q[0] - p[0]), abs(q[1] - p[1]))) + 1
        for i in range(n + 1):
            x = p[0] + (q[0] - p[0]) * i / n
            y = p[1] + (q[1] - p[1]) * i / n
            if x0 <= x < x0 + W and y0 <= y < y0 + H:
                blend(int(x), int(y), c, a)

    for row, (rows, tx, ty) in enumerate(((ref_rows, REF_TAN_X, REF_TAN_Y), (our_rows, OUR_TAN_X, OUR_TAN_Y))):
        for c, st in enumerate(steps):
            x0, y0 = pad + c * (W + pad), pad + row * (H + pad)
            img[y0:y0 + H, x0:x0 + W] = 30
            img[y0 + H // 2, x0:x0 + W] = 48
            img[y0:y0 + H, x0 + W // 2] = 48
            for r in [r for r in rows if r['step'] == st]:
                g = r['grip']
                d = our.norm(r['blade'])
                col = cols.get(r['phase'], (255, 255, 255))
                # the blade drawn as a 3D segment clipped at the near plane, projected
                pts = []
                for k in range(0, 41):
                    p = [g[i] + d[i] * blade_len * k / 40 for i in range(3)]
                    s = screen(p, tx, ty)
                    pts.append(None if s is None else (x0 + W / 2 + s[0] * W / 2, y0 + H / 2 - s[1] * H / 2))
                for a, b in zip(pts, pts[1:]):
                    if a and b and abs(a[0] - b[0]) < W and abs(a[1] - b[1]) < H:
                        line(a, b, col, 0.25, x0, y0)
                if pts[0]:
                    cx, cy = pts[0]
                    for dx in range(-3, 4):
                        for dy in range(-3, 4):
                            if dx * dx + dy * dy <= 9 and x0 <= cx + dx < x0 + W and y0 <= cy + dy < y0 + H:
                                blend(int(cx + dx), int(cy + dy), col, 1.0)
            img[y0, x0:x0 + W] = img[y0 + H - 1, x0:x0 + W] = 90
            img[y0:y0 + H, x0] = img[y0:y0 + H, x0 + W - 1] = 90
    write_png(path, img)


if __name__ == '__main__':
    main()
