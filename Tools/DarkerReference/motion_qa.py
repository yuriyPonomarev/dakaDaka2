"""Jerk and flip check of stick-skeleton clips (ours from EmberdelveBodyBonesExport, or the reference's bones/*.json).

usage: python motion_qa.py <clip.json | folder> [...] [--out report.md] [--flip 45] [--blade 25] [--jump 6] [--edge 0.1] [--straight 0.2]
       [--ref D:/DarkAndDarker-study/Player/<Weapon>/bones]
  (numpy from the user site: run without -I)

Per clip, on the 30 Hz frames:
- hand flip: the hand's turn about its forearm changes by more than --flip degrees in one frame (6 Dec: the thrust's
  161-degree turn and back); frames with the elbow within about 12 degrees of straight are left out, because the
  upper arm then gives no reference for the turn;
- blade out-and-back: the weapon line turns by --blade degrees or more and within 4 frames comes back by more than
  half of it;
- joint out-and-back: a hand or an elbow steps --jump cm or more and within 4 frames comes back by more than half
  (6 Dec: the riposte's 16 cm elbow jump);
- jerk: the largest change of velocity of the tip, grip, hands and elbows, with its ratio to the clip's median
  (reported, not flagged: fast strikes have real peaks; the median is floored at 0.1 cm/frame^2 for still points).
With --ref the same check runs on the reference clip of the same name, and a finding it shares (same kind and joint
within 0.15 s) is marked "ref too": the reference moves that way itself. A finding within --edge seconds of the
first or last frame is marked "edge": first read it as the hand-over from the step before or the export's length,
then blame the keys (stick comparison note). Exit code 1 if a finding is neither at an edge nor shared with the
reference. The in-engine gate is AnatomyRangeTests.BodiesTurnTheirHandsWithoutFlips (60 Hz); this is the offline
counterpart for exported sticks and for the reference itself.
"""
import argparse
import glob
import json
import os
import sys

import numpy as np


def signed_angle(a, b, n):
    a = a - n * (a @ n)
    b = b - n * (b @ n)
    na, nb = np.linalg.norm(a), np.linalg.norm(b)
    if na < 1e-6 or nb < 1e-6:
        return 0.0
    return float(np.degrees(np.arctan2(np.cross(a / na, b / nb) @ n, (a / na) @ (b / nb))))


def out_and_back(P, thr, ts):
    """Steps of at least thr whose next 4 frames return by more than half of the step."""
    found = []
    for i in range(len(P) - 2):
        step = np.linalg.norm(P[i + 1] - P[i])
        if step < thr:
            continue
        for j in range(i + 2, min(i + 6, len(P))):
            if np.linalg.norm(P[j] - P[i]) < step * .5:
                found.append((ts[i + 1], step, ts[j]))
                break
    return found


def check(path, a):
    d = json.load(open(path, encoding='utf-8'))
    fr = d.get('frames') or []
    if len(fr) < 3:
        return None
    J = d['joints']
    ts = np.array([x['t'] for x in fr], float)
    T = ts[-1]
    P = np.array([x['p'] for x in fr], float)
    edge = lambda t: 'edge' if t <= ts[0] + a.edge or t >= T - a.edge else 'body'
    res = {'clip': d.get('clip') or os.path.basename(path)[:-5], 'source': d.get('source', ''), 'frames': len(fr),
           'hz': d.get('hz'), 'findings': [], 'jerk': {}}

    for side in ('r', 'l'):
        names = ('upperarm_' + side, 'lowerarm_' + side, 'hand_' + side)
        if not all(n in J for n in names) or 'hand_' + side not in (fr[0].get('axes') or {}):
            continue
        iu, il, ih = (J.index(n) for n in names)
        tw = []
        for k, x in enumerate(fr):
            s, e, h = P[k, iu], P[k, il], P[k, ih]
            fa = (h - e) / max(np.linalg.norm(h - e), 1e-6)
            ua = (s - e) / max(np.linalg.norm(s - e), 1e-6)
            # With the elbow nearly straight the upper arm gives no reference for the turn: leave the frame out.
            straight = np.linalg.norm(np.cross(ua, fa)) < a.straight
            tw.append(None if straight else signed_angle(s - e, np.array(x['axes']['hand_' + side]['up'], float), fa))
        for i in range(len(tw) - 1):
            if tw[i] is None or tw[i + 1] is None:
                continue
            v = (tw[i + 1] - tw[i] + 180) % 360 - 180
            if abs(v) > a.flip:
                res['findings'].append({'kind': 'hand flip', 'joint': 'hand_' + side, 't': ts[i + 1], 'value': float(v),
                                        'unit': 'deg/frame', 'where': edge(ts[i + 1])})
        for n in (names[1], names[2]):
            for t, step, back in out_and_back(P[:, J.index(n)], a.jump, ts):
                res['findings'].append({'kind': 'out-and-back', 'joint': n, 't': t, 'value': step, 'unit': 'cm',
                                        'back': back, 'where': edge(t)})

    lines = d.get('weapon_lines') or []
    W = [x.get('weapon') or {} for x in fr]
    if lines and all(lines[0][0] in w and lines[0][-1] in w for w in W):
        a0 = np.array([w[lines[0][0]] for w in W], float)
        a1 = np.array([w[lines[0][-1]] for w in W], float)
        bl = (a1 - a0) / np.maximum(np.linalg.norm(a1 - a0, axis=1, keepdims=True), 1e-6)
        ang = lambda i, j: float(np.degrees(np.arccos(np.clip(bl[i] @ bl[j], -1, 1))))
        for i in range(len(bl) - 2):
            step = ang(i, i + 1)
            if step < a.blade:
                continue
            for j in range(i + 2, min(i + 6, len(bl))):
                if ang(i, j) < step * .5:
                    res['findings'].append({'kind': 'blade out-and-back', 'joint': '-'.join(lines[0]), 't': ts[i + 1],
                                            'value': step, 'unit': 'deg', 'back': ts[j], 'where': edge(ts[i + 1])})
                    break
        res['max_blade_turn'] = max(ang(i, i + 1) for i in range(len(bl) - 1))
        pts = {lines[0][0]: a0, lines[0][-1]: a1}
    else:
        pts = {}
    for n in ('hand_r', 'hand_l', 'lowerarm_r', 'lowerarm_l'):
        if n in J:
            pts[n] = P[:, J.index(n)]
    for n, X in pts.items():
        acc = np.linalg.norm(np.diff(X, 2, axis=0), axis=1)
        i = int(np.argmax(acc))
        res['jerk'][n] = {'max': float(acc[i]), 't': float(ts[i + 1]), 'x_median': float(acc[i] / max(float(np.median(acc)), 0.1)),
                          'where': edge(ts[i + 1])}
    return res


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('paths', nargs='+')
    ap.add_argument('--out')
    ap.add_argument('--flip', type=float, default=45.0)
    ap.add_argument('--blade', type=float, default=25.0)
    ap.add_argument('--jump', type=float, default=6.0)
    ap.add_argument('--edge', type=float, default=0.1)
    ap.add_argument('--straight', type=float, default=0.2,
                    help='sine of the elbow bend below which the hand turn is not measured (0.2 = within 12 degrees of straight)')
    ap.add_argument('--ref', help='folder of the reference sticks (D:/DarkAndDarker-study/Player/<Weapon>/bones): a finding '
                    'the reference clip of the same name also has (same kind and joint within --ref-window s) is marked '
                    '"ref too" and not counted as ours')
    ap.add_argument('--ref-window', type=float, default=0.15)
    a = ap.parse_args()
    files = []
    for p in a.paths:
        files += sorted(glob.glob(os.path.join(p, '*.json'))) if os.path.isdir(p) else [p]
    results = [r for r in (check(f, a) for f in files) if r]
    if a.ref:
        for r in results:
            rp = os.path.join(a.ref, r['clip'] + '.json')
            ref = check(rp, a) if os.path.exists(rp) else None
            r['ref_checked'] = ref is not None
            for x in r['findings']:
                x['ref_too'] = bool(ref) and any(y['kind'] == x['kind'] and y['joint'] == x['joint'] and
                                                 abs(y['t'] - x['t']) <= a.ref_window for y in ref['findings'])
    o = ['# Motion QA', '', 'Thresholds: hand flip > %g deg/frame, blade out-and-back >= %g deg, joint out-and-back >= %g cm; '
         'edge = within %g s of the first or last frame.%s' % (
             a.flip, a.blade, a.jump, a.edge, ' Reference: `%s` ("ref too" = the reference clip has it within %g s).' % (
                 a.ref, a.ref_window) if a.ref else ''), '',
         '| Clip | frames | findings in the body | at the edges | largest blade turn/frame | worst jerk (cm/frame^2, x median, s) |',
         '|---|---|---|---|---|---|']
    bad = 0
    for r in results:
        body = [x for x in r['findings'] if x['where'] == 'body']
        edges = [x for x in r['findings'] if x['where'] == 'edge']
        bad += sum(1 for x in body if not x.get('ref_too'))
        wj = max(r['jerk'].items(), key=lambda kv: kv[1]['x_median']) if r['jerk'] else None
        o.append('| %s | %d | %s | %s | %s | %s |' % (
            r['clip'] + ('' if not a.ref or r.get('ref_checked') else ' (no reference clip)'), r['frames'],
            '; '.join('%s %s %.0f %s @%.3f%s' % (x['kind'], x['joint'], x['value'], x['unit'], x['t'],
                                                 ' (ref too)' if x.get('ref_too') else '') for x in body) or 'none',
            '; '.join('%s %s @%.3f' % (x['kind'], x['joint'], x['t']) for x in edges) or 'none',
            '%.0f' % r['max_blade_turn'] if 'max_blade_turn' in r else '-',
            '%s %.1f x%.0f @%.3f (%s)' % (wj[0], wj[1]['max'], wj[1]['x_median'], wj[1]['t'], wj[1]['where']) if wj else '-'))
    o += ["", "Findings in the body of a clip%s: %d." % (" that the reference does not share" if a.ref else "", bad)]
    text = '\n'.join(o) + '\n'
    if a.out:
        os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
        open(a.out, 'w', encoding='utf-8').write(text)
        json.dump(results, open(a.out[:-3] + '.json' if a.out.endswith('.md') else a.out + '.json', 'w'), indent=1)
        print('wrote', a.out, '- findings in the body:', bad)
    else:
        sys.stdout.reconfigure(encoding='utf-8')
        print(text)
    return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main())
