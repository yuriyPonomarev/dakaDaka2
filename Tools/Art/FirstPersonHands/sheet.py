"""Tile review PNGs into one sheet: blender -b --factory-startup --python sheet.py -- <out.png> <cols> <tile_w> <tile_h> <png>..."""
import bpy, sys, numpy as np
a = sys.argv[sys.argv.index('--') + 1:]
out, cols, tw, th, files = a[0], int(a[1]), int(a[2]), int(a[3]), a[4:]
rows = (len(files) + cols - 1) // cols
sheet = np.zeros((rows * th, cols * tw, 4), dtype=np.float32)
for i, f in enumerate(files):
    img = bpy.data.images.load(f)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    ys = (np.arange(th) * h / th).astype(int); xs = (np.arange(tw) * w / tw).astype(int)
    r, c = divmod(i, cols)
    sheet[(rows - 1 - r) * th:(rows - r) * th, c * tw:(c + 1) * tw] = px[ys][:, xs]
im = bpy.data.images.new('sheet', cols * tw, rows * th, alpha=True)
im.pixels[:] = sheet.ravel()
im.filepath_raw = out; im.file_format = 'PNG'; im.save()
print('SHEET', out)
