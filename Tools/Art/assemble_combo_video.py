"""Assemble EmberdelveComboVideo frames into MP4 (H.264, 30 fps) with PyAV.

Usage: python -I Tools/Art/assemble_combo_video.py <frames-root> <out-dir>
<frames-root> holds one folder per weapon (f0000.png ...); writes <weapon>.mp4 per folder and all.mp4 with every weapon in order.
"""
import json
import pathlib
import sys

import av

ORDER = ["ashen_short_sword", "arming_sword", "ember_rapier", "two_handed_sword"]


def frames(folder):
    for png in sorted(folder.glob("f*.png")):
        with av.open(str(png)) as image:
            yield next(image.decode(video=0))


def open_stream(path, width, height):
    out = av.open(str(path), mode="w")
    stream = out.add_stream("libx264", rate=30)
    stream.width, stream.height, stream.pix_fmt = width, height, "yuv420p"
    stream.options = {"crf": "18", "preset": "medium"}
    return out, stream


def write(stream, out, frame):
    for packet in stream.encode(frame.reformat(width=stream.width, height=stream.height, format="yuv420p")):
        out.mux(packet)


def close(out, stream):
    for packet in stream.encode():
        out.mux(packet)
    out.close()


def main():
    root, dest = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
    dest.mkdir(parents=True, exist_ok=True)
    folders = [root / name for name in ORDER if (root / name).is_dir()]
    combined = None
    report = {}
    for folder in folders:
        count = 0
        single = None
        for frame in frames(folder):
            if single is None:
                single = open_stream(dest / (folder.name + ".mp4"), frame.width, frame.height)
                if combined is None:
                    combined = open_stream(dest / "all.mp4", frame.width, frame.height)
            write(single[1], single[0], frame)
            write(combined[1], combined[0], frame)
            count += 1
        if single:
            close(*single)
        report[folder.name] = {"frames": count, "seconds": round(count / 30, 2)}
    if combined:
        close(*combined)
    print(json.dumps(report))


if __name__ == "__main__":
    main()
