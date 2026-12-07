"""Per-frame stick skeleton of the reference player body for chosen montages / sequences, in the body frame, plus the
weapon points (melee grip and tip; bow grip, both limb tips and the nocking point; crossbow grip, stock end, front end).

usage: python -I player_bones.py <export Content/DungeonCrawler root> <weapon folder name> <out dir>
       [--names AM_X,AM_Y,AS_Z,...] [--hz 30] [--attach weapon_r] [--body Characters/Player/Meshes/SK_DC_PC_Male_Body.psk]

Body frame (same as player_tp_study.py): origin on the ground under the pelvis at the clip's first frame; x to the body's
right, y up, z ahead; centimetres. Output per clip: <out dir>/Player/<weapon>/bones/<clip>.json (schema: see
stick_compare.py docstring). Without --names every non-weapon-side AM_*/AS_* json of the weapon folder is exported.
Default attach bone: the weapon's decoded EquipmentSocket (<Weapon>_1001.json), else weapon_r.

Weapon-side clips (AM_WP_* / AS_WP_*, which animate the weapon's own skeleton: bow limbs, string/nock, crossbow
prod/string) are looked up by name from the body clip (AM_Longbow_Stand_Attack -> AM_WP_Longbow_Stand_Attack_Start)
and evaluated at the same time; if none exists the weapon stays in its bind pose ("weapon_clip": null in the json).
Reference only: never import or convert these curves into our assets; they are measurements to author our own motion against.
"""
import glob
import json
import math
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402
import player_fp_study as fp  # noqa: E402
import player_tp_study as tp  # noqa: E402

JOINTS = ['pelvis', 'spine_01', 'spine_02', 'spine_03', 'neck_01', 'head', 'clavicle_l', 'upperarm_l', 'lowerarm_l',
          'hand_l', 'clavicle_r', 'upperarm_r', 'lowerarm_r', 'hand_r', 'thigh_l', 'calf_l', 'foot_l', 'ball_l',
          'thigh_r', 'calf_r', 'foot_r', 'ball_r', 'eye']
BONE_OF = {'eye': 'camera'}
AXIS_BONES = ('pelvis', 'spine_03', 'head', 'hand_l', 'hand_r', 'foot_l', 'foot_r')
FRAME_TEXT = ('body frame: origin on the ground under the pelvis at t=0, x right, y up, z ahead; centimetres')

# weapon skeleton bones (name in the weapon psk) for each named weapon point
# Bow: weapon origin = riser/grip; Bone019 / Bone034 = the two limb tips (weapon +z / -z); Bow_Ctrl = the string's
# nocking point (19 cm in front of the grip at brace, follows the drawn string); FX_Root_Arrow1 / FX_Tip_Arrow1 = the
# arrow's tail and head (they sit within ~10 cm of the right hand while it holds / draws the arrow).
BOW_POINTS = {'limb_a': 'Bone019', 'limb_b': 'Bone034', 'nock': 'Bow_Ctrl', 'arrow_tail': 'FX_Root_Arrow1',
              'arrow_tip': 'FX_Tip_Arrow1'}
CROSSBOW_POINTS = {'prod_l': 'string_l', 'prod_r': 'string_r', 'string': 'string_mid', 'trigger': 'trigger',
                   'bolt': 'arrow'}
WEAPON_LINES = {
    'melee': [['grip', 'tip']],
    'bow': [['limb_a', 'grip', 'limb_b'], ['limb_a', 'nock', 'limb_b'], ['arrow_tail', 'arrow_tip']],
    'crossbow': [['stock_end', 'grip', 'front'], ['prod_l', 'string', 'prod_r']],
}


class Frame(tp.Frame):
    """player_tp_study's body frame, without the 0.1 cm rounding."""

    def local(self, p):
        v = ms.sub(p, self.o)
        return [ms.dot(v, self.r), ms.dot(v, self.u), ms.dot(v, self.f)]


def r2(v):
    return round(v + 0.0, 2)


def kind_of(weapon):
    w = weapon.lower()
    if 'crossbow' in w:
        return 'crossbow'
    if 'bow' in w:
        return 'bow'
    return 'melee'


def decoded_socket(root, weapon):
    p = os.path.join(root, 'Item', 'Weapon', weapon, '%s_1001.json' % weapon)
    if not os.path.isfile(p):
        return None
    try:
        for e in ms.load_json(p):
            s = (e.get('Properties') or {}).get('EquipmentSocket')
            if s:
                return s
    except Exception:
        return None
    return None


class Setup:
    """Everything shared between clips of one weapon: body rest pose, axes, frame, weapon rig."""

    def __init__(self, root, weapon, attach=None, body_rel=None, kind=None):
        self.root, self.weapon = root, weapon
        body_rel = body_rel or 'Characters/Player/Meshes/SK_DC_PC_Male_Body.psk'
        body = ms.read_psk(os.path.join(root, body_rel))
        _, self.conv, self.rest = ms.pick_convention(body)
        self.bones = body['bones']
        names = [b['name'] for b in self.bones]
        self.ix = {n: i for i, n in enumerate(names)}
        fwd, right, _ = ms.body_axes(self.rest, names, self.bones)
        self.fwd = ms.unit((fwd[0], fwd[1], 0.0))
        self.right = ms.unit((right[0], right[1], 0.0))
        self.ground = min(p[2] for p in body['points'])
        self.wdir = os.path.join(root, 'Item', 'Weapon', weapon)
        self.kind = kind or kind_of(weapon)
        self.socket_decoded = decoded_socket(root, weapon)
        self.attach = attach or self.socket_decoded or 'weapon_r'
        self.clips = ms.Clips(root, self.wdir)
        self.wclips = ms.Clips(root, self.wdir)  # separate cache: a clip's bone index is bound to one skeleton
        self.ctx = {'bones': self.bones, 'conv': self.conv, 'clips': self.clips, 'ix': self.ix, 'attach': self.attach,
                    'fwd': self.fwd}
        self.wm = fp.weapon_mesh(root, weapon)
        self.wbones = (self.wm or {}).get('mesh', {}).get('bones') or []
        self.wix = {b['name']: i for i, b in enumerate(self.wbones)}
        # weapon skeleton: ActorX convention of the body applies (checked: bind pose reproduces the mesh extents)
        self.wctx = {'bones': self.wbones, 'conv': self.conv, 'clips': self.wclips}
        self.wbind = (ms.world_pose(self.wbones, [(b['t'], b['q']) for b in self.wbones], self.conv)
                      if self.wbones else [])
        self.static = self._static_points()
        self.json_index = {}
        for p in glob.glob(os.path.join(self.wdir, '**', '*.json'), recursive=True):
            b = os.path.basename(p)
            if b.startswith(('AM_', 'AS_')):
                self.json_index.setdefault(b[:-5].lower(), p)

    def _static_points(self):
        """Stock end / front end of a crossbow, taken from the bind-pose mesh (weapon space, y is the long axis)."""
        if self.kind != 'crossbow' or not self.wm:
            return {}
        pts = self.wm['mesh']['points']
        lo = min(pts, key=lambda p: p[1])
        hi = max(pts, key=lambda p: p[1])
        near = lambda e, s: [sum(c) / len(c) for c in zip(*[p for p in pts if abs(p[1] - e[1]) < 1.5])]
        return {'front': near(lo, 'lo'), 'stock_end': near(hi, 'hi')}

    def find_json(self, name):
        return self.json_index.get(name.lower())

    def wp_counterpart(self, name):
        """Weapon-side clip name for a body clip, or None."""
        low = name.lower()
        if '_wp_' in low:
            return name
        cands = []
        if low.startswith('am_'):
            core = name[3:]
            cands += ['am_wp_' + core.lower(), 'am_wp_' + core.lower() + '_start']
        elif low.startswith('as_'):
            core = name[3:]
            cands += ['as_wp_' + core.lower()]
            # AS_Longbow_Stand_Attack_Start -> AS_WP_Longbow_Stand_Attack_Start handled above
        for c in cands:
            if c in self.json_index:
                return os.path.basename(self.json_index[c])[:-5]
        return None

    def clip_info(self, name):
        """Montage-like dict for an AM_ montage or an AS_ sequence (name without extension)."""
        path = self.find_json(name)
        if not path:
            return None
        if os.path.basename(path).lower().startswith('am_'):
            m = ms.montage_info(path)
            if m:
                m['kind'] = 'montage'
                m['path'] = path
            return m
        d = ms.load_json(path)
        seq = next((e for e in d if e.get('Type') == 'AnimSequence'), None)
        if not seq:
            return None
        length = (seq.get('Properties') or {}).get('SequenceLength') or 0.0
        real = seq.get('Name') or os.path.basename(path)[:-5]
        return {'name': real, 'length': length, 'rate_scale': 1.0, 'blend_in': None, 'blend_out': None,
                'sections': [], 'tracks': [], 'notifies': [], 'kind': 'sequence', 'path': path,
                'segments': [{'anim': real, 'start': 0.0, 'from': 0.0, 'to': length, 'rate': 1.0, 'loops': 1}]}

    # ------------------------------------------------------------------ geometry
    def weapon_points(self, body_pose, wpose, frame):
        """Named weapon points in the body frame. wpose: weapon-skeleton world pose (or bind pose)."""
        wt, wq = body_pose[self.ix[self.attach]]
        to_world = lambda p: ms.add(wt, ms.qrot(wq, p))
        out = {'grip': frame.local(wt)}
        if self.kind == 'melee':
            if self.wm and self.wm['tip']:
                tip = to_world(self.wm['tip'])
                out['tip'] = frame.local(tip)
                x, y, z = frame.direction(ms.unit(ms.sub(tip, wt)))
                out['blade_dir'] = [r2(x), r2(y), r2(z)]
            return out
        table = BOW_POINTS if self.kind == 'bow' else CROSSBOW_POINTS
        for key, bone in table.items():
            i = self.wix.get(bone)
            if i is not None and wpose:
                out[key] = frame.local(to_world(wpose[i][0]))
        for key, p in self.static.items():
            out[key] = frame.local(to_world(p))
        return out


def axes_of(setup, pose, frame):
    out = {}
    for b in AXIS_BONES:
        i = setup.ix[b]
        d = ms.qmul(pose[i][1], ms.qconj(setup.rest[i][1]))
        f = frame.direction(ms.qrot(d, setup.fwd))
        u = frame.direction(ms.qrot(d, (0.0, 0.0, 1.0)))
        out[b] = {'fwd': [round(c, 3) for c in f], 'up': [round(c, 3) for c in u]}
    return out


def notify_marks(m):
    """Notifies as {t, name[, dur, end]}; bone visibility notifies and section jumps carry their target in the name."""
    out = []
    for n in m['notifies']:
        p = n['payload'] or {}
        tag = p.get('EventTag') or p.get('BeginEventTag') or n['class']
        extra = p.get('BoneName') or p.get('SectionName')
        x = {'t': n['time'], 'name': '%s(%s)' % (tag, extra) if extra else tag}
        if n['duration']:
            x['dur'] = n['duration']
        if p.get('EndEventTag'):
            x['end'] = p['EndEventTag']
        out.append(x)
    return sorted(out, key=lambda x: x['t'])


def export_clip(setup, name, hz, out_dir):
    """Write one clip's json; returns a summary dict (or {'error': ...})."""
    ctx = setup.ctx
    is_wp_clip = '_wp_' in name.lower()
    m = setup.clip_info(name)
    if not m:
        return {'clip': name, 'error': 'no json for %s' % name}
    wp_name = setup.wp_counterpart(name)
    mw = None
    if is_wp_clip:
        mw = m
    elif wp_name:
        mw = setup.clip_info(wp_name)
    length = m['length'] or 0.0
    def body_at(t):
        if is_wp_clip:  # weapon-only clip: the body stays in its rest pose
            return setup.rest, None
        return ms.pose_at(ctx, m, t)

    pose0, err = body_at(0.0)
    if pose0 is None:
        return {'clip': name, 'error': err}
    frame0 = Frame((pose0[setup.ix['pelvis']][0][0], pose0[setup.ix['pelvis']][0][1], setup.ground),
                      setup.fwd, setup.right)
    n = max(2, int(math.floor(length * hz)) + 1)
    frames, werr = [], None
    for k in range(n):
        t = min(length, k / hz)
        pose, _ = body_at(t)
        wpose = setup.wbind
        if mw is not None and setup.wbones:
            wp, e = ms.pose_at(setup.wctx, mw, t)
            if wp is not None:
                wpose = wp
            else:
                werr = e
        pts = []
        for j in JOINTS:
            p = frame0.local(pose[setup.ix[BONE_OF.get(j, j)]][0])
            pts.append([r2(c) for c in p])
        weapon = setup.weapon_points(pose, wpose, frame0)
        weapon = {key: ([r2(c) for c in v] if key != 'blade_dir' else v) for key, v in weapon.items()}
        frames.append({'t': round(t, 4), 'p': pts, 'axes': axes_of(setup, pose, frame0), 'weapon': weapon})
    segs = []
    for s in m['segments']:
        c, path = (setup.wclips if is_wp_clip else setup.clips).get(s['anim'])
        segs.append({'anim': s['anim'], 'start': s['start'], 'from': s['from'], 'to': s['to'], 'rate': s['rate'],
                     'psa': os.path.relpath(path, setup.root).replace('\\', '/') if path else None})
    own = os.path.splitext(m['path'])[0] + '.psa'
    source = os.path.relpath(own if os.path.isfile(own) else (segs[0]['psa'] and os.path.join(setup.root, segs[0]['psa']) or own),
                             setup.root).replace('\\', '/')
    marks = notify_marks(m)
    wsecs = []
    if mw is not None and mw is not m:
        marks += [{**x, 'name': 'WP:' + x['name']} for x in notify_marks(mw)]
        marks.sort(key=lambda x: x['t'])
    sections = [{'name': s[0], 't': s[1], 'next': s[2]} for s in m['sections']]
    body_in_clip = False
    clip, _ = setup.clips.get(m['segments'][0]['anim']) if m['segments'] and not is_wp_clip else (None, None)
    if clip:
        body_in_clip = any(b['name'] == 'pelvis' for b in clip['bones'])
    # The root (the actor's place on the ground; it never moves within a montage) in this frame: the pelvis stands
    # differently from it in each montage, so a comparison of two bodies can align their roots instead of their pelvises.
    rootb = pose0[setup.ix['Root']][0] if 'Root' in setup.ix else (0.0, 0.0, 0.0)
    root_at = frame0.local((rootb[0], rootb[1], setup.ground))
    report = {'source': source, 'clip': m['name'], 'hz': hz, 'length': length, 'frame': FRAME_TEXT,
              'root': [r2(root_at[0]), 0.0, r2(root_at[2])],
              'joints': JOINTS, 'kind': setup.kind, 'attach': setup.attach,
              'attach_decoded': setup.socket_decoded, 'clip_kind': m['kind'],
              'segments': segs, 'weapon_clip': (mw['name'] if mw else None),
              'body_animated': body_in_clip,
              'weapon_lines': WEAPON_LINES[setup.kind],
              'frames': frames, 'sections': sections, 'marks': marks}
    if not body_in_clip:
        report['note'] = 'weapon-only clip: the body is in its rest pose'
    if setup.kind != 'melee' and mw is None:
        report['weapon_note'] = 'no weapon-side clip found: weapon points are bind pose (limb tips/string not animated)'
    if werr:
        report['weapon_error'] = werr
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, '%s.json' % m['name'])
    with open(path, 'w', encoding='utf-8') as f:
        json.dump(report, f, separators=(',', ':'))
    return {'clip': m['name'], 'path': path, 'length': length, 'frames': len(frames), 'weapon_clip': report['weapon_clip']}


def main():
    root, weapon, out = sys.argv[1], sys.argv[2], sys.argv[3]
    hz = float(fp.arg('--hz', '30'))
    setup = Setup(root, weapon, fp.arg('--attach', None), fp.arg('--body', None), fp.arg('--kind', None))
    names = fp.arg('--names', None)
    if names:
        names = [n.strip() for n in names.split(',') if n.strip()]
    else:
        names = sorted(os.path.basename(p)[:-5] for p in setup.json_index.values() if '_wp_' not in p.lower())
    odir = os.path.join(out, 'Player', weapon, 'bones')
    print('%s: kind %s, attach %s (decoded EquipmentSocket: %s), %d clips' % (weapon, setup.kind, setup.attach,
                                                                              setup.socket_decoded, len(names)))
    bad = 0
    for n in names:
        r = export_clip(setup, n, hz, odir)
        if r.get('error'):
            bad += 1
            print('  %-45s ERROR %s' % (n, r['error']))
        else:
            print('  %-45s %.2f s, %d frames, weapon clip %s' % (r['clip'], r['length'], r['frames'], r['weapon_clip']))
    sys.exit(1 if bad else 0)


if __name__ == '__main__':
    main()
