"""Finger girth: the reference's player gloves against our low-poly class hands (owner, 7 Dec 2026: "fingers like straws").

  python Tools/DarkerReference/finger_study.py [--json out.json]

Per finger segment (proximal, intermediate, distal) of the right hand: its length (joint to joint; the distal one to the
farthest vertex it carries), and its width (across the knuckle line) and depth (back to palm) over the middle of the
segment, from the vertices that segment's bone carries most. Reference: the exported player glove meshes (ActorX psk at
the bind pose, centimetres; FModel export, see mob_study.py). Ours: SourceArt/Original/LowPolyPlayers/<Class>_parts.json
at the rig's rest pose (human_rest.json joints, metres). Reference only: measurements to author our own models against.
"""
import argparse
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import mob_study as ms  # noqa: E402

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
REF = ('D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler/Characters/Player/'
       'Meshes/Class')
REF_MESHES = ['Ranger/SK_DC_PC_Ranger_Male_Gloves.psk', 'Fighter/SK_DC_PC_Fighter_Male_Gloves.psk']
OURS = [('Archer', 'GlovesLeather'), ('Warrior', 'GauntletPlates')]
FINGERS = ['thumb', 'index', 'middle', 'ring', 'little']


def sub(a, b): return [a[i] - b[i] for i in range(3)]
def dot(a, b): return sum(a[i] * b[i] for i in range(3))
def cross(a, b): return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
def norm(a): return math.sqrt(dot(a, a))
def unit(a): n = norm(a); return [x / n for x in a]


def segments(points, owner, joint, names, scale):
    """names[f] = (bone1, bone2, bone3) per finger; owner[i] = bone carrying point i most; joint(name) -> position."""
    knuckles = sub(joint(names[1][0]), joint(names[4][0]))          # index root - little root
    hand = norm(sub(joint(names[2][0]), joint('hand'))) * scale       # wrist to middle knuckle
    out = {'wrist_to_middle_knuckle_mm': round(hand, 1), 'fingers': {}}
    by_bone = {}
    for i, b in enumerate(owner):
        by_bone.setdefault(b, []).append(points[i])
    for f, chain in enumerate(names):
        rows = []
        for s, bone in enumerate(chain):
            a = joint(bone)
            pts = by_bone.get(bone, [])
            if s < 2:
                axis = sub(joint(chain[s + 1]), a)
                length = norm(axis)
            else:
                axis = sub(a, joint(chain[s - 1]))
                length = max([dot(sub(p, a), unit(axis)) for p in pts] or [0.0])
            u = unit(axis)
            k = unit(sub(knuckles, [x * dot(knuckles, u) for x in u]))
            d = cross(u, k)
            lo, hi = (.2, .8) if s < 2 else (.1, .6)
            xs, ys = [], []
            for p in pts:
                r = sub(p, a)
                t = dot(r, u)
                if lo * length <= t <= hi * length:
                    xs.append(dot(r, k))
                    ys.append(dot(r, d))
            rows.append({'segment': ('proximal', 'intermediate', 'distal')[s], 'length_mm': round(length * scale, 1),
                         'width_mm': round((max(xs) - min(xs)) * scale, 1) if xs else None,
                         'depth_mm': round((max(ys) - min(ys)) * scale, 1) if ys else None, 'samples': len(xs)})
        out['fingers'][FINGERS[f]] = rows
    return out


def reference(path):
    mesh = ms.read_psk(path)
    bones = mesh['bones']
    conv = ms.pick_convention(mesh)
    pose = ms.world_pose(bones, [(b['t'], b['q']) for b in bones], conv)
    ix = {b['name']: i for i, b in enumerate(bones)}
    best = {}
    for w, pi, bi in mesh['weights']:
        if w > best.get(pi, (0.0, -1))[0]:
            best[pi] = (w, bi)
    owner = [bones[best[i][1]]['name'] if i in best else '' for i in range(len(mesh['points']))]
    names = [tuple('%s_0%d_r' % (n, j) for j in (1, 2, 3)) for n in ('thumb', 'index', 'middle', 'ring', 'pinky')]

    def joint(name):
        return list(pose[ix['hand_r' if name == 'hand' else name]][0])
    return segments([list(p) for p in mesh['points']], owner, joint, names, 10.0)    # cm -> mm


def ours(character, part):
    rest = json.load(open(os.path.join(ROOT, 'SourceArt/Original/LowPolyPlayers/human_rest.json')))
    pos = {b['name']: b['p'] for b in rest['bones']}
    parts = json.load(open(os.path.join(ROOT, 'SourceArt/Original/LowPolyPlayers/%s_parts.json' % character)))
    p = next(x for x in parts['parts'] if x['name'] == part)
    n = len(p['v']) // 3
    points = [p['v'][i * 3:i * 3 + 3] for i in range(n)]
    owner = []
    for i in range(n):
        ws = p['ww'][i * 4:i * 4 + 4]
        owner.append(p['bones'][p['wi'][i * 4 + max(range(4), key=lambda k: ws[k])]])
    names = [tuple('finger%d-%d.R' % (f, j) for j in (1, 2, 3)) for f in range(1, 6)]
    return segments(points, owner, lambda name: pos['wrist.R' if name == 'hand' else name], names, 1000.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--json')
    args = ap.parse_args()
    result = {}
    for rel in REF_MESHES:
        result['reference ' + os.path.basename(rel)] = reference(os.path.join(REF, rel))
    for character, part in OURS:
        result['ours %s %s' % (character, part)] = ours(character, part)
    for name, r in result.items():
        print('%s  (wrist to middle knuckle %.1f mm)' % (name, r['wrist_to_middle_knuckle_mm']))
        for finger, rows in r['fingers'].items():
            print('  %-7s ' % finger + '  '.join('%s L%5.1f W%5s D%5s' % (row['segment'][:4], row['length_mm'], row['width_mm'], row['depth_mm'])
                                              for row in rows))
    if args.json:
        with open(args.json, 'w') as f:
            json.dump(result, f, indent=1)


if __name__ == '__main__':
    main()
