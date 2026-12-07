"""The reference player's body and weapon posed at chosen moments of its weapon montages, written as OBJ in the body
frame, for a side-by-side check of our body's sword motion (render with render_tp_poses_blender.py).

usage: python player_tp_pose_obj.py <export Content/DungeonCrawler root> <weapon folder name> <out dir> [scenes.json [subfolder]]
       scenes.json, if given, lists the moments instead: [{"scene": name, "montage": AM_..., "t": seconds}, ...]
       (a frame-by-frame sequence matching one of our review videos), written to tp_poses/<subfolder or "sequence">.

Body frame (the same as player_tp_study.py): metres; x to the body's right, y up, z ahead; origin on the ground under the
pelvis at the montage's first frame. The moments are the phase marks our table uses (BodySwordMotion): strikes at phases
0.667, 1.25, 1.75, 2 and 3 (wind-up, active, recovery on the reference's own marks), the guard held, the ready stance, and
reactions at a share of their length. Output: <out dir>/Player/<weapon>/tp_poses/<scene>_{body,head,weapon}.obj and
scenes.json. Reference only: never import these into the project; they are rendered for review and stay on D:.
"""
import glob
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_overlay as mo  # noqa: E402
import mob_study as ms  # noqa: E402
import player_fp_study as fp  # noqa: E402
import player_tp_study as tp  # noqa: E402

STRIKES = (('cut1', 'AM_ArmingSword_Stand_Attack_01', 0.8375), ('cut2', 'AM_ArmingSword_Stand_Attack_02', 0.9333),
           ('thrust', 'AM_ArmingSword_Stand_Attack_03', None), ('riposte', 'AM_ArmingSword_Guard_Attack_01', 0.94))
PHASES = (0.667, 1.25, 1.75, 2.0, 3.0)
REACTIONS = (('block_mid', 'AM_ArmingSword_Block_Mid', 0.35), ('block_heavy', 'AM_ArmingSword_Block_Heavy', 0.35),
             ('deflected', 'AM_ArmingSword_Deflected', 0.2))
THRUST_RECOVERY = 0.913   # our thrust's recovery (s) after the active window, as in tpkeys / the table


def phase_time(phase, a, b, rec_end, length):
    spans = ((0.0, a), (a, b), (b, rec_end), (rec_end, length))
    i = min(3, int(phase))
    x, y = spans[i]
    return x + (y - x) * (phase - i)


def main():
    root, weapon, out = sys.argv[1], sys.argv[2], sys.argv[3]
    body_rel = 'Characters/Player/Meshes/SK_DC_PC_Male_Body.psk'
    head_rel = 'Characters/Player/Meshes/SK_DC_PC_Male_Head.psk'
    body = ms.read_psk(os.path.join(root, body_rel))
    body_faces = mo.read_faces(os.path.join(root, body_rel))
    _, conv, rest = ms.pick_convention(body)
    bones = body['bones']
    names = [b['name'] for b in bones]
    ix = {n: i for i, n in enumerate(names)}
    fwd, right, _ = ms.body_axes(rest, names, bones)
    fwd = ms.unit((fwd[0], fwd[1], 0.0))
    right = ms.unit((right[0], right[1], 0.0))
    ground = min(p[2] for p in body['points'])
    bind = ms.world_pose(bones, [(b['t'], b['q']) for b in bones], conv)

    head = ms.read_psk(os.path.join(root, head_rel))
    head_faces = mo.read_faces(os.path.join(root, head_rel))
    head_bind = ms.world_pose(head['bones'], [(b['t'], b['q']) for b in head['bones']], conv)
    head_map = [ix.get(b['name'], 0) for b in head['bones']]

    wm = fp.weapon_mesh(root, weapon)
    wpath = os.path.join(root, wm['path'])
    weapon_faces = mo.read_faces(wpath)
    wdir = os.path.join(root, 'Item', 'Weapon', weapon)
    ctx = {'bones': bones, 'conv': conv, 'clips': ms.Clips(root, wdir), 'ix': ix, 'attach': 'weapon_r', 'fwd': fwd}
    montages = {}
    for path in glob.glob(os.path.join(wdir, '**', 'AM_*.json'), recursive=True):
        m = ms.montage_info(path)
        if m:
            montages[m['name']] = m

    scenes = [('ready', 'AM_ArmingSword_Stand_Attack_01', 0.0), ('guard', 'AM_ArmingSword_Guard', 1.2)]
    for label, name, rec_end in STRIKES:
        m = montages[name]
        w = ms.hit_windows(m)
        a, b = w[0]['open'], w[-1]['close']
        rec = rec_end if rec_end is not None else b + THRUST_RECOVERY
        for p in PHASES:
            scenes.append(('%s_p%s' % (label, ('%g' % p).replace('.', '_')), name, phase_time(p, a, b, rec, m['length'])))
    for label, name, share in REACTIONS:
        scenes.append(('%s_s%s' % (label, ('%g' % share).replace('.', '_')), name, share * montages[name]['length']))

    odir = os.path.join(out, 'Player', weapon, 'tp_poses')
    if len(sys.argv) > 4:
        scenes = [(s['scene'], s['montage'], s['t']) for s in json.load(open(sys.argv[4], encoding='utf-8'))]
        odir = os.path.join(odir, sys.argv[5] if len(sys.argv) > 5 else 'sequence')
    os.makedirs(odir, exist_ok=True)
    manifest = []
    for label, name, t in scenes:
        m = montages[name]
        pose0, err = ms.pose_at(ctx, m, 0.0)
        pose, err = ms.pose_at(ctx, m, t)
        if pose is None:
            print('%s: %s' % (label, err))
            continue
        frame0 = tp.Frame((pose0[ix['pelvis']][0][0], pose0[ix['pelvis']][0][1], ground), fwd, right)

        def put(points):
            return [[c / 100.0 for c in frame0.local(p)] for p in points]

        write(os.path.join(odir, label + '_body.obj'), put(mo.skin(body, bind, pose)), body_faces)
        write(os.path.join(odir, label + '_head.obj'), put(mo.skin(head, head_bind, [pose[k] for k in head_map])), head_faces)
        wt, wq = pose[ix['weapon_r']]
        write(os.path.join(odir, label + '_weapon.obj'), put([ms.add(wt, ms.qrot(wq, p)) for p in wm['mesh']['points']]), weapon_faces)
        manifest.append({'scene': label, 'montage': name, 't': round(t, 4)})
        if len(sys.argv) <= 4:
            print('%s: %s at %.3f s' % (label, name, t))
    with open(os.path.join(odir, 'scenes.json'), 'w', encoding='utf-8') as f:
        json.dump(manifest, f, indent=1)


def write(path, verts, faces):
    """Body-frame metres (x right, y up, z ahead) to Blender axes (x right, y ahead, z up). The body frame is itself a mirror
    of the export space, so the two mirrors cancel and the export's winding stands."""
    with open(path, 'w') as f:
        for x, y, z in verts:
            f.write('v %.4f %.4f %.4f\n' % (x, z, y))
        for t in faces:
            f.write('f %s\n' % ' '.join(str(i + 1) for i in t))


if __name__ == '__main__':
    main()
