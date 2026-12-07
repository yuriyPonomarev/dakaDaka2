"""Study one mob from an FModel export: body proportions, its collision layers (movement capsule,
damage hitboxes, physics bodies) and its attacks: hit windows, where the weapon's collision sockets
are while a window is open, and the data behind each attack.

usage: python mob_study.py <export Content/DungeonCrawler root> <mob folder, e.g. Characters/Monster/Skeleton/SkeletonAxeman>
                           <out dir> [--data <decoded root, e.g. D:/DarkAndDarker-decoded>]

Inputs are FModel ActorX exports (.psk mesh with skeleton, .psa clips) and FModel property JSON
(Blueprint, PhysicsAsset, AnimMontage, GameplayAbility). --data adds decoded data assets (monster
stats, attack damage, hitbox multipliers); they come from the decoded extraction, which may be an
older build than the FModel export. Standard library only. Output: <out dir>/<mob>/study.json and
study.md. Reference only: numbers describe the original; nothing here is game content to import.

Conventions are measured, not assumed: the script tries the ActorX quaternion conventions and keeps
the one whose bones run through their own skinned vertices, and tries three ways to place
JSON-defined local shapes (FModel's ActorX output is mirrored) and keeps the one whose physics
bodies cover the most skin. Both choices are reported.
"""
import argparse
import glob
import json
import math
import os
import struct

# ---------------------------------------------------------------- math


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


def qconj(q):
    return (-q[0], -q[1], -q[2], q[3])


def qnorm(q):
    n = math.sqrt(sum(c * c for c in q)) or 1.0
    return tuple(c / n for c in q)


def qmirror(q):
    """The same rotation seen in a frame mirrored across the XZ plane (Y -> -Y)."""
    return (-q[0], q[1], -q[2], q[3])


def qrot(q, v):
    p = qmul(qmul(q, (v[0], v[1], v[2], 0.0)), qconj(q))
    return (p[0], p[1], p[2])


def add(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def scale(a, s):
    return (a[0] * s, a[1] * s, a[2] * s)


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def length(a):
    return math.sqrt(dot(a, a))


def unit(a):
    n = length(a) or 1.0
    return scale(a, 1.0 / n)


def lerp3(a, b, t):
    return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t)


def nlerp(a, b, t):
    if sum(x * y for x, y in zip(a, b)) < 0.0:
        b = tuple(-c for c in b)
    return qnorm(tuple(x + (y - x) * t for x, y in zip(a, b)))


def rotator_quat(pitch, yaw, roll):
    """FRotator::Quaternion (degrees)."""
    p, y, r = (math.radians(v) * 0.5 for v in (pitch, yaw, roll))
    sp, cp, sy, cy, sr, cr = math.sin(p), math.cos(p), math.sin(y), math.cos(y), math.sin(r), math.cos(r)
    return (cr * sp * sy - sr * cp * cy, -cr * sp * cy - sr * cp * sy,
            cr * cp * sy - sr * sp * cy, cr * cp * cy + sr * sp * sy)


def seg_dist(p, a, b):
    ab = sub(b, a)
    t = dot(sub(p, a), ab) / max(dot(ab, ab), 1e-9)
    t = min(1.0, max(0.0, t))
    return length(sub(p, add(a, scale(ab, t))))


def pct(values, q):
    if not values:
        return None
    s = sorted(values)
    return s[min(len(s) - 1, int(q * (len(s) - 1) + 0.5))]


def r1(v, n=1):
    return None if v is None else round(v, n)

# ---------------------------------------------------------------- ActorX


def chunks(b):
    o = 0
    while o + 32 <= len(b):
        cid = b[o:o + 20].split(b'\0')[0].decode('latin1')
        _, size, count = struct.unpack_from('<iii', b, o + 20)
        o += 32
        yield cid, size, count, o
        o += size * count


def read_bones(b, o, size, count):
    bones = []
    for i in range(count):
        p = o + i * size
        name = b[p:p + 64].split(b'\0')[0].decode('latin1')
        _, _, parent = struct.unpack_from('<iii', b, p + 64)
        q = struct.unpack_from('<4f', b, p + 76)
        t = struct.unpack_from('<3f', b, p + 92)
        bones.append({'name': name, 'parent': parent, 'q': q, 't': t})
    return bones


def read_psk(path):
    b = open(path, 'rb').read()
    mesh = {'points': [], 'bones': [], 'weights': [], 'faces': 0}
    for cid, size, count, o in chunks(b):
        if cid == 'PNTS0000':
            mesh['points'] = [struct.unpack_from('<3f', b, o + i * size) for i in range(count)]
        elif cid in ('FACE0000', 'FACE3200'):
            mesh['faces'] = count
        elif cid == 'REFSKELT':
            mesh['bones'] = read_bones(b, o, size, count)
        elif cid == 'RAWWEIGHTS':
            mesh['weights'] = [struct.unpack_from('<fii', b, o + i * size) for i in range(count)]
    return mesh


def read_psa(path):
    b = open(path, 'rb').read()
    clip = {}
    for cid, size, count, o in chunks(b):
        if cid == 'BONENAMES':
            clip['bones'] = read_bones(b, o, size, count)
        elif cid == 'ANIMINFO':
            clip['name'] = b[o:o + 64].split(b'\0')[0].decode('latin1')
            vals = struct.unpack_from('<iiiifffiii', b, o + 128)
            clip['rate'], clip['frames'] = vals[6], vals[9]
        elif cid == 'ANIMKEYS':
            clip['keys'] = [(struct.unpack_from('<3f', b, o + i * size), struct.unpack_from('<4f', b, o + i * size + 12))
                            for i in range(count)]
    return clip


def world_pose(bones, local, conv):
    """local: list of (t, q). conv: (conj_root, conj_rest) ActorX quaternion convention."""
    out = []
    for i, bone in enumerate(bones):
        t, q = local[i]
        if conv[0] if i == 0 else conv[1]:
            q = qconj(q)
        p = bone['parent']
        if i == 0 or p < 0 or p >= i:
            out.append((t, q))
        else:
            pt, pq = out[p]
            out.append((add(pt, qrot(pq, t)), qmul(pq, q)))
    return out


def clip_local(clip, at, mesh_bones):
    """Local (t, q) of every mesh bone at clip time `at`, linearly interpolated between frames.
    Bones the clip has no track for (sockets, attachment bones) keep the mesh rest pose."""
    if 'index' not in clip:
        names = {b['name']: i for i, b in enumerate(clip['bones'])}
        clip['index'] = [names.get(b['name'], -1) for b in mesh_bones]
    nb, frames = len(clip['bones']), clip['frames']
    f = min(max(at * clip['rate'], 0.0), frames - 1)
    i0 = int(math.floor(f))
    i1 = min(i0 + 1, frames - 1)
    a = f - i0
    k0, k1 = clip['keys'][i0 * nb:(i0 + 1) * nb], clip['keys'][i1 * nb:(i1 + 1) * nb]
    out = []
    for bone, j in zip(mesh_bones, clip['index']):
        if j < 0:
            out.append((bone['t'], bone['q']))
        else:
            out.append((lerp3(k0[j][0], k1[j][0], a), nlerp(k0[j][1], k1[j][1], a)))
    return out

# ---------------------------------------------------------------- property JSON


def load_json(path):
    with open(path, encoding='utf-8') as f:
        return json.load(f)


def vec(d, default=(0.0, 0.0, 0.0)):
    if not isinstance(d, dict):
        return default
    return (d.get('X', 0.0), d.get('Y', 0.0), d.get('Z', 0.0))


def rot3(d):
    d = d or {}
    return (d.get('Pitch', 0.0), d.get('Yaw', 0.0), d.get('Roll', 0.0))


def compact(v):
    if isinstance(v, dict):
        if set(v) == {'TagName'}:
            return v['TagName']
        if 'ObjectName' in v:
            return v['ObjectName'].split("'")[1] if "'" in v['ObjectName'] else v['ObjectName']
        if set(v) == {'package', 'export_hash'}:
            return v['package'].rsplit('/', 1)[-1]
        return {k: compact(x) for k, x in v.items() if x not in (None, [], {}, '', 'None')}
    if isinstance(v, list):
        return [compact(x) for x in v]
    if isinstance(v, str) and v.startswith('/Game/') and '.' in v:
        return v.rsplit('.', 1)[-1]
    return v


def physics_bodies(path):
    bodies = []
    for e in load_json(path):
        if e.get('Type') not in ('SkeletalBodySetup', 'BodySetup'):
            continue
        p = e.get('Properties') or {}
        geo = p.get('AggGeom') or {}
        for kind in ('SphylElems', 'SphereElems', 'BoxElems', 'TaperedCapsuleElems'):
            for el in geo.get(kind) or []:
                box = (el.get('X'), el.get('Y'), el.get('Z'))
                bodies.append({
                    'bone': p.get('BoneName'), 'kind': kind[:-5],
                    'center': vec(el.get('Center')), 'rot': rot3(el.get('Rotation')),
                    'radius': el.get('Radius', el.get('Radius0')), 'radius1': el.get('Radius1'),
                    'length': el.get('Length'), 'box': box,
                    'half': tuple((v or 0.0) * 0.5 for v in box),  # FKBoxElem X/Y/Z are full sizes
                    'physics': p.get('PhysicsType'),
                })
    return bodies


def find_object(exports, ref):
    if not isinstance(ref, dict):
        return None
    short = ref.get('ObjectName', '').split(':')[-1].rstrip("'")
    return next((e for e in exports if e.get('Name') == short), None)


def montage_info(path):
    exports = load_json(path)
    am = next((e for e in exports if e.get('Type') == 'AnimMontage'), None)
    if not am:
        return None
    p = am.get('Properties') or {}
    tracks = []
    for track in p.get('SlotAnimTracks') or []:
        segs = []
        for s in ((track.get('AnimTrack') or {}).get('AnimSegments') or []):
            segs.append({'anim': compact(s.get('AnimReference')), 'start': s.get('StartPos', 0.0),
                         'from': s.get('AnimStartTime', 0.0), 'to': s.get('AnimEndTime', 0.0),
                         'rate': s.get('AnimPlayRate', 1.0), 'loops': s.get('LoopingCount', 1)})
        tracks.append({'slot': track.get('SlotName'), 'segments': segs})
    notifies = []
    for n in p.get('Notifies') or []:
        obj = find_object(exports, n.get('NotifyStateClass') or n.get('Notify'))
        payload = compact((obj or {}).get('Properties') or {})
        cls = (obj or {}).get('Type') or n.get('NotifyName')
        if cls and cls.startswith('AnimNotify_AkEvent'):
            continue  # sound events
        notifies.append({'time': round(n.get('LinkValue', 0.0), 4), 'duration': round(n.get('Duration', 0.0), 4),
                         'class': cls, 'payload': payload})
    notifies.sort(key=lambda x: x['time'])
    return {'name': am.get('Name'), 'length': p.get('SequenceLength'), 'rate_scale': p.get('RateScale', 1.0),
            'blend_in': compact(p.get('BlendIn')), 'blend_out': compact(p.get('BlendOut')),
            'blend_out_trigger': p.get('BlendOutTriggerTime'),
            'sections': [(s.get('SectionName'), round(s.get('LinkValue', 0.0), 4), s.get('NextSectionName'))
                         for s in p.get('CompositeSections') or []],
            'tracks': tracks, 'segments': tracks[0]['segments'] if tracks else [], 'notifies': notifies}


def hit_windows(m):
    """Damage windows: notify states whose begin event is an Event.Attack.Collision.On tag."""
    out = []
    for n in m['notifies']:
        p = n['payload'] if isinstance(n['payload'], dict) else {}
        tag = p.get('BeginEventTag') or ''
        if isinstance(tag, str) and tag.startswith('Event.Attack.Collision.On') and n['duration'] > 0:
            out.append({'open': n['time'], 'close': round(n['time'] + n['duration'], 4), 'tag': tag,
                        'end_tag': p.get('EndEventTag'), 'event': p.get('EventTag')})
    return out


def pick_blueprint(mob_dir, mob):
    exact = os.path.join(mob_dir, 'BP_%s_Common.json' % mob)
    if os.path.exists(exact):
        return exact
    plain = os.path.join(mob_dir, 'BP_%s.json' % mob)
    if os.path.exists(plain):
        return plain
    for p in sorted(glob.glob(os.path.join(mob_dir, 'BP_*.json'))):
        if 'AIController' not in p and any(e.get('Type') == 'CapsuleComponent' for e in load_json(p)):
            return p
    return None


def blueprint_numbers(path):
    """Capsule, movement, mesh offset and the class's own numeric variables (AI distances, delays)."""
    out = {'asset': os.path.basename(path)}
    for e in load_json(path):
        p = e.get('Properties') or {}
        t, name = e.get('Type', ''), e.get('Name', '')
        if t == 'CapsuleComponent':
            out['capsule'] = {k: p[k] for k in ('CapsuleHalfHeight', 'CapsuleRadius') if k in p}
        elif 'CharacterMovement' in t:
            out['movement'] = {k: v for k, v in p.items() if isinstance(v, (int, float))}
        elif t == 'SkeletalMeshComponent' and name == 'CharacterMesh0':
            out['mesh_offset'] = {'location': vec(p.get('RelativeLocation')), 'rotation': rot3(p.get('RelativeRotation'))}
        elif name.startswith('Default__') and t.endswith('_C'):
            out['variables'] = {k: v for k, v in p.items() if isinstance(v, (int, float)) and not isinstance(v, bool)}
    return out


def hitbox_components(path):
    """BP_DCHitBox components: box hit volumes attached to skeleton bones (SCS nodes)."""
    exports = load_json(path)
    by_name = {e.get('Name'): e for e in exports}
    out = []
    for e in exports:
        if e.get('Type') != 'SCS_Node':
            continue
        p = e.get('Properties') or {}
        cls = (p.get('ComponentClass') or {}).get('ObjectName', '')
        if 'HitBox' not in cls:
            continue
        name = (p.get('ComponentTemplate') or {}).get('ObjectName', '').split(':')[-1].rstrip("'")
        comp = (by_name.get(name) or {}).get('Properties') or {}
        out.append({'name': p.get('InternalVariableName') or name,
                    'type': (comp.get('HitBoxType') or 'EHitBoxType::(class default)').split('::')[-1],
                    'bone': p.get('AttachToName'), 'parent': p.get('ParentComponentOrVariableName'),
                    'extent': vec(comp.get('BoxExtent'), (32.0, 32.0, 32.0)),  # UBoxComponent default
                    'center': vec(comp.get('RelativeLocation')), 'rot': rot3(comp.get('RelativeRotation')),
                    'scale': vec(comp.get('RelativeScale3D'), (1.0, 1.0, 1.0))})
    return out


def abilities_in(mob_dir):
    out = {}
    for p in sorted(glob.glob(os.path.join(mob_dir, '**', 'GA_*.json'), recursive=True)):
        for e in load_json(p):
            if not (e.get('Name') or '').startswith('Default__'):
                continue
            pr = e.get('Properties') or {}
            out[os.path.splitext(os.path.basename(p))[0]] = {
                'montage': compact(pr.get('MontageToPlay')), 'melee_data': compact(pr.get('MeleeAttackData')),
                'triggers': [compact(t.get('TriggerTag')) for t in pr.get('AbilityTriggers') or []],
                'numbers': {k: v for k, v in pr.items() if isinstance(v, (int, float)) and not isinstance(v, bool)}}
    return out

# ---------------------------------------------------------------- decoded data assets


class Decoded:
    def __init__(self, root):
        self.root = root

    def props(self, game_path):
        if not self.root or not isinstance(game_path, str):
            return None
        rel = game_path.split('.')[0].replace('/Game/', '', 1)
        hits = glob.glob(os.path.join(self.root, '*', 'DungeonCrawler', 'Content', rel + '.json'))
        if not hits:
            return None
        exports = load_json(hits[0]).get('exports') or []
        return exports[0].get('properties') if exports else None

    def monster(self, mob):
        for grade in ('Common', 'Elite', 'Nightmare'):
            path = '/Game/DungeonCrawler/Data/Generated/V2/Monster/Monster/Id_Monster_%s_%s' % (mob, grade)
            p = self.props(path)
            if p:
                return path.rsplit('/', 1)[-1], p
        return None, None


def numbers(p):
    return {k: v for k, v in (p or {}).items() if isinstance(v, (int, float)) and not isinstance(v, bool)}


def decoded_facts(data, mob):
    if not data.root:
        return None
    out = {'source': 'decoded extraction (may predate the FModel export build)'}
    out['hitbox_damage_percent'] = {}
    for kind in ('Head', 'Body', 'Arm', 'Hand', 'Leg', 'Foot', 'None'):
        p = data.props('/Game/DungeonCrawler/Data/Generated/V2/Constant/Constant/Id_Constant_Hitbox_' + kind)
        if p and 'FloatValue' in p:
            out['hitbox_damage_percent'][kind] = p['FloatValue']
    p = data.props('/Game/DungeonCrawler/Data/Generated/V2/Constant/Constant/Id_Constant_HitboxState_Defending')
    if p:
        out['hitbox_state_defending'] = p.get('FloatValue')
    name, mon = data.monster(mob)
    if not mon:
        out['monster'] = None
        return out
    out['monster'] = {'asset': name, 'class': compact(mon.get('ClassType')), 'grade': compact(mon.get('GradeType')),
                      'types': compact(mon.get('CharacterTypes')), 'stats': {}, 'abilities': {}}
    for eff in mon.get('Effects') or []:
        ep = data.props(eff)
        if ep and 'Initialize' in json.dumps(ep.get('EffectClass')):
            out['monster']['stats'] = numbers(ep)
    for ab in mon.get('Abilities') or []:
        ap = data.props(ab) or {}
        ga = compact(ap.get('Class'))
        row = {'asset': ab.rsplit('.', 1)[-1]}
        for eff in ap.get('Effects') or []:
            ep = data.props(eff) or {}
            if compact(ep.get('EventTag')) == 'Event.Attack.Hit':
                row['damage'] = dict(numbers(ep), tags=compact(ep.get('AssetTags')))
            elif ep.get('GrantedTags'):
                row['granted_tags'] = compact(ep.get('GrantedTags'))
        out['monster']['abilities'][ga] = row
    return out

# ---------------------------------------------------------------- mesh fit


PLACEMENTS = ('none', 'mirror_angles', 'mirror_quat')


def local_frame(center, rot, mode):
    if mode == 'none':
        return center, rotator_quat(*rot)
    c = (center[0], -center[1], center[2])
    if mode == 'mirror_angles':
        return c, rotator_quat(-rot[0], -rot[1], rot[2])
    return c, qmirror(rotator_quat(*rot))


def place(pose, index, center, rot, mode):
    t, q = pose[index]
    c, lq = local_frame(center, rot, mode)
    return add(t, qrot(q, c)), qmul(q, lq)


def gaps_to(shape, center, q, pts, verts):
    """Signed distance of each vertex to the shape surface (negative inside)."""
    if shape['kind'] in ('Sphyl', 'TaperedCapsule', 'Sphere'):
        axis = qrot(q, (0.0, 0.0, 1.0))
        half = (shape.get('length') or 0.0) * 0.5
        a, b = add(center, scale(axis, half)), sub(center, scale(axis, half))
        r = shape.get('radius') or 0.0
        return [seg_dist(pts[i], a, b) - r for i in verts]
    ext, inv, gaps = shape['half'], qconj(q), []
    for i in verts:
        lp = qrot(inv, sub(pts[i], center))
        out = [max(0.0, abs(lp[k]) - ext[k]) for k in range(3)]
        gaps.append(length(out) if any(out) else -min(ext[k] - abs(lp[k]) for k in range(3)))
    return gaps


def skinned_sets(mesh, min_w=0.5):
    by_bone = {}
    for w, pi, bi in mesh['weights']:
        if w >= min_w:
            by_bone.setdefault(bi, []).append(pi)
    return by_bone


def dominant_bone(mesh):
    best = {}
    for w, pi, bi in mesh['weights']:
        if w > best.get(pi, (0.0, -1))[0]:
            best[pi] = (w, bi)
    return {pi: bi for pi, (w, bi) in best.items()}


def pick_convention(mesh):
    bones, pts = mesh['bones'], mesh['points']
    sets = skinned_sets(mesh)
    children = {}
    for i, b in enumerate(bones):
        children.setdefault(b['parent'], []).append(i)
    best = None
    for conv in ((False, False), (False, True), (True, False), (True, True)):
        pose = world_pose(bones, [(b['t'], b['q']) for b in bones], conv)
        errs = []
        for bi, idx in sets.items():
            kids = [c for c in children.get(bi, []) if c != bi]
            if not kids or len(idx) < 30:
                continue
            a, c = pose[bi][0], pose[kids[0]][0]
            if length(sub(c, a)) < 1.0:
                continue
            errs.append(pct([seg_dist(pts[i], a, c) for i in idx[::3]], 0.5))
        score = pct(errs, 0.5) if errs else 1e9
        if best is None or score < best[0]:
            best = (score, conv, pose)
    return best


def side_bone(names, side, key):
    """Index of the bone whose name holds `key` and a left/right token (UE `upperarm_l`, Biped
    `Bip001-L-UpperArm`, `Bip001_L_Foot`)."""
    import re
    tok = re.compile(r'(^|[_\-\s])%s([_\-\s\d]|$)' % side, re.I)
    for i, n in enumerate(names):
        low = n.lower()
        if key in low and tok.search(n) and 'twist' not in low and 'ik' not in low.split('_')[0]:
            return i
    return None


def body_axes(pose, names, bones):
    """Forward from each foot to its first child (ball/toe); right from the left to the right upper arm.
    Name-based, so it survives the export mirror. Without feet, the UE convention: meshes face +Y, which
    the export mirror turns into -Y."""
    vs = []
    for side in ('l', 'r'):
        f = side_bone(names, side, 'foot')
        kids = [i for i, b in enumerate(bones) if f is not None and b['parent'] == f]
        if f is not None and kids:
            vs.append(sub(pose[kids[0]][0], pose[f][0]))
    v = (sum(x[0] for x in vs), sum(x[1] for x in vs), 0.0)
    fwd, source = (unit(v), 'feet') if vs and length(v) > 1e-3 else ((0.0, -1.0, 0.0), 'UE default (+Y mesh forward)')
    a, b = side_bone(names, 'l', 'upperarm'), side_bone(names, 'r', 'upperarm')
    if a is not None and b is not None:
        s = sub(pose[b][0], pose[a][0])
        right = unit(sub((s[0], s[1], 0.0), scale(fwd, dot(s, fwd))))
    else:
        right = (-fwd[1], fwd[0], 0.0)  # mirrored export: forward -Y gives right -X, as measured on UE rigs
    return fwd, right, source


def parse_socket(name):
    """CS_<part>?Ch=<collision channel>?Tag=<hit event tag>_<n>: (part, channel, tag, n)."""
    head, *params = name.split('?')
    n = None
    if params:
        last, _, idx = params[-1].rpartition('_')
        if idx.isdigit() and '=' in last:
            params[-1], n = last, int(idx)
    else:
        head, _, idx = head.rpartition('_')
        n = int(idx) if idx.isdigit() else None
        head = head or 'CS'
    kv = dict(p.partition('=')[::2] for p in params)
    return head, kv.get('Ch', ''), kv.get('Tag', ''), n


def json_sockets(dirs):
    """SkeletalMeshSocket definitions from skeleton / mesh JSON (full names; .psk names stop at 64 chars)."""
    out = {}
    for d in dirs:
        for p in glob.glob(os.path.join(d, '**', '*.json'), recursive=True):
            base = os.path.basename(p)
            if not (base.startswith(('SKEL_', 'SK_')) or 'Skeleton' in base):
                continue
            text = open(p, encoding='utf-8', errors='ignore').read()
            if '"SkeletalMeshSocket"' not in text:
                continue
            for e in json.loads(text):
                if e.get('Type') == 'SkeletalMeshSocket':
                    pr = e.get('Properties') or {}
                    if pr.get('SocketName'):
                        out.setdefault(pr['SocketName'], {'name': pr['SocketName'], 'bone': pr.get('BoneName'),
                                                          'loc': vec(pr.get('RelativeLocation')),
                                                          'rot': rot3(pr.get('RelativeRotation')), 'file': base})
    return out


def collision_sockets(names, ix, dirs):
    """CS_ sockets as descriptors, from JSON when it defines them, else from the .psk bones."""
    socks = [s for s in json_sockets(dirs).values() if s['name'].startswith('CS_') and s['bone'] in ix]
    if socks:
        for s in socks:
            s['source'] = 'json'
    else:
        socks = [{'name': n, 'index': i, 'source': 'psk'} for i, n in enumerate(names) if n.startswith('CS_')]
    for s in socks:
        s['part'], s['channel'], s['tag'], s['n'] = parse_socket(s['name'])
        # ?Req=<state tag>: the socket only counts while the owner has that tag (SkeletonWarlord's blade
        # grows 15 cm per State.ActorStatus.Buff.Monster.SkeletonWarlord.LvN), so it is not base reach
        req = [p[4:] for p in s['name'].split('?')[1:] if p.startswith('Req=')]
        s['req'] = req[0].rpartition('_')[0] if req and req[0].rpartition('_')[2].isdigit() else (req[0] if req else '')
    return socks


def sock_pos(pose, s, ctx):
    if s['source'] == 'psk':
        return pose[s['index']][0]
    return place(pose, ctx['ix'][s['bone']], s['loc'], s['rot'], ctx['placement'])[0]


def socket_groups(socks, with_req=False):
    """(part, channel) -> sockets; state-gated (?Req=) sockets only when with_req, so tracks show base reach."""
    groups = {}
    for s in socks:
        if s.get('req') and not with_req:
            continue
        groups.setdefault((s['part'], s['channel']), []).append(s)
    return groups


def sockets_for(tag, groups):
    """Sockets a hit window drives: its BeginEventTag names the sockets' Ch= channel (exact or child tag)."""
    exact = [s for (h, ch), ss in groups.items() if ch and (ch == tag or ch.startswith(tag + '.')) for s in ss]
    if exact:
        return exact, 'CS_ sockets whose channel is %s or a child tag' % tag
    parent = [s for (h, ch), ss in groups.items() if ch and tag.startswith(ch + '.') for s in ss]
    if parent:
        return parent, 'CS_ sockets on a parent channel of %s' % tag
    plain = [s for (h, ch), ss in groups.items() if not ch for s in ss]
    if plain:
        return plain, 'unchanneled CS_ sockets (inference: no channel matches)'
    return [], None

# ---------------------------------------------------------------- montage time


def seg_at(segments, t):
    """Montage time -> (segment, time inside its animation), honouring each segment's play rate."""
    last = None
    for s in segments:
        rate = s['rate'] or 1.0
        span_anim = max(0.0, s['to'] - s['from'])
        span = span_anim / abs(rate) * max(1, s['loops'] or 1)
        last = s
        if s['start'] - 1e-5 <= t <= s['start'] + span + 1e-5:
            local = (t - s['start']) * abs(rate)
            if span_anim > 0 and (s['loops'] or 1) > 1:
                local = local % span_anim
            local = min(local, span_anim)
            return s, (s['from'] + local) if rate > 0 else (s['to'] - local)
    if last is None:
        return None, 0.0
    return last, last['to'] if (last['rate'] or 1.0) > 0 else last['from']


class Clips:
    def __init__(self, root, mob_dir):
        self.mob_dir = os.path.normpath(mob_dir)
        self.paths, self.loaded = {}, {}
        for top in ('Characters', 'Item'):
            for d, _, files in os.walk(os.path.join(root, top)):
                for f in files:
                    if f.endswith('.psa'):
                        self.paths.setdefault(f[:-4], []).append(os.path.join(d, f))

    def get(self, name):
        if name not in self.loaded:
            cands = self.paths.get(name) or []
            path = max(cands, key=lambda p: len(os.path.commonprefix([os.path.normpath(p), self.mob_dir])), default=None)
            self.loaded[name] = (read_psa(path), path) if path else (None, None)
        return self.loaded[name]


def pose_at(ctx, m, t):
    seg, at = seg_at(m['segments'], t)
    if not seg:
        return None, 'montage has no segments'
    clip, _ = ctx['clips'].get(seg['anim'])
    if not clip:
        return None, 'clip %s not exported' % seg['anim']
    return world_pose(ctx['bones'], clip_local(clip, at, ctx['bones']), ctx['conv']), seg['anim']


def attack_track(ctx, m, window):
    """Where the active collision sockets are while the window is open (60 Hz, interpolated)."""
    sockets, source = sockets_for(window['tag'], ctx['groups'])
    if not sockets:
        return {'error': 'no collision sockets in the skeleton'}
    pose0, err = pose_at(ctx, m, 0.0)
    if pose0 is None:
        return {'error': err}
    fwd, right, ground = ctx['fwd'], ctx['right'], ctx['ground']
    root0, q0 = pose0[0]
    a, b = window['open'], window['close']
    steps = max(2, int(round((b - a) * 60)) + 1)
    samples, prev, speeds = [], None, []
    clips = set()
    for k in range(steps):
        t = a + (b - a) * k / (steps - 1)
        pose, clip = pose_at(ctx, m, t)
        if pose is None:
            return {'error': clip}
        clips.add(clip)
        pts = [sock_pos(pose, x, ctx) for x in sockets]
        rel = [sub(p, root0) for p in pts]
        # facing now: the start facing turned by the root bone's own rotation since t=0
        root_t, qr = pose[0]
        turn = qmul(qr, qconj(q0))
        f_t = unit(sub(qrot(turn, fwd), (0.0, 0.0, qrot(turn, fwd)[2])))
        r_t = unit(sub(qrot(turn, right), (0.0, 0.0, qrot(turn, right)[2])))
        relc = [sub(p, root_t) for p in pts]
        tip = max(range(len(pts)), key=lambda j: math.hypot(relc[j][0], relc[j][1]))
        if prev is not None:
            dt = (b - a) / (steps - 1)
            speeds.append(max(length(sub(p, q)) / dt for p, q in zip(pts, prev)))
        prev = pts
        samples.append({'t': round(t, 3),
                        'forward': max(dot(r, fwd) for r in rel),
                        'from_root': max(dot(r, f_t) for r in relc),
                        'horizontal': max(math.hypot(r[0], r[1]) for r in rel),
                        'side': (min(dot(r, r_t) for r in relc), max(dot(r, r_t) for r in relc)),
                        'height': (min(p[2] for p in pts) - ground, max(p[2] for p in pts) - ground),
                        'azimuth': math.degrees(math.atan2(dot(relc[tip], r_t), dot(relc[tip], f_t))),
                        'turn': math.degrees(math.atan2(dot(f_t, right), dot(f_t, fwd))),
                        'lunge': dot(sub(root_t, root0), fwd)})
    az = [s['azimuth'] for s in samples]
    return {'window': (a, b), 'sockets': len(sockets), 'socket_source': source, 'clips': sorted(clips),
            'forward_reach_max': r1(max(s['forward'] for s in samples)),
            'reach_from_root_max': r1(max(s['from_root'] for s in samples)),
            'horizontal_reach_max': r1(max(s['horizontal'] for s in samples)),
            'side_range': (r1(min(s['side'][0] for s in samples)), r1(max(s['side'][1] for s in samples))),
            'height_range': (r1(min(s['height'][0] for s in samples)), r1(max(s['height'][1] for s in samples))),
            'tip_azimuth': {'open': r1(az[0]), 'close': r1(az[-1]), 'min': r1(min(az)), 'max': r1(max(az))},
            'root_turn_deg': (r1(samples[0]['turn']), r1(samples[-1]['turn'])),
            'root_lunge': (r1(samples[0]['lunge']), r1(samples[-1]['lunge'])),
            'socket_speed_max_cm_s': r1(max(speeds), 0) if speeds else None}


def speed_profile(ctx, m, window, hz=30):
    """Fastest active socket speed over the whole montage: shows wind-up, strike and recovery."""
    sockets, _ = sockets_for(window['tag'], ctx['groups'])
    total = m['length'] or 0.0
    if not sockets or total <= 0:
        return None
    n = int(total * hz) + 1
    prev, prof = None, []
    for k in range(n):
        t = min(total, k / hz)
        pose, _ = pose_at(ctx, m, t)
        if pose is None:
            return None
        pts = [sock_pos(pose, x, ctx) for x in sockets]
        if prev is not None:
            prof.append((round(t, 3), round(max(length(sub(p, q)) for p, q in zip(pts, prev)) * hz)))
        prev = pts
    peak = max(prof, key=lambda x: x[1]) if prof else None
    fast = [t for t, v in prof if peak and v >= 0.5 * peak[1]]
    return {'hz': hz, 'peak': peak, 'over_half_peak': (fast[0], fast[-1]) if fast else None, 'profile': prof}

# ---------------------------------------------------------------- study


def study(root, mob_rel, out_dir, data_root=None, mesh_rel=None, bp_rel=None):
    mob_dir = os.path.join(root, mob_rel)
    mob = os.path.basename(mob_rel.rstrip('/\\'))
    if mesh_rel:
        mesh_path = os.path.join(root, mesh_rel)
    else:
        psks = glob.glob(os.path.join(mob_dir, '**', 'SK_*.psk'), recursive=True)
        if not psks:
            raise SystemExit('no SK_*.psk under ' + mob_dir)
        mesh_path = max(psks, key=os.path.getsize)
    mesh = read_psk(mesh_path)
    bones = mesh['bones']
    names = [b['name'] for b in bones]
    score, conv, pose = pick_convention(mesh)
    pts = mesh['points']
    ix = {n: i for i, n in enumerate(names)}
    ground = min(p[2] for p in pts)
    fwd, right, axes_source = body_axes(pose, names, bones)

    def pos(n):
        return pose[ix[n]][0] if n in ix else None

    def dist(a, b):
        pa, pb = pos(a), pos(b)
        return r1(length(sub(pa, pb))) if pa and pb else None

    proportions = {
        'height_cm': r1(max(p[2] for p in pts) - ground), 'foot_z': r1(ground),
        'pelvis_height': r1(pos('pelvis')[2] - ground) if pos('pelvis') else None,
        'head_bone_height': r1(pos('head')[2] - ground) if pos('head') else None,
        'shoulder_width': dist('upperarm_l', 'upperarm_r'),
        'upper_arm': dist('upperarm_r', 'lowerarm_r'), 'forearm': dist('lowerarm_r', 'hand_r'),
        'thigh': dist('thigh_r', 'calf_r'), 'shin': dist('calf_r', 'foot_r'),
    }
    report = {'mob': mob, 'mesh': os.path.relpath(mesh_path, root), 'triangles': mesh['faces'],
              'vertices': len(pts), 'bones': len(bones),
              'convention': {'conj_root': conv[0], 'conj_other': conv[1], 'bone_to_skin_p50_cm': round(score, 2)},
              'axes': {'forward': [round(v, 3) for v in fwd], 'right': [round(v, 3) for v in right], 'source': axes_source},
              'proportions': proportions}
    sets = skinned_sets(mesh, 0.5)

    # physics bodies (ragdoll / physics layer); also decides how JSON-local shapes are placed
    phys = [p for p in glob.glob(os.path.join(mob_dir, '**', '*.json'), recursive=True)
            if '"PhysicsAsset"' in open(p, encoding='utf-8', errors='ignore').read(4000)]
    placement = 'mirror_quat'
    weapon_bodies = []
    if phys:
        bodies = [b for b in physics_bodies(phys[0]) if b['bone'] in ix]
        results = {}
        for mode in PLACEMENTS:
            rows = []
            for body in bodies:
                verts = sets.get(ix[body['bone']], [])
                if not verts:
                    rows.append((body, None))
                    continue
                c, q = place(pose, ix[body['bone']], body['center'], body['rot'], mode)
                g = gaps_to(body, c, q, pts, verts)
                rows.append((body, {'center': c, 'verts': len(g), 'inside': sum(1 for x in g if x <= 0) / len(g),
                                    'p50': pct(g, 0.5), 'p95': pct(g, 0.95)}))
            tot = sum(f['verts'] for _, f in rows if f)
            results[mode] = (sum(f['inside'] * f['verts'] for _, f in rows if f) / max(1, tot), rows)
        placement = max(results, key=lambda k: results[k][0])
        covered, rows = results[placement]
        report['physics_bodies'] = {
            'asset': os.path.relpath(phys[0], root), 'placement': placement,
            'skin_inside_by_placement': {k: round(v[0], 3) for k, v in results.items()},
            'bodies': [{'bone': b['bone'], 'shape': b['kind'], 'radius': r1(b['radius'], 2), 'length': r1(b['length'], 2),
                        'box': [r1(v) for v in b['box']] if b['kind'] == 'Box' else None,
                        'physics': b['physics'],
                        'skin_inside': f and round(f['inside'], 3), 'gap_p50_cm': f and r1(f['p50'], 2),
                        'gap_p95_cm': f and r1(f['p95'], 2)} for b, f in rows]}
        weapon_bodies = [b for b in bodies if b['bone'].lower().startswith('weapon')]

    # blueprint: capsule, AI distances, damage hitboxes
    bp = os.path.join(root, bp_rel) if bp_rel else pick_blueprint(mob_dir, mob)
    hitboxes = []
    if bp:
        report['blueprint'] = blueprint_numbers(bp)
        report['blueprint_path'] = os.path.relpath(bp, root)
        hitboxes = hitbox_components(bp)
    ai = glob.glob(os.path.join(mob_dir, 'BP_*AIController*.json'))
    if ai:
        sight = {}
        for e in load_json(ai[0]):
            if e.get('Type') == 'AISenseConfig_Sight':
                sight = numbers(e.get('Properties'))
        report['ai_sight'] = sight

    if hitboxes:
        dom = dominant_bone(mesh)
        boxes = []
        inside_any = set()
        for hb in hitboxes:
            if hb['bone'] not in ix:
                boxes.append(dict(hb, error='bone %s not in skeleton' % hb['bone']))
                continue
            half = tuple(e * s for e, s in zip(hb['extent'], hb['scale']))
            c, q = place(pose, ix[hb['bone']], hb['center'], hb['rot'], placement)
            shape = {'kind': 'Box', 'half': half}
            own = sets.get(ix[hb['bone']], [])
            g = gaps_to(shape, c, q, pts, own) if own else []
            allg = gaps_to(shape, c, q, pts, range(len(pts)))
            hit = {i for i, x in enumerate(allg) if x <= 0}
            inside_any |= hit
            inv = qconj(q)
            loc = [qrot(inv, sub(pts[i], c)) for i in own]
            skin_half = [pct([abs(v[k]) for v in loc], 0.95) for k in range(3)] if loc else None
            boxes.append({'type': hb['type'], 'bone': hb['bone'], 'size_cm': [r1(2 * v) for v in half],
                          'offset_cm': [r1(v) for v in hb['center']], 'rotation': [r1(v) for v in hb['rot']],
                          'own_skin_verts': len(own), 'own_skin_inside': round(sum(1 for x in g if x <= 0) / len(g), 3) if g else None,
                          'own_gap_p95_cm': r1(pct(g, 0.95), 2) if g else None,
                          'box_over_skin_p95': [r1(h / s, 2) if s else None for h, s in zip(half, skin_half)] if skin_half else None,
                          'verts_inside': len(hit)})
        body = [i for i in range(len(pts)) if not names[dom.get(i, 0)].lower().startswith('weapon')]
        miss = {}
        for i in body:
            if i not in inside_any:
                miss[names[dom.get(i, 0)]] = miss.get(names[dom.get(i, 0)], 0) + 1
        report['damage_hitboxes'] = {
            'blueprint': os.path.basename(bp), 'count': len(boxes), 'placement': placement,
            'body_verts_inside_any': round(sum(1 for i in body if i in inside_any) / max(1, len(body)), 3),
            'uncovered_by_bone': sorted(miss.items(), key=lambda x: -x[1])[:10], 'boxes': boxes}

    # collision sockets
    socks = collision_sockets(names, ix, [mob_dir, os.path.dirname(mesh_path)])
    groups = socket_groups(socks)
    report['collision_sockets'] = [{'part': h, 'channel': ch, 'count': len(ss), 'source': ss[0]['source'],
                                    'hit_tags': sorted({x['tag'] for x in ss if x['tag']}),
                                    'requires': sorted({x['req'] for x in ss if x.get('req')}),
                                    'parents': sorted({x['bone'] if x['source'] == 'json' else names[bones[x['index']]['parent']]
                                                       for x in ss})}
                                   for (h, ch), ss in sorted(socket_groups(socks, with_req=True).items())]

    # abilities, data, montages
    abil = abilities_in(mob_dir)
    report['abilities'] = abil
    data = decoded_facts(Decoded(data_root), mob)
    if data:
        report['data'] = data
    used = {a['montage']: n for n, a in abil.items() if a.get('montage')}
    ctx = {'bones': bones, 'conv': conv, 'clips': Clips(root, mob_dir), 'groups': groups, 'ix': ix,
           'placement': placement, 'fwd': fwd, 'right': right, 'ground': ground}
    montages = []
    for p in sorted(glob.glob(os.path.join(mob_dir, '**', 'AM_*.json'), recursive=True)):
        m = montage_info(p)
        if not m:
            continue
        m['used_by'] = used.get(m['name'])
        m['hit_windows'] = hit_windows(m)
        for w in m['hit_windows']:
            w['track'] = attack_track(ctx, m, w)
        if m['hit_windows']:
            sp = speed_profile(ctx, m, m['hit_windows'][0])
            if sp:
                m['speed_profile'] = sp
        montages.append(m)
    montages.sort(key=lambda m: (m['used_by'] is None, m['name']))
    report['montages'] = montages

    os.makedirs(os.path.join(out_dir, mob), exist_ok=True)
    with open(os.path.join(out_dir, mob, 'study.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=1)
    with open(os.path.join(out_dir, mob, 'study.md'), 'w', encoding='utf-8') as f:
        f.write(markdown(report))
    return report

# ---------------------------------------------------------------- report


def fmt(v):
    if isinstance(v, (list, tuple)):
        return '×'.join(fmt(x) for x in v)
    if isinstance(v, float):
        return ('%.2f' % v).rstrip('0').rstrip('.')
    return str(v)


def phase_line(m):
    w = m['hit_windows']
    if not w:
        return None
    length_ = m['length'] or 0.0
    marks = []
    for n in m['notifies']:
        p = n['payload'] if isinstance(n['payload'], dict) else {}
        tags = [v for v in p.values() if isinstance(v, str) and v.startswith('Event.')]
        for tag in tags:
            if 'Collision' in tag or tag == 'Event.Attack.Hit':
                continue
            marks.append('%s @%.2f' % (tag.replace('Event.', ''), n['time']))
    return ('wind-up %.2f s → active %s → recovery %.2f s (montage %.2f s)%s' % (
        w[0]['open'], ', '.join('%.2f–%.2f (%d ms)' % (x['open'], x['close'], round((x['close'] - x['open']) * 1000)) for x in w),
        length_ - w[-1]['close'], length_, ('; marks: ' + ', '.join(marks)) if marks else ''))


def markdown(r):
    L = ['# %s (reference study)' % r['mob'], '',
         'Reference only: measurements of the original, for proportions and timing. Not game content.', '',
         'Mesh `%s`: %d triangles, %d vertices, %d bones. ActorX convention conj root %s, conj other %s '
         '(bones run %.1f cm from their skin, median).' % (r['mesh'], r['triangles'], r['vertices'], r['bones'],
                                                          r['convention']['conj_root'], r['convention']['conj_other'],
                                                          r['convention']['bone_to_skin_p50_cm']), '',
         '## Proportions (cm, rest pose)', '', '| measure | value |', '|---|---|']
    L += ['| %s | %s |' % (k, v) for k, v in r['proportions'].items()]

    b = r.get('blueprint')
    if b:
        L += ['', '## Movement capsule and AI distances (%s)' % b['asset'], '']
        cap = b.get('capsule') or {}
        L.append('- Capsule: radius %s, half height %s; mesh offset %s, rotation %s.' % (
            cap.get('CapsuleRadius', '(class default)'), cap.get('CapsuleHalfHeight', '(class default)'),
            fmt(b.get('mesh_offset', {}).get('location', '-')), fmt(b.get('mesh_offset', {}).get('rotation', '-'))))
        if b.get('variables'):
            L.append('- Class variables: ' + ', '.join('%s %s' % (k, fmt(v)) for k, v in b['variables'].items()) + '.')
        if b.get('movement'):
            L.append('- Movement: ' + ', '.join('%s %s' % (k, fmt(v)) for k, v in b['movement'].items()) + '.')
    if r.get('ai_sight'):
        L.append('- Sight: ' + ', '.join('%s %s' % (k, fmt(v)) for k, v in r['ai_sight'].items()) + '.')

    h = r.get('damage_hitboxes')
    d = r.get('data') or {}
    mult = d.get('hitbox_damage_percent') or {}
    if h:
        L += ['', '## Damage hitboxes (BP_DCHitBox components)', '',
              '%d boxes on bones; %.0f%% of body vertices (weapon excluded) lie inside at least one box. '
              'Sizes are full box sizes in the bone frame (X runs along the bone).' % (h['count'], h['body_verts_inside_any'] * 100), '',
              '| type | damage % | bone | size cm | offset cm | own skin inside | box/skin (p95) |', '|---|---|---|---|---|---|---|']
        for x in h['boxes']:
            if 'error' in x:
                L.append('| %s | | %s | %s | | | |' % (x['type'], x['bone'], x['error']))
                continue
            L.append('| %s | %s | %s | %s | %s | %s | %s |' % (
                x['type'], mult.get(x['type'], '-'), x['bone'], fmt(x['size_cm']), fmt(x['offset_cm']),
                x['own_skin_inside'], fmt(x['box_over_skin_p95']) if x['box_over_skin_p95'] else '-'))
        if h['uncovered_by_bone']:
            L.append('')
            L.append('Body vertices outside every box, by bone: ' + ', '.join('%s %d' % kv for kv in h['uncovered_by_bone']) + '.')
        if 'hitbox_state_defending' in d:
            L.append('')
            L.append('Constant HitboxState_Defending = %s (decoded; meaning not decoded).' % d['hitbox_state_defending'])

    s = r.get('collision_sockets')
    if s:
        L += ['', '## Weapon collision sockets', '']
        L += ['- `%s` channel `%s`: %d sockets on %s%s' % (
            g['part'], g['channel'] or '(none)', g['count'], ', '.join(g['parents']),
            ' (only with %s; left out of the attack tracks)' % ', '.join(g['requires']) if g.get('requires') else '') for g in s]

    p = r.get('physics_bodies')
    if p:
        L += ['', '## Physics bodies (PhysicsAsset, separate from damage)', '',
              'Asset `%s`; placement %s (skin inside: %s).' % (p['asset'], p['placement'], ', '.join(
                  '%s %.0f%%' % (k, v * 100) for k, v in p['skin_inside_by_placement'].items())), '',
              '| bone | shape | radius | length / box | skin inside | gap p95 |', '|---|---|---|---|---|---|']
        for x in p['bodies']:
            L.append('| %s | %s | %s | %s | %s | %s |' % (x['bone'], x['shape'], x['radius'], fmt(x['box'] or x['length']),
                                                       x['skin_inside'] if x['skin_inside'] is not None else '-', x['gap_p95_cm']))

    mon = d.get('monster')
    if mon:
        L += ['', '## Data (%s)' % d['source'], '',
              '- `%s`: %s %s, %s.' % (mon['asset'], mon['class'], mon['grade'], ', '.join(mon['types'] or [])),
              '- Stats: ' + ', '.join('%s %s' % kv for kv in mon['stats'].items()) + '.']
        for ga, row in mon['abilities'].items():
            dm = row.get('damage')
            L.append('- %s: %s' % (ga, ('damage ' + ', '.join('%s %s' % (k, v) for k, v in dm.items())) if dm else 'no hit damage effect'))

    L += ['', '## Attacks', '']
    for m in r['montages']:
        if not m['hit_windows']:
            continue
        a = r['abilities'].get(m['used_by'] or '', {})
        L.append('### %s%s' % (m['name'], (' (played by %s)' % m['used_by']) if m['used_by'] else ' (not referenced by a GA here)'))
        if a:
            L.append('Ability: triggers %s; %s; melee data %s.' % (
                ', '.join(a['triggers']), ', '.join('%s %s' % kv for kv in a['numbers'].items()) or 'no numbers',
                a['melee_data']))
        L.append('Timing: ' + phase_line(m) + '.')
        L.append('Segments: %s.' % ', '.join('%s [%.2f..%.2f] x%s @%.2f' % (x['anim'], x['from'], x['to'], fmt(x['rate'] or 1), x['start'])
                                             for x in m['segments']))
        for w in m['hit_windows']:
            t = w['track']
            if 'error' in t:
                L.append('- window %.2f–%.2f: %s' % (w['open'], w['close'], t['error']))
                continue
            az = t['tip_azimuth']
            L.append('- window %.2f–%.2f (%s → %s): %d sockets (%s). Reach ahead of the start position up to %s cm, '
                     'ahead of the moving root up to %s cm; side %s..%s cm; height above feet %s..%s cm; blade tip '
                     'azimuth %s° → %s° (range %s..%s; 0 = ahead, + = right); root lunge %s → %s cm, root turn %s° → %s°; '
                     'fastest socket %s cm/s.' % (
                         w['open'], w['close'], w['tag'], w['event'], t['sockets'], t['socket_source'],
                         t['forward_reach_max'], t['reach_from_root_max'], t['side_range'][0], t['side_range'][1],
                         t['height_range'][0], t['height_range'][1], az['open'], az['close'], az['min'], az['max'],
                         t['root_lunge'][0], t['root_lunge'][1], t['root_turn_deg'][0], t['root_turn_deg'][1],
                         t['socket_speed_max_cm_s']))
        sp = m.get('speed_profile')
        if sp and sp['peak']:
            L.append('- socket speed peaks at %s cm/s at %.2f s; above half of the peak %.2f–%.2f s.' % (
                sp['peak'][1], sp['peak'][0], sp['over_half_peak'][0], sp['over_half_peak'][1]))
        L.append('')

    L += ['## All montages', '']
    for m in r['montages']:
        L.append('### %s: %.2f s%s' % (m['name'], m['length'] or 0, (' (%s)' % m['used_by']) if m['used_by'] else ''))
        L.append('Blend in %s, out %s. Sections: %s.' % (
            json.dumps(m['blend_in'], ensure_ascii=False), json.dumps(m['blend_out'], ensure_ascii=False),
            ', '.join('%s@%.2f' % (x[0], x[1]) for x in m['sections'])))
        for n in m['notifies']:
            L.append('- %.3f%s %s %s' % (n['time'], (' +%.3f' % n['duration']) if n['duration'] else '', n['class'],
                                        json.dumps(n['payload'], ensure_ascii=False)[:200]))
        L.append('')
    return '\n'.join(L)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('root')
    ap.add_argument('mob')
    ap.add_argument('out')
    ap.add_argument('--data', help='decoded extraction root (D:/DarkAndDarker-decoded)')
    ap.add_argument('--mesh', help='mesh .psk relative to root, instead of the largest SK_*.psk in the folder')
    ap.add_argument('--bp', help='Blueprint JSON relative to root, instead of BP_<mob>_Common.json')
    a = ap.parse_args()
    rep = study(a.root, a.mob, a.out, a.data, a.mesh, a.bp)
    print(rep['mob'], 'tris', rep['triangles'], 'bones', rep['bones'], 'height', rep['proportions']['height_cm'])
    h = rep.get('damage_hitboxes')
    if h:
        print('damage hitboxes', h['count'], 'body inside', h['body_verts_inside_any'])
    p = rep.get('physics_bodies')
    if p:
        print('physics placement', p['placement'], p['skin_inside_by_placement'])
    for m in rep['montages']:
        for w in m['hit_windows']:
            t = w['track']
            print(m['name'], m['used_by'], (w['open'], w['close']), t.get('error') or (
                t['forward_reach_max'], t['reach_from_root_max'], t['root_lunge'], t['height_range'], t['tip_azimuth'],
                t['root_turn_deg'], t['socket_speed_max_cm_s']))


if __name__ == '__main__':
    main()
