"""Assemble EmberdelveCloakClothReview frames into MP4 (H.264, 30 fps) and a contact sheet with PyAV.

Usage: python Tools/Art/assemble_cloak_video.py <frames-root> <out-dir> [seconds,seconds,...]
<frames-root> holds one folder per recording (f0000.png ...); writes <name>.mp4 and <name>-sheet.png per folder.
The sheet shows the frames at the given times (default: one per phase of the scripted path), four per row.
"""
import json
import pathlib
import sys

import av
import numpy

DEFAULT_TIMES = [0.8, 1.4, 2.6, 3.3, 3.9, 4.5, 5.6, 6.3, 6.7, 7.1, 8.8, 9.2, 9.5, 11.9, 12.6, 14.2]


def load(png):
    with av.open(str(png)) as image:
        return next(image.decode(video=0))


def main():
    root, dest = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    times = [float(x) for x in sys.argv[3].split(",")] if len(sys.argv) > 3 else DEFAULT_TIMES
    dest.mkdir(parents=True, exist_ok=True)
    report = {}
    for folder in sorted(p for p in root.iterdir() if p.is_dir()):
        files = sorted(folder.glob("f*.png"))
        if not files:
            continue
        first = load(files[0])
        width, height = first.width - first.width % 2, first.height - first.height % 2
        out = av.open(str(dest / (folder.name + ".mp4")), mode="w")
        stream = out.add_stream("libx264", rate=30)
        stream.width, stream.height, stream.pix_fmt = width, height, "yuv420p"
        stream.options = {"crf": "18", "preset": "medium"}
        for png in files:
            for packet in stream.encode(load(png).reformat(width=width, height=height, format="yuv420p")):
                out.mux(packet)
        for packet in stream.encode():
            out.mux(packet)
        out.close()

        cells = []
        for seconds in times:
            index = min(len(files) - 1, round(seconds * 30))
            cells.append(load(files[index]).reformat(width=width // 2, height=height // 2, format="rgb24").to_ndarray())
        columns = 4
        while len(cells) % columns:
            cells.append(numpy.zeros_like(cells[0]))
        rows = [numpy.concatenate(cells[i:i + columns], axis=1) for i in range(0, len(cells), columns)]
        sheet = av.VideoFrame.from_ndarray(numpy.concatenate(rows, axis=0), format="rgb24")
        with av.open(str(dest / (folder.name + "-sheet.png")), mode="w") as image:
            png_stream = image.add_stream("png")
            png_stream.width, png_stream.height, png_stream.pix_fmt = sheet.width, sheet.height, "rgb24"
            for packet in png_stream.encode(sheet):
                image.mux(packet)
            for packet in png_stream.encode():
                image.mux(packet)
        report[folder.name] = {"frames": len(files), "seconds": round(len(files) / 30, 2), "sheetTimes": times}
    print(json.dumps(report))


if __name__ == "__main__":
    main()
