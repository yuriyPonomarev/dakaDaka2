"""Per-frame stick skeleton of a reference MOB with a held weapon, for chosen montages / sequences, in the body frame.
Same track schema as player_bones.py (stick_compare.py reads it), plus the hand points that fix each hand's
orientation (index, middle, pinky and thumb roots) and the weapon's own points measured from its skinned mesh.

usage: python -I mob_bones.py <export Content/DungeonCrawler root> <mob folder, e.g. Characters/Monster/Skeleton/SkeletonAxeman>
       <out dir> [--names AM_X,SM_Y,...] [--hz 30] [--weapon-bone weapon_r001] [--mesh Meshes/SK_<Mob>.psk]

Body frame (as player_bones.py): origin on the ground under the pelvis at the clip's first frame; x to the body's right,
y up, z ahead; centimetres. Root motion stays in the points (a lunge moves the pelvis ahead); "root" per frame is the
actor's place on the ground. Weapon points (cm, body frame): grip (the weapon bone's origin), butt and top (the ends of
the weapon's skinned vertices along the bone's long axis), edge (the vertex farthest out on the blade side) and
edge_top / edge_low (the blade's highest / lowest vertices beyond half its depth). The weapon is rigid on its bone.

Output: <out dir>/<Mob>/bones/<clip>.json. Reference only: never import or convert these curves into our assets; they
are measurements to author our own motion against (Docs/Art/REFERENCE_ANIMATION_RULES.md).
"""
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402
import player_bones as pb  # noqa: E402
import player_fp_study as fp  # noqa: E402
import player_tp_study as tp  # noqa: E402

JOINTS = ['pelvis', 'spine_01', 'spine_02', 'spine_03', 'neck_01', 'head', 'clavicle_l', 'upperarm_l', 'lowerarm_l',
          'hand_l', 'clavicle_r', 'upperarm_r', 'lowerarm_r', 'hand_r', 'thigh_l', 'calf_l', 'foot_l', 'ball_l',
          'thigh_r', 'calf_r', 'foot_r', 'ball_r']
HAND_POINTS = ['index_01_l', 'middle_01_l', 'pinky_01_l', 'thumb_01_l',
               'index_01_r', 'middle_01_r', 'pinky_01_r', 'thumb_01_r']
WEAPON_LINES = [['butt', 'grip', 'top'], ['edge_top', 'edge', 'edge_low']]
FRAME_TEXT = ('body frame: origin on the ground under the pelvis at t=0, x right, y up, z ahead; centimetres; '
              'root motion kept')


def r2(v):
    return round(v, 2)


class MobSetup:
    def __init__(self, root, mob_rel, weapon_bone='weapon_r001', mesh_rel=None):
        self.root = root
        self.mob_dir = os.path.join(root, mob_rel)
        self.mob = os.path.basename(os.path.normpath(mob_rel))
        mesh_rel = mesh_rel or os.path.join('Meshes', 'SK_%s.psk' % self.mob)
        mesh = ms.read_psk(os.path.join(self.mob_dir, mesh_rel))
        _, self.conv, self.rest = ms.pick_convention(mesh)
        self.bones = mesh['bones']
        names = [b['name'] for b in self.bones]
        self.ix = {n: i for i, n in enumerate(names)}
        fwd, right, _ = ms.body_axes(self.rest, names, self.bones)
        self.fwd = ms.unit((fwd[0], fwd[1], 0.0))
        self.right = ms.unit((right[0], right[1], 0.0))
        self.ground = min(p[2] for p in mesh['points'])
        self.height = max(p[2] for p in mesh['points']) - self.ground
        self.clips = ms.Clips(root, self.mob_dir)
        self.ctx = {'bones': self.bones, 'conv': self.conv, 'clips': self.clips, 'ix': self.ix}
        self.weapon_bone = weapon_bone
        self.weapon_local = self._weapon_points(mesh)
        self.json_index = {}
        for d, _, files in os.walk(self.mob_dir):
            for f in files:
                if f.endswith('.json') and f.startswith(('AM_', 'SM_', 'AS_')):
                    self.json_index.setdefault(f[:-5].lower(), os.path.join(d, f))

    def _weapon_points(self, mesh):
        wi = self.ix[self.weapon_bone]
        dom = {}
        for w, p, b in mesh['weights']:
            if w > dom.get(p, (0.0, -1))[0]:
                dom[p] = (w, b)
        wt, wq = self.rest[wi]
        loc = [ms.qrot(ms.qconj(wq), ms.sub(mesh['points'][p], wt)) for p, (w, b) in dom.items() if b == wi]
        if not loc:
            raise SystemExit('no vertices skinned to %s' % self.weapon_bone)
        # long axis: the local axis with the largest extent
        ext = [max(p[k] for p in loc) - min(p[k] for p in loc) for k in range(3)]
        ax = max(range(3), key=lambda k: ext[k])
        side = [k for k in range(3) if k != ax]
        blade_ax = max(side, key=lambda k: max(abs(p[k]) for p in loc))
        sgn = 1.0 if max(p[blade_ax] for p in loc) >= -min(p[blade_ax] for p in loc) else -1.0
        pt = lambda k_ax, value: tuple(value if k == k_ax else 0.0 for k in range(3))
        lo = min(p[ax] for p in loc)
        hi = max(p[ax] for p in loc)
        depth = max(sgn * p[blade_ax] for p in loc)
        edge = max(loc, key=lambda p: sgn * p[blade_ax])
        outer = [p for p in loc if sgn * p[blade_ax] > depth * .5]
        self.weapon_info = {'long_axis': 'xyz'[ax], 'blade_axis': ('+' if sgn > 0 else '-') + 'xyz'[blade_ax],
                            'length_cm': r2(hi - lo), 'butt_cm': r2(lo), 'top_cm': r2(hi), 'blade_depth_cm': r2(depth),
                            'vertices': len(loc)}
        return {'grip': (0.0, 0.0, 0.0), 'butt': pt(ax, lo), 'top': pt(ax, hi), 'edge': tuple(edge),
                'edge_top': tuple(max(outer, key=lambda p: p[ax])), 'edge_low': tuple(min(outer, key=lambda p: p[ax]))}

    def clip_info(self, name):
        path = self.json_index.get(name.lower())
        if not path:
            return None
        if os.path.basename(path).lower().startswith('am_'):
            m = ms.montage_info(path)
            if m:
                m['kind'], m['path'] = 'montage', path
            return m
        d = ms.load_json(path)
        seq = next((e for e in d if e.get('Type') == 'AnimSequence'), None)
        if not seq:
            return None
        props = seq.get('Properties') or {}
        length = props.get('SequenceLength') or 0.0
        real = seq.get('Name') or os.path.basename(path)[:-5]
        return {'name': real, 'length': length, 'rate_scale': 1.0, 'sections': [], 'tracks': [], 'notifies': [],
                'kind': 'sequence', 'path': path, 'additive': props.get('AdditiveAnimType'),
                'root_motion': props.get('bEnableRootMotion'),
                'segments': [{'anim': real, 'start': 0.0, 'from': 0.0, 'to': length, 'rate': 1.0, 'loops': 1}]}


def export_clip(s, name, hz, out_dir):
    m = s.clip_info(name)
    if not m:
        return {'clip': name, 'error': 'no json for %s' % name}
    length = m['length'] or 0.0
    pose0, err = ms.pose_at(s.ctx, m, 0.0)
    if pose0 is None:
        return {'clip': name, 'error': err}
    pel = pose0[s.ix['pelvis']][0]
    frame0 = tp.Frame((pel[0], pel[1], s.ground), s.fwd, s.right)
    wi = s.ix[s.weapon_bone]
    n = max(2, int(math.floor(length * hz + 1e-6)) + 1)
    frames = []
    for k in range(n):
        t = min(length, k / hz)
        pose, _ = ms.pose_at(s.ctx, m, t)
        pts = [[r2(c) for c in frame0.local(pose[s.ix[j]][0])] for j in JOINTS]
        hands = {h: [r2(c) for c in frame0.local(pose[s.ix[h]][0])] for h in HAND_POINTS if h in s.ix}
        wt, wq = pose[wi]
        weapon = {key: [r2(c) for c in frame0.local(ms.add(wt, ms.qrot(wq, p)))] for key, p in s.weapon_local.items()}
        root = pose[s.ix['Root']][0] if 'Root' in s.ix else (pel[0], pel[1], s.ground)
        frames.append({'t': round(t, 4), 'p': pts, 'hands': hands, 'weapon': weapon,
                       'root': [r2(c) for c in frame0.local((root[0], root[1], s.ground))],
                       'axes': pb.axes_of(s, pose, frame0)})
    segs = []
    for seg in m['segments']:
        c, path = s.clips.get(seg['anim'])
        segs.append({'anim': seg['anim'], 'start': seg['start'], 'from': seg['from'], 'to': seg['to'],
                     'rate': seg['rate'], 'psa': os.path.relpath(path, s.root).replace('\\', '/') if path else None})
    report = {'source': os.path.relpath(m['path'], s.root).replace('\\', '/'), 'clip': m['name'], 'hz': hz,
              'length': length, 'frame': FRAME_TEXT, 'mob': s.mob, 'mob_height_cm': r2(s.height),
              'root': frames[0]['root'], 'joints': JOINTS, 'kind': 'melee', 'attach': s.weapon_bone,
              'clip_kind': m['kind'], 'additive': m.get('additive'), 'segments': segs,
              'weapon_info': s.weapon_info, 'weapon_lines': WEAPON_LINES, 'frames': frames,
              'sections': [{'name': x[0], 't': x[1], 'next': x[2]} for x in m['sections']],
              'marks': pb.notify_marks(m)}
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, '%s.json' % m['name'])
    with open(path, 'w', encoding='utf-8') as f:
        json.dump(report, f, separators=(',', ':'))
    return {'clip': m['name'], 'path': path, 'length': length, 'frames': len(frames)}


def main():
    root, mob_rel, out = sys.argv[1], sys.argv[2], sys.argv[3]
    hz = float(fp.arg('--hz', '30'))
    s = MobSetup(root, mob_rel, fp.arg('--weapon-bone', 'weapon_r001'), fp.arg('--mesh', None))
    # player_bones.axes_of reads setup.rest / setup.fwd / setup.ix: MobSetup carries the same fields.
    names = fp.arg('--names', None)
    names = [x.strip() for x in names.split(',')] if names else sorted(
        os.path.basename(p)[:-5] for p in s.json_index.values())
    odir = os.path.join(out, s.mob, 'bones')
    print('%s: height %.1f cm, weapon %s %s' % (s.mob, s.height, s.weapon_bone, json.dumps(s.weapon_info)))
    for nm in names:
        r = export_clip(s, nm, hz, odir)
        if r.get('error'):
            print('  %-45s ERROR %s' % (nm, r['error']))
        else:
            print('  %-45s %.2f s, %d frames' % (r['clip'], r['length'], r['frames']))


if __name__ == '__main__':
    main()
