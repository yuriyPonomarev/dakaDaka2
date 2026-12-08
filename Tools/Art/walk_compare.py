"""Compare walkthrough recordings of the same camera route (Tools/Art/LowPolyWalkthroughReview.cs).

  py -3.10 Tools/Art/walk_compare.py stats a.mp4 [b.mp4 ...]
      Luminance of frames every 2 s, the method of the owner's lighting reference (25 Nov 2026): sRGB pixels,
      Rec.709 weights; mean, p50, p95, crushed (< 0.03) and warm (r > 1.35 b and r > 0.12) shares.
  py -3.10 Tools/Art/walk_compare.py side before.mp4 after.mp4 out.mp4 [stills.png t1,t2,...]
      The two recordings side by side (960x540 each, labelled БЫЛО / СТАЛО), frame by frame; optionally the pairs at
      the given seconds stacked into one PNG. Both recordings must follow one route (-walkRoute) to stay in step.

Needs PyAV and numpy (py -3.10 from the user site, not -I). Writes PNG with zlib, no PIL.
"""
import fractions
import os
import struct
import sys
import zlib

import av
import numpy as np


def stats(path, step=2.0):
    c = av.open(path)
    v = c.streams.video[0]
    nxt, lum, warm = 0.0, [], []
    for f in c.decode(video=0):
        t = float(f.pts * v.time_base)
        if t + 1e-6 < nxt:
            continue
        nxt += step
        a = f.to_ndarray(width=640, height=360, format="rgb24").astype(np.float32) / 255
        lum.append((0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]).ravel())
        warm.append(((a[..., 0] > 1.35 * a[..., 2]) & (a[..., 0] > 0.12)).ravel())
    c.close()
    L, W = np.concatenate(lum), np.concatenate(warm)
    return dict(mean=L.mean(), p50=np.percentile(L, 50), p95=np.percentile(L, 95), crushed=(L < 0.03).mean(), warm=W.mean())


FONT = {
    "Б": ["#####", "#....", "#....", "####.", "#...#", "#...#", "####."],
    "Ы": ["#...#", "#...#", "#...#", "###.#", "#.#.#", "#.#.#", "###.#"],
    "Л": ["..###", ".#..#", ".#..#", ".#..#", ".#..#", ".#..#", "#...#"],
    "О": [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
    "С": [".###.", "#...#", "#....", "#....", "#....", "#...#", ".###."],
    "Т": ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
    "А": [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
}


def label(img, text, x0, y0, s=5):
    w = len(text) * 6 * s - s
    pad = 3 * s
    box = img[y0 - pad:y0 + 7 * s + pad, x0 - pad:x0 + w + pad]
    box[:] = (box.astype(np.uint16) * 35 // 100).astype(np.uint8)
    for i, ch in enumerate(text):
        for r, row in enumerate(FONT[ch]):
            for c, bit in enumerate(row):
                if bit == "#":
                    img[y0 + r * s:y0 + (r + 1) * s, x0 + i * 6 * s + c * s:x0 + i * 6 * s + (c + 1) * s] = 255


def write_png(path, rgb):
    h, w, _ = rgb.shape
    raw = b"".join(b"\x00" + rgb[y].tobytes() for y in range(h))

    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def side(before, after, dst, stills_path=None, times=()):
    HW, HH, GAP, VBIT = 960, 540, 4, 1_800_000
    W = HW * 2 + GAP
    a, b = av.open(before), av.open(after)
    out = av.open(dst, "w")
    vout = out.add_stream("libx264", rate=30)
    vout.width, vout.height, vout.pix_fmt = W, HH, "yuv420p"
    vout.bit_rate = VBIT
    vout.time_base = fractions.Fraction(1, 30)
    vout.options = {"preset": "medium", "maxrate": str(int(VBIT * 1.3)), "bufsize": str(VBIT * 2)}
    tb = a.streams.video[0].time_base
    pending, stills, n = sorted(times), [], 0
    for fa, fb in zip(a.decode(video=0), b.decode(video=0)):
        img = np.zeros((HH, W, 3), np.uint8)
        img[:, :HW] = fa.to_ndarray(width=HW, height=HH, format="rgb24")
        img[:, HW + GAP:] = fb.to_ndarray(width=HW, height=HH, format="rgb24")
        img[:, HW:HW + GAP] = 200
        label(img, "БЫЛО", 30, 26)
        label(img, "СТАЛО", HW + GAP + 30, 26)
        if pending and float(fa.pts * tb) >= pending[0]:
            stills.append(img.copy())
            pending.pop(0)
        frame = av.VideoFrame.from_ndarray(img, format="rgb24").reformat(format="yuv420p")
        frame.pts, frame.time_base = n, fractions.Fraction(1, 30)
        n += 1
        for p in vout.encode(frame):
            out.mux(p)
    for p in vout.encode():
        out.mux(p)
    out.close(); a.close(); b.close()
    print(dst, n, "frames", round(os.path.getsize(dst) / 1048576, 1), "MiB")
    if stills_path and stills:
        sep = np.full((GAP, W, 3), 200, np.uint8)
        write_png(stills_path, np.concatenate([x for s in stills for x in (s, sep)][:-1]))
        print(stills_path, len(stills), "pairs")


if __name__ == "__main__":
    if len(sys.argv) >= 3 and sys.argv[1] == "stats":
        for p in sys.argv[2:]:
            s = stats(p)
            print(p, " ".join(f"{k}={v:.3f}" for k, v in s.items()))
    elif len(sys.argv) >= 5 and sys.argv[1] == "side":
        side(sys.argv[2], sys.argv[3], sys.argv[4], sys.argv[5] if len(sys.argv) > 5 else None,
             [float(t) for t in sys.argv[6].split(",")] if len(sys.argv) > 6 else ())
    else:
        print(__doc__)
        sys.exit(2)
