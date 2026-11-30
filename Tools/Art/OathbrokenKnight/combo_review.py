"""Cut the two supplied reference excerpts to the combo beats for side-by-side review."""
from pathlib import Path
import bpy
import numpy as np

# (output frame offset at 24 fps, source frame at 30 fps)
REFERENCE={
 'HV':[('001955',[(0,12),(15,27),(21,36),(27,54)]),
       ('002052',[(28,30),(44,46),(52,51),(56,62),(72,81)])],
 'VH':[('002052',[(0,20),(14,45),(22,51),(27,63)]),
       ('001955',[(28,19),(47,27),(54,36),(59,48),(76,78)])]}

def encode(folder,dest,labels,one_hand=False,selected=None):
    reference=REFERENCE
    if one_hand:
        from one_hand import source_cuts
        reference={k:source_cuts(k) for k in REFERENCE}
    ref_dir=folder/'reference'
    ref_dir.mkdir(exist_ok=True)
    for number,(key,clips) in enumerate(reference.items()):
        if selected and key not in selected:continue
        start,end,label=labels[number]
        for recording,points in clips:
            previous=bpy.context.window.scene
            ref=bpy.data.scenes.new('Owner reference excerpt')
            bpy.context.window.scene=ref
            ref.render.resolution_x=672;ref.render.resolution_y=480;ref.render.resolution_percentage=100
            ref.render.fps=30;ref.view_settings.view_transform='Standard'
            ref.render.image_settings.file_format='JPEG';ref.render.image_settings.quality=95
            movie=Path.home()/'Videos'/'Записи экрана'/f'Запись экрана 2026-11-29 {recording}.mp4'
            strip=ref.sequence_editor_create().strips.new_movie(recording,str(movie),channel=1,frame_start=1,fit_method='ORIGINAL')
            scale=min(672/strip.elements[0].orig_width,480/strip.elements[0].orig_height)
            if one_hand and recording!="025412":
                scale*=1.24
                strip.transform.offset_x=-49;strip.transform.offset_y=48
            if recording=="025412":
                scale*=1.32
                strip.transform.offset_y=12
            strip.transform.scale_x=scale;strip.transform.scale_y=scale
            for t in range(points[0][0],points[-1][0]+1):
                f=int(round(np.interp(t,*zip(*points))))
                ref.frame_set(f)
                ref.render.filepath=str(ref_dir/f'{start+t:04}.jpg')
                bpy.ops.render.render(write_still=True,scene=ref.name)
            bpy.context.window.scene=previous
            bpy.data.scenes.remove(ref)
        s=bpy.data.scenes.new('Combo review '+key)
        bpy.context.window.scene=s;s.render.resolution_x=1344;s.render.resolution_y=514
        s.render.resolution_percentage=100;s.render.fps=24
        s.frame_start=1;s.frame_end=end-start;s.view_settings.view_transform='Standard'
        ed=s.sequence_editor_create()
        for channel,(title,images,x) in enumerate([('Reference',ref_dir,-336),('Knight',folder,336)],1):
            seq=ed.strips.new_image(title,str(images/f'{start:04}.jpg'),channel=channel,frame_start=1,fit_method='ORIGINAL')
            for idx in range(start+1,end):seq.elements.append(f'{idx:04}.jpg')
            seq.blend_type='ALPHA_OVER'
            seq.transform.offset_x=x;seq.transform.offset_y=17
        reference_title=('025412  /  30 fps' if one_hand and key=='VH' else None)
        for channel,(text,x) in enumerate([(reference_title or 'Фрагменты референсов',.25),(label,.75)],3):
            strip=ed.strips.new_effect(name=text,type='TEXT',channel=channel,frame_start=1,length=end-start)
            strip.text=text;strip.location=(x,.030);strip.font_size=21;strip.color=(.96,.94,.9,1)
        s.render.image_settings.media_type='VIDEO';s.render.image_settings.file_format='FFMPEG'
        s.render.ffmpeg.format='MPEG4';s.render.ffmpeg.codec='H264';s.render.ffmpeg.constant_rate_factor='HIGH'
        s.render.filepath=str(dest/(('OneHand-' if one_hand else 'Combo-')+key+'.mp4'))
        bpy.ops.render.render(animation=True,scene=s.name)

