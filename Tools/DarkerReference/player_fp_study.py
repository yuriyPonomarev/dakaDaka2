"""First-person view of the reference player's weapon montages: where the hands, the grip and the blade tip are
on screen, frame by frame, as the player's own camera sees them.

usage: python -I player_fp_study.py <export Content/DungeonCrawler root> <weapon folder name> <out dir>
       [--body Characters/Player/Meshes/SK_DC_PC_Male_Body.psk] [--attach weapon_r] [--hz 30]

Decoded (BP_PlayerCharacter.json): FirstPersonCamera is attached to the mesh bone `camera` (Root > camera_root >
camera_rot_root at 130 cm > camera at +38 cm, so 168 cm above the feet), relative yaw 90 (the mesh's forward),
FieldOfView 106 (horizontal, UE keeps the X field of view). Screen numbers assume 16:9.

Output: <out dir>/Player/<weapon>/fp_study.json and fp_study.md. Screen x, y run -1..1 (left/bottom to
right/top); depth is centimetres along the view. Reference only: never import or convert these curves into our
assets; they are measurements to author our own motion against.
"""
import glob
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402

H_FOV = 106.0
ASPECT = 16.0 / 9.0
TAN_X = math.tan(math.radians(H_FOV / 2))
TAN_Y = TAN_X / ASPECT


def arg(flag, default):
    if flag in sys.argv:
        return sys.argv[sys.argv.index(flag) + 1]
    return default


def weapon_mesh(root, weapon):
    """Weapon .psk points in the weapon's own space and its tip: the point farthest from the grip (origin)."""
    cands = sorted(glob.glob(os.path.join(root, 'Item', 'Weapon', weapon, '**', 'SK_%s.psk' % weapon), recursive=True)) or \
        sorted(glob.glob(os.path.join(root, 'Item', 'Weapon', weapon, '**', 'SK_*.psk'), recursive=True))
    if not cands:
        return None
    w = ms.read_psk(cands[0])
    pts = w['points']
    tip = max(pts, key=ms.length)
    return {'path': os.path.relpath(cands[0], root), 'tip': tip, 'length_cm': ms.r1(ms.length(tip)), 'mesh': w}


class View:
    """The player's camera at one pose: origin and basis (forward, right, up) in export space."""

    def __init__(self, pose, ix, rest_q, fwd, right):
        t, q = pose[ix['camera']]
        d = ms.qmul(q, ms.qconj(rest_q))  # rotation of the camera bone away from its rest
        self.o = t
        self.f = ms.unit(ms.qrot(d, fwd))
        self.r = ms.unit(ms.qrot(d, right))
        self.u = ms.unit(ms.qrot(d, (0.0, 0.0, 1.0)))

    def local(self, p):
        v = ms.sub(p, self.o)
        return (ms.dot(v, self.r), ms.dot(v, self.u), ms.dot(v, self.f))

    def screen(self, p):
        x, y, z = self.local(p)
        if z <= 1.0:
            return None, z
        return (x / z / TAN_X, y / z / TAN_Y), z


def on_screen(s):
    return s is not None and abs(s[0]) <= 1.0 and abs(s[1]) <= 1.0


def where(s):
    """A screen position in words (thirds of the frame), or off-screen side."""
    if s is None:
        return 'behind'
    x, y = s
    if abs(x) > 1.0 or abs(y) > 1.0:
        side = []
        if y > 1.0:
            side.append('above')
        if y < -1.0:
            side.append('below')
        if x > 1.0:
            side.append('right')
        if x < -1.0:
            side.append('left')
        return 'off ' + '-'.join(side)
    h = 'left' if x < -1 / 3 else 'right' if x > 1 / 3 else 'centre'
    v = 'top' if y > 1 / 3 else 'bottom' if y < -1 / 3 else 'middle'
    return '%s %s' % (v, h)


def marks(m):
    out = []
    for n in m['notifies']:
        p = n['payload'] or {}
        tag = p.get('EventTag') or p.get('BeginEventTag') or n['class']
        out.append({'time': n['time'], 'duration': n['duration'], 'tag': tag, 'end': p.get('EndEventTag')})
    return sorted(out, key=lambda x: x['time'])


def phases(m):
    wins = ms.hit_windows(m)
    length = m['length'] or 0.0
    tr = [x['time'] for x in marks(m) if x['tag'] == 'Event.Attack.Transition']
    if not wins:
        return wins, [('whole', 0.0, length)]
    a, b = wins[0]['open'], wins[-1]['close']
    end = tr[0] if tr and tr[0] > b else length
    out = [('wind-up', 0.0, a), ('active', a, b), ('recovery', b, end)]
    if end < length - 1e-3:
        out.append(('tail', end, length))
    return wins, out


def cam_angles(v, fwd, right):
    """Camera turn away from the body's rest frame: yaw (+ right), pitch (+ up), roll (+ clockwise as seen), degrees."""
    up = (0.0, 0.0, 1.0)
    f = (ms.dot(v.f, right), ms.dot(v.f, up), ms.dot(v.f, fwd))
    yaw = math.degrees(math.atan2(f[0], f[2]))
    pitch = math.degrees(math.atan2(f[1], math.hypot(f[0], f[2])))
    roll = math.degrees(math.atan2(-ms.dot(v.u, right), ms.dot(v.u, up)))
    return [ms.r1(yaw), ms.r1(pitch), ms.r1(roll)]


def sample(ctx, m, view_args, tip, hz):
    ix = ctx['ix']
    length = m['length'] or 0.0
    n = max(2, int(math.floor(length * hz)) + 1)
    rows, err = [], None
    for k in range(n):
        t = min(length, k / hz)
        pose, info = ms.pose_at(ctx, m, t)
        if pose is None:
            err = info
            break
        v = View(pose, ix, *view_args)
        wt, wq = pose[ix[ctx['attach']]]
        grip = wt
        tipw = ms.add(wt, ms.qrot(wq, tip)) if tip else None
        row = {'t': round(t, 4), 'cam': [ms.r1(c) for c in v.o], 'cam_rot': cam_angles(v, view_args[1], view_args[2])}
        for name, p in (('hand_r', pose[ix['hand_r']][0]), ('hand_l', pose[ix['hand_l']][0]),
                        ('elbow_r', pose[ix['lowerarm_r']][0]), ('elbow_l', pose[ix['lowerarm_l']][0]),
                        ('grip', grip), ('tip', tipw)):
            if p is None:
                continue
            s, z = v.screen(p)
            row[name] = {'screen': [round(s[0], 3), round(s[1], 3)] if s else None, 'depth': ms.r1(z),
                         'local': [ms.r1(c) for c in v.local(p)]}
        g, tp = row['grip']['screen'], (row.get('tip') or {}).get('screen')
        if g and tp:
            row['blade_screen_deg'] = ms.r1(math.degrees(math.atan2((tp[1] - g[1]) / ASPECT, tp[0] - g[0])))
        if tipw:
            gl, tl = v.local(grip), v.local(tipw)
            d = ms.sub(tl, gl)
            # blade direction in the view: yaw + to the right, pitch + up, 0/0 = pointing straight ahead
            row['blade_view'] = {'yaw': ms.r1(math.degrees(math.atan2(d[0], d[2]))),
                                 'pitch': ms.r1(math.degrees(math.atan2(d[1], math.hypot(d[0], d[2]))))}
        rows.append(row)
    return rows, err


def summarize(rows, ph):
    out = []
    for name, a, b in ph:
        rs = [r for r in rows if a - 1e-6 <= r['t'] <= b + 1e-6]
        if not rs:
            continue
        s = {'phase': name, 'from': round(a, 3), 'to': round(b, 3), 'frames': len(rs)}
        for key in ('hand_r', 'hand_l', 'tip', 'grip'):
            pts = [r[key]['screen'] for r in rs if key in r]
            if not pts:
                continue
            vis = [p for p in pts if on_screen(p)]
            s[key] = {'start': where(pts[0]), 'end': where(pts[-1]), 'visible': round(len(vis) / len(pts), 2),
                      'start_xy': pts[0], 'end_xy': pts[-1],
                      'depth': [min(r[key]['depth'] for r in rs if key in r), max(r[key]['depth'] for r in rs if key in r)]}
            if vis:
                s[key]['x'] = [round(min(p[0] for p in vis), 2), round(max(p[0] for p in vis), 2)]
                s[key]['y'] = [round(min(p[1] for p in vis), 2), round(max(p[1] for p in vis), 2)]
        ang = [r['blade_screen_deg'] for r in rs if 'blade_screen_deg' in r]
        if ang:
            s['blade_screen_deg'] = [ang[0], ang[-1]]
        bv = [r['blade_view'] for r in rs if 'blade_view' in r]
        if bv:
            s['blade_view'] = {'start': bv[0], 'end': bv[-1]}
        cams = [r['cam'] for r in rs]
        s['camera_move_cm'] = ms.r1(max(ms.length(ms.sub(c, cams[0])) for c in cams))
        rots = [r['cam_rot'] for r in rs]
        s['camera_turn_deg'] = {k: [min(x[i] for x in rots), max(x[i] for x in rots)] for i, k in enumerate(('yaw', 'pitch', 'roll'))}
        out.append(s)
    return out


def main():
    root, weapon, out = sys.argv[1], sys.argv[2], sys.argv[3]
    body_rel = arg('--body', 'Characters/Player/Meshes/SK_DC_PC_Male_Body.psk')
    attach = arg('--attach', 'weapon_r')
    hz = float(arg('--hz', '30'))
    body = ms.read_psk(os.path.join(root, body_rel))
    score, conv, rest = ms.pick_convention(body)
    bones = body['bones']
    names = [b['name'] for b in bones]
    ix = {n: i for i, n in enumerate(names)}
    fwd, right, axes_src = ms.body_axes(rest, names, bones)
    fwd = ms.unit((fwd[0], fwd[1], 0.0))
    right = ms.unit((right[0], right[1], 0.0))
    ground = min(p[2] for p in body['points'])
    rest_cam = rest[ix['camera']]
    wdir = os.path.join(root, 'Item', 'Weapon', weapon)
    wm = weapon_mesh(root, weapon)
    ctx = {'bones': bones, 'conv': conv, 'clips': ms.Clips(root, wdir), 'ix': ix, 'attach': attach}
    report = {'weapon': weapon, 'body': body_rel, 'attach': attach, 'hz': hz, 'axes': axes_src,
              'camera': {'bone': 'camera', 'height_cm': ms.r1(rest_cam[0][2] - ground), 'h_fov': H_FOV,
                         'aspect': '16:9', 'v_fov': ms.r1(2 * math.degrees(math.atan(TAN_Y)))},
              'weapon_mesh': {k: v for k, v in (wm or {}).items() if k != 'mesh'}, 'montages': []}
    for path in sorted(glob.glob(os.path.join(wdir, '**', 'AM_*.json'), recursive=True)):
        m = ms.montage_info(path)
        if not m or not m['segments']:
            continue
        wins, ph = phases(m)
        rows, err = sample(ctx, m, (rest_cam[1], fwd, right), wm['tip'] if wm else None, hz)
        report['montages'].append({
            'name': m['name'], 'file': os.path.relpath(path, root), 'length': m['length'],
            'slot': m['tracks'][0]['slot'] if m['tracks'] else None,
            'segments': [{k: s[k] for k in ('anim', 'start', 'from', 'to', 'rate')} for s in m['segments']],
            'sections': m['sections'], 'blend_in': m['blend_in'], 'blend_out': m['blend_out'],
            'hit_windows': wins, 'marks': marks(m), 'phases': summarize(rows, ph), 'error': err, 'samples': rows})
    odir = os.path.join(out, 'Player', weapon)
    os.makedirs(odir, exist_ok=True)
    with open(os.path.join(odir, 'fp_study.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=1)
    with open(os.path.join(odir, 'fp_study.md'), 'w', encoding='utf-8') as f:
        f.write(markdown(report))
    print('%s: %d montages -> %s' % (weapon, len(report['montages']), odir))


def xy(p):
    return '(%+.2f, %+.2f)' % tuple(p) if p else '-'


def markdown(r):
    c = r['camera']
    L = ['# %s, first-person view (reference study)' % r['weapon'], '',
         'Reference only: measurements of the original to author our own motion against. Never import or convert '
         'these curves.', '',
         'Camera: bone `%s`, %s cm above the feet, horizontal FOV %s (vertical %s at %s). Weapon attached at `%s`; '
         'blade tip = farthest point of `%s` (%s cm from the grip). Screen x, y from -1 to 1 (left/bottom to '
         'right/top); "off right" = outside the frame on that side.' % (
             c['bone'], c['height_cm'], c['h_fov'], c['v_fov'], c['aspect'], r['attach'],
             r['weapon_mesh'].get('path'), r['weapon_mesh'].get('length_cm')), '']
    for m in r['montages']:
        L += ['## %s: %.2f s (slot %s)' % (m['name'], m['length'] or 0, m['slot']), '']
        if m['error']:
            L += ['Not sampled: %s.' % m['error'], '']
        if m['sections'] and len(m['sections']) > 1:
            L.append('Sections: ' + ', '.join('%s @%.2f -> %s' % s for s in m['sections']) + '.')
        mk = [x for x in m['marks'] if not x['tag'].startswith('Event.Attack.Collision.On')]
        if mk:
            L.append('Marks: ' + '; '.join('%.3f %s%s' % (x['time'], x['tag'], ' (%.3f s)' % x['duration'] if x['duration'] else '')
                                          for x in mk) + '.')
        for w in m['hit_windows']:
            L.append('Hit window %.3f-%.3f s (%d ms), %s.' % (w['open'], w['close'], round((w['close'] - w['open']) * 1000), w['tag']))
        L += ['', '| phase | s | right hand | left hand | blade tip | blade on screen (deg, 0 = right, 90 = up) | blade in view (yaw/pitch) | camera moves | camera turns (yaw, pitch, roll ranges) |',
              '|---|---|---|---|---|---|---|---|---|']
        for s in m['phases']:
            def cell(k):
                v = s.get(k)
                if not v:
                    return '-'
                return '%s -> %s %s -> %s, seen %d%%, %s-%s cm' % (v['start'], v['end'], xy(v['start_xy']), xy(v['end_xy']),
                                                               v['visible'] * 100, ms.r1(v['depth'][0], 0), ms.r1(v['depth'][1], 0))
            bv = s.get('blade_view')
            ct = s.get('camera_turn_deg') or {}
            L.append('| %s | %.2f-%.2f | %s | %s | %s | %s | %s | %s cm | %s |' % (
                s['phase'], s['from'], s['to'], cell('hand_r'), cell('hand_l'), cell('tip'),
                '%s -> %s' % tuple(s['blade_screen_deg']) if s.get('blade_screen_deg') else '-',
                '%s/%s -> %s/%s' % (bv['start']['yaw'], bv['start']['pitch'], bv['end']['yaw'], bv['end']['pitch']) if bv else '-',
                s['camera_move_cm'], ', '.join('%s..%s' % tuple(ct[k]) for k in ('yaw', 'pitch', 'roll')) if ct else '-'))
        L.append('')
    return '\n'.join(L) + '\n'


if __name__ == '__main__':
    main()
