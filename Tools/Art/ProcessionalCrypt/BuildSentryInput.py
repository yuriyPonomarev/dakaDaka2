"""Prepare the original T-pose vertices in Cast/Skeleton.asset triangle order for the Unity rig bake."""
from pathlib import Path
from BuildCast import SOURCES, read_glb
import numpy as np

def build():
    points, indices = read_glb(next(SOURCES.glob('*/Skeleton.glb')))
    faces = points[indices]
    area = np.linalg.norm(np.cross(faces[:, 1] - faces[:, 0], faces[:, 2] - faces[:, 0]), axis=1)
    output = Path('Temp/CryptSentryRest.bin')
    faces[area > 1e-9].astype('<f4').tofile(output)

if __name__ == '__main__':
    build()
