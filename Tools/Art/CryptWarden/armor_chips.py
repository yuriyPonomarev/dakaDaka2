"""Cut small impact nicks into the Warden's existing plate edges."""

from pathlib import Path
import sys

import bpy
from mathutils import Vector


# These points are in the mesh's original reference-pose coordinates.
# Each entry gives the strike point, edge direction, and inward cut in meters.
HELMET_CHIPS = (
    ((-.2492, -.1400, 1.6794), (.63, -.70, .20), (.010, .006, .009), .019, .021),
    ((-.1509, -.2105, 1.7421), (.83, -.15, .45), (.002, .010, .003), .017, .026),
    ((.0354, -.1279, 1.7203), (.53, .74, -.44), (-.003, .004, .002), .016, .021),
)
SHOULDER_CHIPS = (
    ((-.4146, -.1477, 1.4432), (.12, -1, -.13), (.009, .001, .012), .030, .024),
    ((-.3667, -.2271, 1.4472), (.76, -.54, .28), (.004, .006, .009), .022, .018),
)
LAME_CHIPS = (
    ((-.3959, -.1731, 1.3577), (.23, -.87, -.16), (-.004, .002, .010), .024, .021),
)


def apply_armor_chips(objects):
    edges = {
        'Kettle helm | pinched crown and round rolled brim': HELMET_CHIPS,
        'Right pauldron | faceted cap and turned top flange': SHOULDER_CHIPS,
        'Right pauldron | chamfered lower lip': SHOULDER_CHIPS,
        'Right pauldron | single articulated lame': LAME_CHIPS,
    }
    edited = {}
    for obj in objects:
        if obj.name not in edges or obj.data.get('edge_chips'):
            continue
        mesh = obj.data
        cuts = [(Vector(point), Vector(tangent).normalized(), Vector(offset), width, reach)
                for point, tangent, offset, width, reach in edges[obj.name]]
        old_normals = [face.normal.copy() for face in mesh.polygons]
        moved = 0
        for vertex in mesh.vertices:
            shift = Vector()
            for point, tangent, offset, width, reach in cuts:
                relative = vertex.co - point
                along = relative.dot(tangent)
                across = (relative - along * tangent).length
                # The short, angular taper cuts the lip and its back wall together.
                weight = max(0, 1 - abs(along) / width) * max(0, 1 - across / reach)
                shift += offset * weight
            if shift.length >= .0003:
                vertex.co += shift
                moved += 1
        mesh.update()
        assert moved, f'Could not find the authored edge on {obj.name}'
        assert all(face.area > 1e-9 and face.normal.dot(normal) > 0
                   for face, normal in zip(mesh.polygons, old_normals)), obj.name
        mesh['edge_chips'] = 1
        edited[obj.name] = moved
    return edited


def main():
    path = Path(sys.argv[sys.argv.index('--') + 1]).resolve()
    bpy.ops.wm.open_mainfile(filepath=str(path), use_scripts=False)
    edited = apply_armor_chips(bpy.context.scene.objects)
    assert len(edited) == 4, edited
    print('EDGE_CHIPS', path.name, edited, flush=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


if __name__ == '__main__':
    main()

