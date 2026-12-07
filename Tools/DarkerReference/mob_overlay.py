"""Write OBJ overlays for one studied mob, for a visual check of hitboxes and attack sweeps:
the skinned mesh, its damage hitboxes and the surface its weapon's collision sockets sweep while a
hit window is open. Render them with render_overlay_blender.py.

usage: python mob_overlay.py <export Content/DungeonCrawler root> <mob folder> <out dir>

Output: <out dir>/<mob>/overlay/*.obj and overlay.json. Coordinates are centimetres with the
export mirror undone (Y negated back), Z up. Reference only: never import these into the project.
"""
import glob
import json
import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # -I leaves the script's folder off the path
import mob_study as ms  # noqa: E402


def read_faces(path):
    b = open(path, 'rb').read()
    wedges, faces = [], []
    for cid, size, count, o in ms.chunks(b):
        if cid == 'VTXW0000':
            big = count > 65536
            for i in range(count):
                p = o + i * size
                wedges.append(struct.unpack_from('<i' if big else '<H', b, p)[0])
        elif cid == 'FACE0000':
            faces = [struct.unpack_from('<3H', b, o + i * size) for i in range(count)]
        elif cid == 'FACE3200':
            faces = [struct.unpack_from('<3i', b, o + i * size) for i in range(count)]
    return [tuple(wedges[w] for w in f) for f in faces]


def skin(mesh, bind, pose):
    acc = [[0.0, 0.0, 0.0, 0.0] for _ in mesh['points']]
    pts = mesh['points']
    for w, pi, bi in mesh['weights']:
        tb, qb = bind[bi]
        tp, qp = pose[bi]
        v = ms.add(tp, ms.qrot(qp, ms.qrot(ms.qconj(qb), ms.sub(pts[pi], tb))))
        a = acc[pi]
        a[0] += v[0] * w
        a[1] += v[1] * w
        a[2] += v[2] * w
        a[3] += w
    return [(a[0] / a[3], a[1] / a[3], a[2] / a[3]) if a[3] > 0 else pts[i] for i, a in enumerate(acc)]


def unmirror(p):
    return (p[0], -p[1], p[2])


def write_obj(path, verts, faces):
    with open(path, 'w') as f:
        for v in verts:
            v = unmirror(v)
            f.write('v %.3f %.3f %.3f\n' % v)
        for t in faces:  # the mirror flips handedness, so reverse winding
            f.write('f %s\n' % ' '.join(str(i + 1) for i in reversed(t)))


def box_mesh(center, q, half):
    verts, faces = [], []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                verts.append(ms.add(center, ms.qrot(q, (sx * half[0], sy * half[1], sz * half[2]))))
    for quad in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        faces.append(quad)
    return verts, faces


def main():
    root, mob_rel, out = sys.argv[1], sys.argv[2], sys.argv[3]
    mob = os.path.basename(mob_rel.rstrip('/\\'))
    study = ms.load_json(os.path.join(out, mob, 'study.json'))
    mesh_path = os.path.join(root, study['mesh'])
    mesh = ms.read_psk(mesh_path)
    faces = read_faces(mesh_path)
    bones = mesh['bones']
    conv = (study['convention']['conj_root'], study['convention']['conj_other'])
    bind = ms.world_pose(bones, [(b['t'], b['q']) for b in bones], conv)
    ix = {b['name']: i for i, b in enumerate(bones)}
    mob_dir = os.path.join(root, mob_rel)
    bp = os.path.join(root, study['blueprint_path']) if study.get('blueprint_path') else ms.pick_blueprint(mob_dir, mob)
    hitboxes = ms.hitbox_components(bp) if bp else []
    placement = (study.get('damage_hitboxes') or {}).get('placement', 'mirror_quat')
    socks = ms.collision_sockets([b['name'] for b in bones], ix, [mob_dir, os.path.dirname(mesh_path)])
    groups = ms.socket_groups(socks)
    ctx = {'bones': bones, 'conv': conv, 'clips': ms.Clips(root, mob_dir), 'groups': groups, 'ix': ix,
           'placement': placement}
    odir = os.path.join(out, mob, 'overlay')
    os.makedirs(odir, exist_ok=True)
    manifest = {'mob': mob, 'scenes': []}

    def write_scene(name, pose, sweep=None):
        files = {'mesh': name + '_mesh.obj', 'boxes': []}
        write_obj(os.path.join(odir, files['mesh']), skin(mesh, bind, pose) if pose is not bind else mesh['points'], faces)
        for k, hb in enumerate(hitboxes):
            if hb['bone'] not in ix:
                continue
            half = tuple(e * s for e, s in zip(hb['extent'], hb['scale']))
            c, q = ms.place(pose, ix[hb['bone']], hb['center'], hb['rot'], placement)
            v, f = box_mesh(c, q, half)
            fn = '%s_box%02d_%s.obj' % (name, k, hb['type'])
            write_obj(os.path.join(odir, fn), v, f)
            files['boxes'].append({'file': fn, 'type': hb['type']})
        if sweep:
            fn = name + '_sweep.obj'
            write_obj(os.path.join(odir, fn), sweep[0], sweep[1])
            files['sweep'] = fn
        manifest['scenes'].append(dict(files, name=name))

    write_scene('rest', bind)
    for m in study['montages']:
        if not m.get('used_by') or not m['hit_windows']:
            continue
        found = glob.glob(os.path.join(mob_dir, '**', m['name'] + '.json'), recursive=True)
        mi = ms.montage_info(found[0]) if found else None
        if not mi:
            continue
        for wi, w in enumerate(m['hit_windows']):
            sockets, _ = ms.sockets_for(w['tag'], groups)
            if not sockets:
                continue
            # one strip per socket part, ordered along it by the socket number
            order = sorted(sockets, key=lambda x: (x['part'], x['n'] if x['n'] is not None else 0))
            rows = []
            steps = max(2, int(round((w['close'] - w['open']) * 60)) + 1)
            for k in range(steps):
                t = w['open'] + (w['close'] - w['open']) * k / (steps - 1)
                pose, _ = ms.pose_at(ctx, mi, t)
                if pose is None:
                    break
                rows.append([ms.sock_pos(pose, x, ctx) for x in order])
            if len(rows) < 2:
                continue
            n = len(order)
            verts = [p for row in rows for p in row]
            quads = [(r * n + j, r * n + j + 1, (r + 1) * n + j + 1, (r + 1) * n + j)
                     for r in range(len(rows) - 1) for j in range(n - 1) if order[j]['part'] == order[j + 1]['part']]
            mid, _ = ms.pose_at(ctx, mi, 0.5 * (w['open'] + w['close']))
            write_scene('%s_w%d' % (m['name'], wi), mid, (verts, quads))
    with open(os.path.join(odir, 'overlay.json'), 'w') as f:
        json.dump(manifest, f, indent=1)
    print('scenes', [s['name'] for s in manifest['scenes']], '->', odir)


if __name__ == '__main__':
    main()
