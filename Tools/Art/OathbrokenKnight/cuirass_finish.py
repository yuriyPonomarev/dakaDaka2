"""UV0 and wear masks for the four articulated breastplate lames in the fitted pose."""
import numpy as np
from forged_metal import build_finish


def coat_front_plates(panels, strap_centres, folder):
    size = 1024
    tile_height = size // len(panels)
    rub = np.zeros((size, size), dtype=np.float32)
    edge = np.zeros_like(rub)

    def angle(points):
        return np.arctan2(points[:, 0] - .007, -points[:, 1] - .002)

    strap = np.asarray(strap_centres)
    strap_order = np.argsort(angle(strap))
    strap_angles = angle(strap)[strap_order]
    for row, (obj, vertices, rim) in enumerate(panels):
        points = np.asarray(vertices)
        angles = angle(points)
        lo, hi = angles.min() - .03, angles.max() + .03
        bottom, top = points[:, 2].min() - .006, points[:, 2].max() + .006
        uv = obj.data.uv_layers.active
        for poly in obj.data.polygons:
            if poly.material_index == 0:
                for loop in poly.loop_indices:
                    index = obj.data.loops[loop].vertex_index
                    u = (angles[index] - lo) / (hi - lo)
                    v = (points[index, 2] - bottom) / (top - bottom)
                    uv.data[loop].uv = (u, (row + v) / len(panels))

        theta = lo + (np.arange(size) + .5) / size * (hi - lo)
        z = bottom + (np.arange(tile_height)[:, None] + .5) / tile_height * (top - bottom)
        rim = np.asarray(rim)
        order = np.argsort(angle(rim))
        rim_z = np.interp(theta, angle(rim)[order], rim[order, 2])
        band = slice(row * tile_height, (row + 1) * tile_height)
        edge[band] = np.exp(-((z - rim_z) / .0045) ** 2)
        strap_z = np.interp(theta, strap_angles, strap[strap_order, 2])
        contact = np.exp(-((z - strap_z) / .030) ** 2)
        rub[band] = contact * ((theta >= strap_angles[0]) & (theta <= strap_angles[-1]))

    finish = build_finish('Cuirass | rubbed gunmetal', 'cuirass', folder, (edge, rub))
    for obj, _, _ in panels:
        obj.data.materials[0] = finish
    return finish

