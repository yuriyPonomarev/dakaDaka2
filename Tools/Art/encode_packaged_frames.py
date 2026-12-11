"""Encode one packaged Player's indexed MJPEG capture as H.264 with measured frame times."""

import argparse
import csv
import io
from datetime import datetime
from fractions import Fraction
from pathlib import Path

import av
from PIL import Image


def encode(profile, output):
    if output.exists():
        raise FileExistsError(output)
    with (profile / "gameview.csv").open(newline="", encoding="utf-8-sig") as index:
        rows = list(csv.DictReader(index))
    if not rows:
        raise ValueError("No complete frames")
    # Unity's round-trip UTC format includes a seventh decimal place. Python 3.9 accepts six.
    utc = rows[0]["utc"]
    if not utc.endswith("Z"):
        raise ValueError(f"Expected UTC frame timestamp, received {utc}")
    start = datetime.fromisoformat(utc[:-1][:26] + "+00:00")
    time_base = Fraction(1, 90000)
    with (profile / "gameview.mjpg").open("rb") as source, av.open(str(output), "w") as container:
        width, height = int(rows[0]["width"]), int(rows[0]["height"])
        stream = container.add_stream("libx264", rate=15)
        stream.width, stream.height = width, height
        stream.pix_fmt = "yuv420p"
        stream.time_base = stream.codec_context.time_base = time_base
        stream.options = {"crf": "20", "preset": "veryfast", "bf": "0"}
        last_time = -1
        for seq, row in enumerate(rows):
            size = int(row["bytes"])
            if int(row["frame"]) != seq or int(row["offset"]) != source.tell() or size <= 0:
                raise ValueError(f"Bad frame index at {seq}")
            payload = source.read(size)
            if len(payload) != size:
                raise ValueError(f"Truncated frame {seq}")
            with Image.open(io.BytesIO(payload)) as image:
                if image.size != (width, height):
                    raise ValueError(f"Resolution changed at frame {seq}")
                frame = av.VideoFrame.from_image(image.convert("RGB"))
            pts = round(float(row["seconds"]) / float(time_base))
            if pts <= last_time:
                raise ValueError(f"Non-monotonic frame time at {seq}")
            last_time = pts
            frame.pts = pts
            frame.time_base = time_base
            for packet in stream.encode(frame):
                container.mux(packet)
        for packet in stream.encode():
            container.mux(packet)
    print(f"{output}: {len(rows)} frames, {width}x{height}, first UTC {start.isoformat()}, "
          f"last frame {last_time * float(time_base):.4f} s")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    encode(args.profile, args.output)
