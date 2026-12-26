"""Publish approved death clips, preserving the existing reel up to the Death cut."""
from pathlib import Path
import shutil, subprocess, sys
import imageio_ffmpeg as ff
base=Path(__file__).resolve().parent
cache=base.parents[2]/'Logs/acceptance/bone-break-1222'
src=cache/sys.argv[-1]
for n,cut in [('IronExecutioner',597),('MarrowGuard',493)]:
    folder=base.parent/n/'Motion'
    old=cache/'before'/n
    old.mkdir(parents=True,exist_ok=True)
    reel=n+'.mp4'
    for f in ('Death.mp4',reel):
        if not (old/f).exists():shutil.copy2(folder/f,old/f)
    assert ff.count_frames_and_secs(str(src/reel))[0]==93
    assert ff.count_frames_and_secs(str(old/reel))[0]==cut+66
    output=src/(n+'Reel.mp4')
    graph=f'[0:v]trim=end_frame={cut},setpts=PTS-STARTPTS[a];[1:v]setpts=PTS-STARTPTS[b];[a][b]concat=n=2:v=1:a=0[v]'
    subprocess.run([ff.get_ffmpeg_exe(),'-loglevel','error','-y','-i',str(old/reel),'-i',str(src/reel),
                    '-filter_complex',graph,'-map','[v]','-an','-c:v','libx264','-crf','15','-pix_fmt','yuv420p',
                    '-movflags','+faststart',str(output)],check=True)
    assert ff.count_frames_and_secs(str(output))[0]==cut+93
    shutil.copy2(output,folder/reel)
    shutil.copy2(src/reel,folder/'Death.mp4')
    print(n,ff.count_frames_and_secs(str(folder/reel)))
shutil.copy2(src/'BoneBreak.mp4',base/'BoneBreak.mp4')
print('Both',ff.count_frames_and_secs(str(base/'BoneBreak.mp4')))

