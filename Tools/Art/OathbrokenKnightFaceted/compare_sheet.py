"""Stack the owner's concept above the model's four views (same view order).

Run: Invoke-Blender.ps1 Tools/Art/OathbrokenKnightFaceted/compare_sheet.py
"""
from pathlib import Path

import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[3]
DOCS = ROOT / "Docs/Art/References/OathbrokenKnightFaceted"
concept = bpy.data.images.load(str(ROOT / "Docs/Art/References/OathbrokenKnight/turnaround-guide.png"))
model = bpy.data.images.load(str(DOCS / "four-views.png"))
W = model.size[0]
h = round(concept.size[1] * W / concept.size[0])
concept.scale(W, h)


def px(img):
    return np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)


sheet = np.concatenate([px(model), px(concept)], axis=0)  # pixel rows run bottom-up: concept ends on top
out = bpy.data.images.new("compare", W, sheet.shape[0], alpha=True)
out.pixels = sheet.ravel()
out.filepath_raw = str(DOCS / "concept-vs-model.png")
out.file_format = "PNG"
out.save()
print("wrote", out.filepath_raw)
