from mathutils import Vector
sc.render.engine='CYCLES'
pref=bpy.context.preferences.addons['cycles'].preferences
try:
    pref.compute_device_type='OPTIX';pref.get_devices()
    for dev in pref.devices:dev.use=(dev.type=='OPTIX')
    sc.cycles.device='GPU'
except Exception:pass
sc.cycles.samples=6 if mode=='draft' else 12
sc.cycles.max_bounces=3
sc.render.use_persistent_data=True
sc.cycles.use_denoising=True
sc.view_settings.view_transform='AgX'
sc.view_settings.look='AgX - Medium High Contrast'
sc.world=bpy.data.worlds.new('Studio');sc.world.color=(.38,.36,.33)
def aim(o,target):o.rotation_euler=(V(target)-o.location).to_track_quat('-Z','Y').to_euler()
for xyz,e,size,col in [((-2,-2.5,3.8),245,2,(1,.85,.67)),((2,-1.7,1.9),85,2,(.7,.84,1)),((1.1,1.8,2.4),320,1.6,(1,.78,.56))]:
    bpy.ops.object.light_add(type='AREA',location=xyz)
    ob=bpy.context.object;ob.data.energy=e;ob.data.shape='DISK';ob.data.size=size;ob.data.color=col;aim(ob,(0,0,.7))
bpy.ops.mesh.primitive_plane_add(size=1000, location=(0,0,-.0002))
floor=bpy.context.object
mat,bs=material('Stone');bs.inputs['Base Color'].default_value=(.11,.095,.086,1);floor.data.materials.append(mat)
bpy.ops.object.camera_add()
cam=bpy.context.object;sc.camera=cam;cam.data.type='ORTHO'
def render(name,angle,w,h,scale=1.43,z=.64,tilt=.18):
    cam.location=(4*sin(angle),-4*cos(angle),z+tilt)
    cam.data.ortho_scale=scale;aim(cam,(0,-.036,z))
    sc.render.resolution_x=w;sc.render.resolution_y=h
    sc.render.filepath=str(proof/(name+'.png'))
    bpy.ops.render.render(write_still=True)
if mode=='draft':
    render('draft',0,600,960)
    render('draftSide',pi/2,480,960)
    render('head',-.57,700,600,.62,1.1,.23)
else:
    for label,a in [('Front',0),('Side',pi/2),('Back',pi),('Hero',-.64)]:
        render(label,a,960,1536,tilt=.28 if label=='Hero' else .16)
    render('Detail',-.48,1200,960,.59,1.101,.3)

