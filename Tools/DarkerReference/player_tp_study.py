"""Seen from outside: the reference player's weapon montages measured in the body's own frame, frame by frame: where
the grip, the blade tip, both hands, the right elbow and shoulder, the head and the feet are, how far the chest and
the pelvis turn and lean, and how far the root moves.

usage: python player_tp_study.py <export Content/DungeonCrawler root> <weapon folder name> <out dir>
       [--body Characters/Player/Meshes/SK_DC_PC_Male_Body.psk] [--attach weapon_r] [--hz 30] [--kind melee|bow|crossbow]

--kind bow / crossbow (default melee: output unchanged) adds the weapon skeleton's points (bow: limb_a, limb_b, nock,
arrow_tail, arrow_tip; crossbow: stock_end, front, prod_l, prod_r, string, trigger, bolt; see player_bones.py), animated
by the weapon-side AM_WP_*/AS_WP_* clip, and cuts the phases at the montage sections and fire/reload events. Use
--attach weapon_l for bows and crossbows (decoded EquipmentSocket).

Body frame: origin on the ground under the pelvis at the montage's first frame; x to the body's right, y up, z ahead
(the rest pose's feet and shoulders give the axes; the root does not turn in these montages, checked per frame).
Positions are centimetres. "eye" is the camera bone (the first-person eye), so points can also be read relative to it.
Blade yaw is + to the body's right, pitch + up; 0/0 points straight ahead. Chest and pelvis turn: yaw + to the right.

Output: <out dir>/Player/<weapon>/tp_study.json and tp_study.md. Reference only: never import or convert these curves
into our assets; they are measurements to author our own motion against.
"""
import glob
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402
import player_fp_study as fp  # noqa: E402

POINTS = (('grip', None), ('tip', None), ('hand_r', 'hand_r'), ('hand_l', 'hand_l'), ('elbow_r', 'lowerarm_r'),
          ('elbow_l', 'lowerarm_l'), ('shoulder_r', 'upperarm_r'), ('shoulder_l', 'upperarm_l'), ('head', 'head'),
          ('eye', 'camera'), ('pelvis', 'pelvis'), ('foot_l', 'foot_l'), ('foot_r', 'foot_r'))


class Frame:
    def __init__(self, origin, fwd, right):
        self.o, self.f, self.r, self.u = origin, fwd, right, (0.0, 0.0, 1.0)

    def local(self, p):
        v = ms.sub(p, self.o)
        return [ms.r1(ms.dot(v, self.r)), ms.r1(ms.dot(v, self.u)), ms.r1(ms.dot(v, self.f))]

    def direction(self, d):
        x, y, z = ms.dot(d, self.r), ms.dot(d, self.u), ms.dot(d, self.f)
        return x, y, z


def facing(pose, ix, rest, bone, frame, fwd):
    """Yaw (+ right) and pitch (+ up) of a bone's rest-forward direction after the pose turned it."""
    d = ms.qmul(pose[ix[bone]][1], ms.qconj(rest[ix[bone]][1]))
    x, y, z = frame.direction(ms.qrot(d, fwd))
    return [ms.r1(math.degrees(math.atan2(x, z))), ms.r1(math.degrees(math.atan2(y, math.hypot(x, z))))]


def sample(ctx, m, frame0, rest, tip, hz, extra=None):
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
        wt, wq = pose[ix[ctx['attach']]]
        tipw = ms.add(wt, ms.qrot(wq, tip)) if tip else None
        row = {'t': round(t, 4)}
        for name, bone in POINTS:
            p = wt if name == 'grip' else tipw if name == 'tip' else pose[ix[bone]][0]
            if p is not None:
                row[name] = frame0.local(p)
        if tipw:
            x, y, z = frame0.direction(ms.sub(tipw, wt))
            row['blade'] = [ms.r1(math.degrees(math.atan2(x, z))), ms.r1(math.degrees(math.atan2(y, math.hypot(x, z))))]
        row['chest'] = facing(pose, ix, rest, 'spine_03', frame0, ctx['fwd'])
        row['pelvis_turn'] = facing(pose, ix, rest, 'pelvis', frame0, ctx['fwd'])
        row['spine1_turn'] = facing(pose, ix, rest, 'spine_01', frame0, ctx['fwd'])
        row['head_turn'] = facing(pose, ix, rest, 'head', frame0, ctx['fwd'])
        row['root'] = frame0.local(pose[0][0])
        if extra:
            row.update(extra(pose, t))
        rows.append(row)
    return rows, err


KEYS = ('grip', 'tip', 'hand_l', 'elbow_r', 'head', 'eye', 'pelvis', 'foot_l', 'foot_r', 'blade', 'chest', 'pelvis_turn',
        'spine1_turn', 'head_turn')


RANGED_KEYS = ('limb_a', 'limb_b', 'nock', 'arrow_tail', 'arrow_tip', 'stock_end', 'front', 'prod_l', 'prod_r', 'string',
               'trigger', 'bolt', 'hand_r', 'elbow_l')


def ranged_phases(m):
    """Phases of a bow / crossbow montage: cut at the section starts and at fire / reload events."""
    length = m['length'] or 0.0
    cuts = {0.0: 'start'}
    for name, t, _ in m['sections']:
        cuts[round(t, 4)] = name
    for x in fp.marks(m):
        if x['tag'] in ('Event.Attack.FireProjectile', 'Event.Special.Reload'):
            cuts[round(x['time'], 4)] = x['tag'].split('.')[-1]
    times = sorted(t for t in cuts if t < length - 1e-3)
    return [(cuts[a], a, b) for a, b in zip(times, times[1:] + [length])]


def key_rows(rows, ph, keys=None):
    """The rows at each phase boundary and in the middle of the active phase."""
    out = []
    marks = []
    for name, a, b in ph:
        marks.append(('%s start' % name, a))
        if name == 'active':
            marks.append(('active middle', (a + b) / 2))
    marks.append(('end', ph[-1][2]))
    for label, t in marks:
        r = min(rows, key=lambda x: abs(x['t'] - t))
        out.append({'mark': label, 't': r['t'], **{k: r[k] for k in (keys or KEYS) if k in r}})
    return out


def extremes(rows, a, b):
    rs = [r for r in rows if a - 1e-6 <= r['t'] <= b + 1e-6 and 'tip' in r]
    if not rs:
        return None
    hi = max(rs, key=lambda r: r['tip'][1])
    lo = min(rs, key=lambda r: r['tip'][1])
    far = max(rs, key=lambda r: r['tip'][2])
    turn = [min(r['chest'][0] for r in rs), max(r['chest'][0] for r in rs)]
    lean = [min(r['chest'][1] for r in rs), max(r['chest'][1] for r in rs)]
    root = [r['root'] for r in rs]
    return {'tip_highest': {'t': hi['t'], 'tip': hi['tip'], 'grip': hi['grip']},
            'tip_lowest': {'t': lo['t'], 'tip': lo['tip'], 'grip': lo['grip']},
            'tip_farthest': {'t': far['t'], 'tip': far['tip'], 'grip': far['grip']},
            'chest_yaw': turn, 'chest_pitch': lean,
            'root_move_cm': ms.r1(max(ms.length(ms.sub(p, root[0])) for p in root))}


def main():
    root, weapon, out = sys.argv[1], sys.argv[2], sys.argv[3]
    body_rel = fp.arg('--body', 'Characters/Player/Meshes/SK_DC_PC_Male_Body.psk')
    attach = fp.arg('--attach', 'weapon_r')
    hz = float(fp.arg('--hz', '30'))
    body = ms.read_psk(os.path.join(root, body_rel))
    _, conv, rest = ms.pick_convention(body)
    bones = body['bones']
    names = [b['name'] for b in bones]
    ix = {n: i for i, n in enumerate(names)}
    fwd, right, axes_src = ms.body_axes(rest, names, bones)
    fwd = ms.unit((fwd[0], fwd[1], 0.0))
    right = ms.unit((right[0], right[1], 0.0))
    ground = min(p[2] for p in body['points'])
    wdir = os.path.join(root, 'Item', 'Weapon', weapon)
    wm = fp.weapon_mesh(root, weapon)
    kind = fp.arg('--kind', 'melee')
    ctx = {'bones': bones, 'conv': conv, 'clips': ms.Clips(root, wdir), 'ix': ix, 'attach': attach, 'fwd': fwd}
    setup = None
    if kind != 'melee':
        import player_bones as pb  # noqa: E402  (weapon skeleton points; not needed for melee weapons)
        setup = pb.Setup(root, weapon, attach, body_rel, kind)
        ctx = setup.ctx
    rest_frame = Frame((rest[ix['pelvis']][0][0], rest[ix['pelvis']][0][1], ground), fwd, right)
    report = {'weapon': weapon, 'body': body_rel, 'attach': attach, 'hz': hz, 'axes': axes_src,
              **({'kind': kind} if kind != 'melee' else {}),
              'rest': {name: rest_frame.local(rest[ix[bone]][0]) for name, bone in POINTS if bone},
              'weapon_mesh': {k: v for k, v in (wm or {}).items() if k != 'mesh'}, 'montages': []}
    for path in sorted(glob.glob(os.path.join(wdir, '**', 'AM_*.json'), recursive=True)):
        if setup and '_WP_' in os.path.basename(path).upper():
            continue  # weapon-side montage: evaluated together with its body montage
        m = ms.montage_info(path)
        if not m or not m['segments']:
            continue
        pose0, err = ms.pose_at(ctx, m, 0.0)
        if pose0 is None:
            report['montages'].append({'name': m['name'], 'error': err})
            continue
        frame0 = Frame((pose0[ix['pelvis']][0][0], pose0[ix['pelvis']][0][1], ground), fwd, right)
        wins, ph = fp.phases(m)
        extra = None
        if setup:
            ph = ranged_phases(m) or ph
            wp_name = setup.wp_counterpart(m['name'])
            mw = setup.clip_info(wp_name) if wp_name else None
            frame_r = pb.Frame(frame0.o, fwd, right)

            def extra(pose, t, mw=mw, frame_r=frame_r):
                wpose = setup.wbind
                if mw is not None:
                    wp, _ = ms.pose_at(setup.wctx, mw, t)
                    wpose = wp or wpose
                pts = setup.weapon_points(pose, wpose, frame_r)
                return {k: [ms.r1(c) for c in v] for k, v in pts.items() if k not in ('grip', 'tip', 'blade_dir')}
        rows, err = sample(ctx, m, frame0, rest, None if setup else (wm['tip'] if wm else None), hz, extra)
        entry = {'name': m['name'], 'file': os.path.relpath(path, root), 'length': m['length'],
                 'segments': [{k: s[k] for k in ('anim', 'start', 'from', 'to', 'rate')} for s in m['segments']],
                 'sections': m['sections'], 'blend_in': m['blend_in'], 'blend_out': m['blend_out'],
                 'hit_windows': wins, 'marks': fp.marks(m), 'phases': [list(p) for p in ph],
                 'keys': key_rows(rows, ph, KEYS + RANGED_KEYS if setup else None) if rows else [], 'error': err,
                 'samples': rows}
        if setup:
            entry['weapon_clip'] = wp_name
        if wins:
            entry['active'] = extremes(rows, wins[0]['open'], wins[-1]['close'])
        entry['whole'] = extremes(rows, 0.0, m['length'] or 0.0)
        report['montages'].append(entry)
    odir = os.path.join(out, 'Player', weapon)
    os.makedirs(odir, exist_ok=True)
    with open(os.path.join(odir, 'tp_study.json'), 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=1)
    with open(os.path.join(odir, 'tp_study.md'), 'w', encoding='utf-8') as f:
        f.write(markdown(report))
    print('%s: %d montages -> %s' % (weapon, len(report['montages']), odir))


def v3(p):
    return '(%s)' % ', '.join('%g' % c for c in p) if p else '-'


def markdown(r):
    lines = ['# %s seen from outside (reference study)' % r['weapon'], '',
             'Reference only: measurements of the original in the body frame (cm; x right, y up, z ahead; origin on the '
             'ground under the pelvis at the montage start). Not game content.', '',
             'Rest pose: ' + ', '.join('%s %s' % (k, v3(v)) for k, v in r['rest'].items()), '',
             'Weapon mesh: %s, grip to tip %s cm.' % (r['weapon_mesh'].get('path'), r['weapon_mesh'].get('length_cm')), '']
    for m in r['montages']:
        lines.append('## %s (%.2f s)' % (m['name'], m.get('length') or 0.0))
        if m.get('error'):
            lines.append('Error: %s' % m['error'])
        if not m.get('keys'):
            lines.append('')
            continue
        lines.append('Phases: ' + ', '.join('%s %.2f-%.2f' % (n, a, b) for n, a, b in m['phases']))
        lines.append('')
        lines.append('| mark | t | grip | tip | blade yaw/pitch | left hand | chest yaw/pitch | pelvis yaw | head | feet l / r |')
        lines.append('|---|---|---|---|---|---|---|---|---|---|')
        for k in m['keys']:
            lines.append('| %s | %.2f | %s | %s | %s | %s | %s | %s | %s | %s / %s |' % (
                k['mark'], k['t'], v3(k.get('grip')), v3(k.get('tip')), v3(k.get('blade')), v3(k.get('hand_l')),
                v3(k.get('chest')), (k.get('pelvis_turn') or ['-'])[0], v3(k.get('head')), v3(k.get('foot_l')), v3(k.get('foot_r'))))
        if r.get('kind'):
            wk = [k for k in RANGED_KEYS if any(k in x for x in m['keys'])]
            lines.append('')
            lines.append('Weapon points (weapon clip: %s):' % m.get('weapon_clip'))
            lines.append('')
            lines.append('| mark | t | ' + ' | '.join(wk) + ' |')
            lines.append('|---|---|' + '---|' * len(wk))
            for k in m['keys']:
                lines.append('| %s | %.2f | %s |' % (k['mark'], k['t'], ' | '.join(v3(k.get(c)) for c in wk)))
        for label in ('active', 'whole'):
            e = m.get(label)
            if e:
                lines.append('')
                lines.append('%s: tip highest %s at %.2f (grip %s), lowest %s at %.2f, farthest ahead %s at %.2f; chest yaw %s, pitch %s; '
                             'root moves %s cm.' % (label, v3(e['tip_highest']['tip']), e['tip_highest']['t'], v3(e['tip_highest']['grip']),
                                                    v3(e['tip_lowest']['tip']), e['tip_lowest']['t'], v3(e['tip_farthest']['tip']),
                                                    e['tip_farthest']['t'], v3(e['chest_yaw']), v3(e['chest_pitch']), e['root_move_cm']))
        lines.append('')
    return '\n'.join(lines) + '\n'


if __name__ == '__main__':
    main()
