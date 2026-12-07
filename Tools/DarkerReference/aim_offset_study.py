"""Per-bone share of the view pitch (and of the movement lean) in the reference player's aim offsets.

usage: python -I aim_offset_study.py <export root .../Content/DungeonCrawler> [--out aim_offsets.md]

Reads the aim offset blend spaces of Characters/Player/Common/Animations (AO_Stand_Common, AO_Crouch_Common,
AO_Stand_Run, AO_Stand_Loop): their axis, interpolation and samples, and for each sample clip the first key of every
bone. The clips are AAT_RotationOffsetMeshSpace additives (the CC sample is identity on every bone), so each key is
that bone's own rotation change in mesh space; for the pitch samples every spine key turns about the same mesh axis
(the body's side axis). The table gives the signed angle per bone and, for the pitch samples, its share of the view
angle. What the anim blueprint layers around these (which bones the upper-body blend covers, how the head is aimed)
is not exported; see Docs/Art/REFERENCE_ANIMATION_RULES.md.
"""
import argparse
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mob_study as ms  # noqa: E402

BONES = ['pelvis', 'spine_01', 'spine_02', 'spine_03', 'neck_01', 'head', 'clavicle_l', 'clavicle_r',
         'upperarm_l', 'upperarm_r', 'camera_rot_root']
SPACES = ['AO_Stand_Common', 'AO_Crouch_Common', 'AO_Stand_Run', 'AO_Stand_Loop']


def signed_angle(q):
    """Angle of a key about its main axis, signed by the axis' largest component."""
    x, y, z, w = q
    if w < 0:
        x, y, z, w = -x, -y, -z, -w
    a = math.degrees(2 * math.acos(min(1.0, w)))
    main = max((x, y, z), key=abs)
    return a if main >= 0 else -a, 'xyz'[[x, y, z].index(main)] if a > 0.05 else '-'


def find_clip(base, name):
    for dp, _, fn in os.walk(base):
        if name + '.psa' in fn:
            return os.path.join(dp, name + '.psa')
    return None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('root')
    ap.add_argument('--out')
    a = ap.parse_args()
    base = os.path.join(a.root, 'Characters/Player/Common/Animations')
    o = ['# Reference aim offsets (player)', '',
         'Signed angle per bone in degrees about its main mesh axis (letter after the value); "share" is the bone\'s '
         'angle over the sample\'s view pitch. Source: `%s`.' % base.replace('\\', '/'), '']
    for space in SPACES:
        path = os.path.join(base, space + '.json')
        if not os.path.exists(path):
            continue
        p = json.load(open(path, encoding='utf-8'))[0]['Properties']
        bp = p.get('BlendParameters')
        o += ['## %s' % space, '- axis: %s; interpolation: %s' % (json.dumps(bp), json.dumps(p.get('InterpolationParam'))), '',
              '| Sample (x, y) | clip | ' + ' | '.join(BONES) + ' | sum of pelvis..head |', '|---' * (len(BONES) + 3) + '|']
        for s in p.get('SampleData') or []:
            clip = s['Animation']['ObjectPath'].split('/')[-1].split('.')[0]
            cp = find_clip(base, clip)
            sv = s['SampleValue']
            if not cp:
                o.append('| (%g, %g) | %s | not exported |' % (sv['X'], sv['Y'], clip))
                continue
            c = ms.read_psa(cp)
            names = [b['name'] for b in c['bones']]
            keys = c['keys'][:len(names)]
            vals = {}
            cells = []
            for bn in BONES:
                if bn not in names:
                    cells.append('-')
                    continue
                ang, ax = signed_angle(keys[names.index(bn)][1])
                vals[bn] = ang
                share = (' (%.0f%%)' % (100 * ang / sv['Y'])) if space.endswith('Common') and sv['Y'] and bn not in (
                    'camera_rot_root',) and abs(ang) > 0.05 else ''
                cells.append('%+.1f%s%s' % (ang, ax, share))
            total = sum(vals.get(b, 0) for b in BONES[:6])
            o.append('| (%g, %g) | %s | %s | %+.1f |' % (sv['X'], sv['Y'], clip, ' | '.join(cells), total))
        o.append('')
    text = '\n'.join(o) + '\n'
    if a.out:
        os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
        open(a.out, 'w', encoding='utf-8').write(text)
        print('wrote', a.out)
    else:
        sys.stdout.reconfigure(encoding='utf-8')
        print(text)
    return 0


if __name__ == '__main__':
    sys.exit(main())
