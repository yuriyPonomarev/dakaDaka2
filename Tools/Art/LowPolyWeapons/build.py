"""Low-poly weapons: build every model (weapons.py), render review views in the shader's look, write the exchange files.

Run from the checkout root:
  blender -b --factory-startup --python-exit-code 9 --python Tools/Art/LowPolyWeapons/build.py [-- --only id,id]
Output: Logs/review/lowpoly-weapons-20261207/<id>.png (front, edge, three-quarter), lineup.png;
SourceArt/Original/LowPolyWeapons/<id>.json (Unity space, per-face colours, surface kind in alpha).
"""
import json
import math
import random
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import common as cm  # noqa: E402  (also puts LowPolyPlayers on the path for lpmesh)
import weapons as wp  # noqa: E402
import facet  # noqa: E402

REVIEW = cm.ROOT / "Logs/review/lowpoly-weapons-20261207"
OUT = cm.ROOT / "SourceArt/Original/LowPolyWeapons"
FORMAT = "dakadaka-lowpoly-weapon-1"
# facet size over facet.SIZE per weapon (about twice the gauntlets': a held weapon is about twice as far from the eye)
MOSAIC = {"two_handed_sword": 1.6, "warden_maul": 1.9, "kite_shield": 1.85}


def export(parts, wid, path):
    """Unity space (x, z, y), one vertex per face corner, the face normal, rgb + kind/10; preview parts are left out."""
    out = {"format": FORMAT, "weapon": wid, "parts": []}
    for m in parts:
        if "Preview" in m.name:
            continue
        v, n, t, c, a, g = [], [], [], [], [], []
        gr = getattr(m, "gr", {})
        count = 0
        for fi, f in enumerate(m.faces):
            ps = [m.verts[i] for i in f]
            nor = Vector((0, 0, 0))
            for k in range(1, len(ps) - 1):
                nor += (ps[k] - ps[0]).cross(ps[k + 1] - ps[0])
            nor = nor.normalized() if nor.length > 1e-12 else Vector((0, 0, 1))
            for i, p in zip(f, ps):
                q = gr.get(i, p)
                v += [round(p.x, 5), round(p.z, 5), round(p.y, 5)]
                g += [round(q.x, 5), round(q.z, 5), round(q.y, 5)]
                n += [round(nor.x, 4), round(nor.z, 4), round(nor.y, 4)]
                c += [round(x, 4) for x in m.cols[fi]]
                a.append(m.kinds[fi] / 10.0)
            for k in range(1, len(f) - 1):
                t += [count, count + k + 1, count + k]        # reversed: the axis swap flips handedness
            count += len(f)
        out["parts"].append({"name": m.name, "v": v, "n": n, "t": t, "c": c, "a": a, "g": g})
    path.write_text(json.dumps(out, separators=(",", ":")))


def bounds(obs):
    pts = [o.matrix_world @ v.co for o in obs for v in o.data.vertices]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def gauntlet_tile(scene, cam, piv):
    """The Warrior's right gauntlet (the look being matched), at the lineup's scale and light."""
    cm.clear_objects()
    d = json.loads((cm.ROOT / "SourceArt/Original/LowPolyPlayers/Warrior_parts.json").read_text())
    p = next(p for p in d["parts"] if p["name"] == "GauntletPlates")
    v, t, c, a = p["v"], p["t"], p["c"], p["a"]
    from lpmesh import Mesh
    m = Mesh("Gauntlet")
    m.gr = {}
    for k in range(0, len(t), 3):
        ids = [t[k], t[k + 2], t[k + 1]]
        if v[ids[0] * 3] < 0.2:          # the right hand only
            continue
        base = len(m.verts)
        for i in ids:
            m.v(Vector((v[i * 3], v[i * 3 + 2], v[i * 3 + 1])), {})
        m.faces.append((base, base + 1, base + 2))
        m.cols.append(tuple(c[ids[0] * 3:ids[0] * 3 + 3]))
        m.kinds.append(int(round(a[ids[0]] * 10)))
        m.tags.append(None)
    lo = Vector([min(q[i] for q in m.verts) for i in range(3)])
    hi = Vector([max(q[i] for q in m.verts) for i in range(3)])
    mid = (lo + hi) / 2
    for i, q in enumerate(m.verts):
        m.gr[i] = q.copy()                   # the grain stays at the rest position, as in the game
        m.verts[i] = q - mid + Vector((0, 0, 0.30))
    cm.to_object(m)
    f = REVIEW / "_line_gauntlet.png"
    w = int((hi - lo).x * 700 * 1.25) + 40
    cm.shot(scene, cam, piv, f, 200, Vector((0, 0, 0.52)), 1.52, (max(w, 300), int(1.52 * 700)), elev=8)
    return f


CLOSE = {"short_sword": (0.02, 0.30), "arming_sword": (0.0, 0.32), "rapier": (0.02, 0.36), "two_handed_sword": (0.06, 0.52),
         "warden_maul": (0.90, 0.36), "pitch_torch": (0.46, 0.30)}


def views(wid):
    if wid == "crossbow":
        return [("top", 90, 80, (1000, 820)), ("side", 90, 3, (1000, 420)), ("q", 130, 28, (1000, 820))]
    if wid == "kite_shield":
        return [("front", 180, 4, (560, 900)), ("edge", 90, 4, (300, 900)), ("back", 0, 4, (560, 900)), ("q", 150, 16, (560, 900))]
    return [("front", 0, 3, (420, 1100)), ("edge", 90, 3, (260, 1100)), ("q", 35, 14, (420, 1100))]


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = None
    if "--only" in argv:
        only = set(argv[argv.index("--only") + 1].split(","))
    cm.clear()
    REVIEW.mkdir(parents=True, exist_ok=True)
    OUT.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    cam, piv = cm.studio(scene, background=(0.115, 0.115, 0.125))
    scene.eevee.taa_render_samples = 32
    summary = {}
    lineup = []
    for wid, fn, length in wp.WEAPONS:
        if only and wid not in only:
            continue
        cm.clear_objects()
        parts = fn(random.Random(wid))
        for m in parts:
            if "Preview" not in m.name:
                facet.mosaic(m, random.Random(wid + m.name), scale=MOSAIC.get(wid, 1.4))     # the gauntlets' tilted facets
        obs = [cm.to_object(m) for m in parts]
        tris = sum(m.tri_count() for m in parts if "Preview" not in m.name)
        lo, hi = bounds([o for o in obs if "Preview" not in o.name])
        summary[wid] = {"tris": tris, "min": [round(x, 4) for x in lo], "max": [round(x, 4) for x in hi]}
        print("LPW", wid, json.dumps(summary[wid]), flush=True)
        export(parts, wid, OUT / ("%s.json" % wid))
        centre = (lo + hi) / 2
        ext = hi - lo
        files = []
        for name, az, el, size in views(wid):
            f = REVIEW / ("_%s_%s.png" % (wid, name))
            if wid == "crossbow":
                scale = max(ext.x, ext.y) * 1.1
            else:
                aspect = size[0] / size[1]
                scale = max(ext.z * 1.06, (max(ext.x, ext.y) * 1.25) / aspect) if aspect < 1 else max(ext.x, ext.y) * 1.1
                scale = ext.z * 1.06 if wid != "kite_shield" else ext.z * 1.08
            cm.shot(scene, cam, piv, f, az, centre, scale, size, elev=el)
            files.append(f)
        if wid in CLOSE:
            f = REVIEW / ("_%s_close.png" % wid)
            z, s = CLOSE[wid]
            cm.shot(scene, cam, piv, f, 30, Vector((0, 0, z)), s, (size[1] * 3 // 4, size[1]), elev=16)
            files.append(f)
        cm.sheet(files, REVIEW / ("%s.png" % wid))
        # the lineup: every weapon at one scale, front view
        if wid not in ("crossbow",):
            f = REVIEW / ("_line_%s.png" % wid)
            px_per_m = 700
            w = int(max(ext.x, 0.06) * px_per_m * 1.25) + 40
            tz = 0.52 if wid != "kite_shield" else lo.z + 0.76 - 0.04
            cm.shot(scene, cam, piv, f, 200 if wid == "kite_shield" else 20, Vector((centre.x, centre.y, tz)), 1.52, (w, int(1.52 * px_per_m)), elev=8)
            lineup.append(f)
    if lineup and not only:
        lineup.insert(0, gauntlet_tile(scene, cam, piv))
        cm.sheet(lineup, REVIEW / "lineup.png")
    (REVIEW / "summary.json").write_text(json.dumps(summary, indent=1))
    print("LPW done", flush=True)


main()
