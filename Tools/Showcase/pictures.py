"""Turns recordings into sheets, comparisons and videos. Needs ffmpeg.

  pictures.py sheet  FOLDER OUT.jpg [--step N] [--gamma G]   stills (shotNN-on), or every Nth picture of a tour
  pictures.py pairs  BEFORE AFTER OUT.jpg 00 03 ...          the same stills from two recordings side by side
  pictures.py match  BEFORE AFTER [BEFORE2]                  how alike the stills are (PSNR, dB); BEFORE2 shows what chance alone does
  pictures.py video  FOLDER OUT.mp4 [--phone]                a tour at 60 pictures a second; --phone stays below 30 MB
  pictures.py stairs LOG                                     stills up, down and beside every flight, for Record-Review.ps1 -Shots

See Assets/Emberdelve/ECS/App/Review/Showcase/README.md.
"""
import argparse
import math
import re
import subprocess
from pathlib import Path


def ffmpeg(*args):
    return subprocess.run(["ffmpeg", "-hide_banner", "-y", *map(str, args)], check=True, capture_output=True, text=True).stderr


def stills(folder):
    return sorted(Path(folder).glob("shot*-on.jpg"))


def tile(pictures, out, columns, width, gamma):
    height = width * 9 // 16
    inputs = [part for picture in pictures for part in ("-i", picture)]
    scaled = "".join(f"[{i}]scale={width}:{height}[v{i}];" for i in range(len(pictures)))
    places = "|".join(f"{i % columns * width}_{i // columns * height}" for i in range(len(pictures)))
    names = "".join(f"[v{i}]" for i in range(len(pictures)))
    join = f"{names}xstack=inputs={len(pictures)}:layout={places}:fill=black," if len(pictures) > 1 else names
    ffmpeg(*inputs, "-filter_complex", f"{scaled}{join}eq=gamma={gamma}", "-frames:v", 1, "-q:v", 3, out)


def sheet(a):
    pictures = sorted(Path(a.folder).glob("tour-*.jpg"))[:: a.step] if a.step else stills(a.folder)
    tile(pictures, a.out, math.ceil(math.sqrt(len(pictures))), 480, a.gamma)


def pairs(a):
    pictures = [Path(folder) / f"shot{shot}-on.jpg" for shot in a.shots for folder in (a.before, a.after)]
    tile(pictures, a.out, 2, 960, a.gamma)


def psnr(one, two):
    found = re.findall(r"average:(\S+)", ffmpeg("-i", one, "-i", two, "-lavfi", "psnr", "-f", "null", "-"))
    return float(found[-1])


def match(a):
    for picture in stills(a.before):
        line = f"{picture.stem[4:-3]}  after {psnr(picture, Path(a.after) / picture.name):6.2f}"
        if a.again:
            line += f"  chance {psnr(picture, Path(a.again) / picture.name):6.2f}"
        print(line)


def video(a):
    size = ["-vf", "scale=960:-2", "-b:v", "500k", "-maxrate", "700k", "-bufsize", "1400k"] if a.phone else ["-preset", "veryfast", "-crf", "21", "-maxrate", "12M", "-bufsize", "24M"]
    ffmpeg("-framerate", 60, "-i", Path(a.folder) / "tour-%05d.jpg", "-c:v", "libx264", "-pix_fmt", "yuv420p", *size, "-movflags", "+faststart", a.out)


def stairs(a):
    shots = []

    def look(eye, at):
        dx, dy, dz = (at[i] - eye[i] for i in range(3))
        yaw, pitch = math.degrees(math.atan2(dx, dz)), -math.degrees(math.atan2(dy, math.hypot(dx, dz)))
        shots.append(":".join(f"{n:.2f}" for n in eye) + f":{yaw:.0f}:{pitch:.0f}")

    number = r"(-?[\d.]+)"
    place = ":".join([number] * 3)
    pattern = re.compile(f"flight top={place} bottom={place} width={number} openLeft={number} openRight={number}")
    for values in pattern.findall(Path(a.log).read_text(encoding="utf-8", errors="ignore")):
        n = list(map(float, values))
        top, bottom, (width, open_left, open_right) = n[:3], n[3:6], n[6:]
        length = math.hypot(bottom[0] - top[0], bottom[2] - top[2])
        down = ((bottom[0] - top[0]) / length, (bottom[2] - top[2]) / length)
        middle = [(top[i] + bottom[i]) / 2 for i in range(3)]
        look((bottom[0] + down[0] * 1.5, bottom[1] + 1.65, bottom[2] + down[1] * 1.5), (middle[0], middle[1] + 0.3, middle[2]))
        look((top[0] - down[0] * 0.6, top[1] + 1.65, top[2] - down[1] * 0.6), middle)
        if max(open_left, open_right) > 0.2:
            out = (width / 2 + 3) * (1 if open_left >= open_right else -1)
            look((middle[0] - down[1] * out + down[0] * 1.5, middle[1] + 0.6, middle[2] + down[0] * out + down[1] * 1.5), middle)
    print(",".join(shots))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(required=True)

    def command(run, *names):
        made = commands.add_parser(run.__name__)
        made.set_defaults(run=run)
        for name in names:
            made.add_argument(name)
        return made

    made = command(sheet, "folder", "out")
    made.add_argument("--step", type=int, default=0)
    made.add_argument("--gamma", type=float, default=1.4)
    made = command(pairs, "before", "after", "out")
    made.add_argument("shots", nargs="+")
    made.add_argument("--gamma", type=float, default=1.4)
    command(match, "before", "after").add_argument("again", nargs="?")
    command(video, "folder", "out").add_argument("--phone", action="store_true")
    command(stairs, "log")
    arguments = parser.parse_args()
    arguments.run(arguments)


if __name__ == "__main__":
    main()
