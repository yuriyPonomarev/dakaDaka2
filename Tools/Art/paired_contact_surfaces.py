"""Read PairedBodyReview contact-surfaces exports without opening the scene.

blender -b --factory-startup --python-exit-code 1 -P Tools/Art/paired_contact_surfaces.py -- <contact-surfaces> --output <csv>
CSV coordinates and distances are millimetres in the export's metric weapon frame.
Distances are unsigned samples from finger mesh vertices; they do not prove penetration or whole-mesh contact.
Centreline rows measure distance to the string axis. Mesh rows include the drawn surfaces of the bow's string segments.
"""

import argparse
import csv
import math
import struct
import sys
from collections import defaultdict
from pathlib import Path
from typing import NamedTuple

from mathutils import Vector
from mathutils.bvhtree import BVHTree


DIGITS = ("thumb", "index", "middle", "ring", "little")
VERTEX = struct.Struct("<3f")
INTEGER = struct.Struct("<i")
POINT_FIELDS = [f"{point}_{axis}_mm" for point in ("skin", "weapon") for axis in "xyz"]
CONTACT_FIELDS = ["skin_renderer", "skin_vertex", "weapon_part", "primitive", *POINT_FIELDS, "gap_mm"]
FIELDS = [
    "sample", "weapon", "phase", "frame", "hand", "finger", "geometry", "third_vertices",
    "first_vertices", "matched_vertices", "max_finger_vertex_delta_mm", "status",
    *(f"{view}_{field}" for view in ("third", "first") for field in CONTACT_FIELDS),
    "skin_point_delta_mm", "weapon_point_delta_mm", "gap_delta_mm",
]


class Contact(NamedTuple):
    gap: float
    skin_id: tuple
    weapon_id: tuple
    skin_point: Vector
    weapon_point: Vector


def read_surface(path):
    blob = path.read_bytes()
    offset = 0

    def unpack(record):
        nonlocal offset
        if offset + record.size > len(blob):
            raise ValueError(f"{path}: truncated record at byte {offset}")
        values = record.unpack_from(blob, offset)
        offset += record.size
        return values

    def integer():
        return unpack(INTEGER)[0]

    def count(record):
        value = integer()
        if value < 0 or value * record.size > len(blob) - offset:
            raise ValueError(f"{path}: invalid count {value} at byte {offset - 4}")
        return value

    def point():
        coords = unpack(VERTEX)
        if not all(map(math.isfinite, coords)):
            raise ValueError(f"{path}: non-finite vertex at byte {offset - VERTEX.size}")
        return Vector(coords)

    if integer() != 1:
        raise ValueError(f"{path}: expected contact-surface format version 1")
    fingers = defaultdict(dict)
    vertices, triangles, triangle_ids, segments = [], [], [], []
    while True:
        if offset == len(blob):
            raise ValueError(f"{path}: missing end marker")
        tag = blob[offset]
        offset += 1
        if tag == 0:
            if offset != len(blob):
                raise ValueError(f"{path}: trailing data after end marker")
            break
        part = integer()
        if 1 <= tag <= 10:
            key = (part, integer())
            if key in fingers[tag]:
                raise ValueError(f"{path}: duplicate finger vertex {key}")
            fingers[tag][key] = point()
        elif tag in (11, 12):
            points = [point() for _ in range(count(VERTEX))]
            if tag == 12:
                for i, (start, end) in enumerate(zip(points, points[1:])):
                    delta = end - start
                    if delta.length_squared > 0.0:
                        segments.append(((part, i), start, delta, delta.length_squared))
                continue
            indices = [integer() for _ in range(count(INTEGER))]
            if len(indices) % 3 or any(i < 0 or i >= len(points) for i in indices):
                raise ValueError(f"{path}: invalid triangle indices for part {part}")
            base = len(vertices)
            vertices.extend(points)
            for i in range(0, len(indices), 3):
                a, b, c = indices[i:i + 3]
                if (points[b] - points[a]).cross(points[c] - points[a]).length_squared <= 1e-24:
                    continue
                triangles.append((base + a, base + b, base + c))
                triangle_ids.append((part, i // 3))
        else:
            raise ValueError(f"{path}: unknown surface record tag {tag}")
    tree = BVHTree.FromPolygons(vertices, triangles, all_triangles=True) if triangles else None
    return fingers, tree, triangle_ids, segments


def nearest(finger, tree, triangle_ids, segments, geometry):
    best = None
    for key, skin in sorted(finger.items()):
        if geometry == "mesh" and tree is not None:
            weapon, _, triangle, _ = tree.find_nearest(skin)
            if triangle is not None:
                hit = Contact(math.dist(skin, weapon), key, triangle_ids[triangle], skin, weapon)
                if best is None or hit.gap < best.gap:
                    best = hit
        elif geometry == "centreline":
            for segment_id, start, delta, length_sq in segments:
                fraction = max(0.0, min(1.0, (skin - start).dot(delta) / length_sq))
                weapon = start + delta * fraction
                hit = Contact(math.dist(skin, weapon), key, segment_id, skin, weapon)
                if best is None or hit.gap < best.gap:
                    best = hit
    return best


def add_contact(row, view, contact):
    if contact is not None:
        values = [*contact.skin_id, *contact.weapon_id,
                  *(axis * 1000.0 for axis in (*contact.skin_point, *contact.weapon_point)), contact.gap * 1000.0]
        row.update({f"{view}_{name}": value for name, value in zip(CONTACT_FIELDS, values)})


def analyse_pair(stem, paths):
    label, frame = stem.rsplit("-", 1)
    weapon, _, phase = label.partition("-")
    third, tree_third, ids_third, lines_third = read_surface(paths["third"])
    first, tree_first, ids_first, lines_first = read_surface(paths["first"])
    for tag in range(1, 11):
        a, b = third[tag], first[tag]
        common = a.keys() & b.keys()
        maximum = max((math.dist(a[key], b[key]) * 1000.0 for key in common), default=None)
        for geometry in ("mesh", "centreline") if lines_third or lines_first else ("mesh",):
            view_third = nearest(a, tree_third, ids_third, lines_third, geometry)
            view_first = nearest(b, tree_first, ids_first, lines_first, geometry)
            row = dict(sample=stem, weapon=weapon, phase=phase, frame=int(frame), hand="left" if tag <= 5 else "right",
                       finger=DIGITS[(tag - 1) % 5], geometry=geometry, third_vertices=len(a), first_vertices=len(b),
                       matched_vertices=len(common), max_finger_vertex_delta_mm=maximum)
            add_contact(row, "third", view_third)
            add_contact(row, "first", view_first)
            if not a or not b:
                row["status"] = "missing-finger-vertices"
            elif view_third is None or view_first is None:
                row["status"] = "missing-weapon-geometry"
            elif len(common) != len(a) or len(common) != len(b):
                row["status"] = "vertex-set-mismatch"
            else:
                row["status"] = "paired"
            if view_third is not None and view_first is not None:
                row["skin_point_delta_mm"] = math.dist(view_third.skin_point, view_first.skin_point) * 1000.0
                row["weapon_point_delta_mm"] = math.dist(view_third.weapon_point, view_first.weapon_point) * 1000.0
                row["gap_delta_mm"] = (view_first.gap - view_third.gap) * 1000.0
            yield row


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("samples", type=Path, help="directory containing paired *-third.bin and *-first.bin files")
    parser.add_argument("--output", type=Path, required=True, help="destination CSV")
    args = parser.parse_args(argv)
    groups = defaultdict(dict)
    for path in sorted(args.samples.glob("*.bin")):
        stem, view = path.stem.rsplit("-", 1)
        if view not in ("third", "first"):
            raise ValueError(f"{path}: expected a '-third.bin' or '-first.bin' suffix")
        groups[stem][view] = path
    if not groups:
        raise ValueError(f"{args.samples}: no binary samples")
    incomplete = [stem for stem, paths in groups.items() if len(paths) != 2]
    if incomplete:
        raise ValueError("Missing a first/third file for " + ", ".join(incomplete))
    rows = [row for stem, paths in sorted(groups.items(), key=lambda item: int(item[0].rsplit("-", 1)[1]))
            for row in analyse_pair(stem, paths)]
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with args.output.open("w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, FIELDS)
        writer.writeheader()
        writer.writerows({key: f"{value:.6f}" if isinstance(value, float) else value for key, value in row.items()} for row in rows)

    def maximum(key):
        return max((abs(row[key]) for row in rows if row.get(key) is not None), default=float("nan"))

    print(f"{len(groups)} paired frames, {len(rows)} finger/geometry rows, "
          f"{sum(row['status'] != 'paired' for row in rows)} incomplete rows. CSV: {args.output}")
    print("Max first/third differences (mm): " + ", ".join(
        f"{label} {maximum(key):.4f}" for label, key in (
            ("matched finger vertex", "max_finger_vertex_delta_mm"), ("nearest skin point", "skin_point_delta_mm"),
            ("nearest weapon point", "weapon_point_delta_mm"), ("gap", "gap_delta_mm"))))
    lines = defaultdict(list)
    for row in rows:
        if row["geometry"] == "centreline":
            lines[(row["sample"], row["hand"])].append(row)
    if not lines:
        print("No exported centreline segments; centreline gaps are unavailable.")
    for (sample, hand), candidates in lines.items():
        gaps = []
        for view in ("third", "first"):
            field = f"{view}_gap_mm"
            best = min((row for row in candidates if field in row), key=lambda row: row[field], default=None)
            gaps.append(f"{view} {best['finger']} {best[field]:.3f} mm" if best else f"{view} unavailable")
        print(f"Centreline {sample} {hand}: {', '.join(gaps)}")


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])
