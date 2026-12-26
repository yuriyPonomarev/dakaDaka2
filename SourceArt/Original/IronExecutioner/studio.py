from mathutils import Vector
sc.render.engine='CYCLES'
pref=bpy.context.preferences.addons['cycles'].preferences
try:
    pref.compute_device_type='OPTIX';pref.get_devices()
    for dev in pref.devices:dev.use=(dev.type=='OPTIX')
    sc.cycles.device='GPU'
except Exception:pass
sc.cycles.samples=6 if mode=='final' else 4
sc.cycles.max_bounces=3
sc.render.use_persistent_data=True
sc.cycles.use_denoising=True
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.38,.36,.33)
def aim(o,target):o.rotation_euler=(V(target)-o.location).to_track_quat('-Z','Y').to_euler()
for xyz,e,size,col in [((-2,-2.5,3.8),207,2.4,(1,.85,.67)),((2,-1.7,1.9),85,2,(.7,.84,1)),((1.1,1.8,2.7),281,2.1,(1,.78,.56))]:
    bpy.ops.object.light_add(type='AREA',location=xyz)
    ob=bpy.context.object;ob.data.energy=e;ob.data.shape='DISK';ob.data.size=size;ob.data.color=col;aim(ob,(0,0,.7))
bpy.ops.mesh.primitive_plane_add(size=1000, location=(0,0,-.0002))
floor=bpy.context.object
mat,bs=material('Stone');bs.inputs['Base Color'].default_value=(.173,.147,.122,1);floor.data.materials.append(mat)
if mode=='final':
    bs.inputs['Emission Color'].default_value=(.24,.185,.157,1)
    bs.inputs['Emission Strength'].default_value=.67
    sc.world.color=(.48,.426,.39)
bpy.ops.object.camera_add()
cam=bpy.context.object;sc.camera=cam;cam.data.type='ORTHO'
def render(name,angle,w,h,scale=2.05,z=.92,tilt=0):
    cam.location=(4*sin(angle),-4*cos(angle),z+tilt)
    cam.data.ortho_scale=scale;aim(cam,(0,-.036,z))
    sc.render.resolution_x=w;sc.render.resolution_y=h
    sc.render.filepath=str(proof/(name+'.png'))
    bpy.ops.render.render(write_still=True)

if mode in ('draft','frame','gray','final'):
    hi=mode=='final'
    if mode=='gray':
        gray,b=material('Clay')
        b.inputs['Base Color'].default_value=(.32,.32,.32,1)
        for i in range(len(obj.data.materials)):obj.data.materials[i]=gray
    for name,a in [('Front',0),('Side',pi/2),('Hero',-.48),('Back',pi)]:
        if not hi and name=='Back' and mode!='draft':continue
        render(('Plate' if hi else mode)+name,a,1060 if hi else 552,1580 if hi else 830,2.217,1.009,.28 if name=='Hero' else .105)
    if hi:
        render('Visor',-.235,1130,1030,.85,1.695,.32)
        render('Hilt',.46,1130,1030,.92,1.49,.66)

