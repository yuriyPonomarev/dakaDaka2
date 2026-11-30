"""Create the undressed Bell Keeper review pose from the owner's archived Blender source."""
import math
import runpy
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import bpy
from mathutils import Matrix, Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = Path.cwd()
ARCHIVE = ROOT / "SourceArt/References/SkeletonWarrior/SkeletonWarrior_Unity.zip"
DEST = ROOT / "SourceArt/Original/BellKeeper/BellKeeper-anatomy.blend"
REVIEW = ROOT / "Logs/ai-pipeline/bell-keeper"
revision = 3 if "--v3" in sys.argv else (2 if "--revised" in sys.argv else 1)
revised = revision >= 2
if revised:
    DEST = DEST.with_name(f"BellKeeper-anatomy-v{revision}.blend")
    sculpt = runpy.run_path(str(ROOT / "Tools/Art/BellKeeper/refine_anatomy.py"))
with ZipFile(ARCHIVE) as archive, TemporaryDirectory() as tmp:
    source = Path(tmp)
    for name in ("SkeletonWarrior.blend", "DungeonSkeleton_Albedo.png"):
        (source / name).write_bytes(archive.read(name))
    bpy.ops.wm.open_mainfile(filepath=str(source/"SkeletonWarrior.blend"), load_ui=False, use_scripts=False)
    for img in bpy.data.images:
        if img.source == "FILE" and not img.packed_file:
            img.filepath = str(source/"DungeonSkeleton_Albedo.png")
            img.pack()
    credit = bpy.data.texts.new("Source and modifications")
    credit.write(archive.read("Attribution.txt").decode("utf-8-sig") + "\nBell Keeper adaptation: adjusted proportions, review pose and camera.\n")

scene = bpy.context.scene
body = bpy.data.objects["AnatomicalSkeleton"]
rig = bpy.data.objects["DungeonSkeleton_Rig"]
for ob in list(scene.objects):
    if ob not in {rig, body}:
        bpy.data.objects.remove(ob, do_unlink=True)
rig.animation_data_clear()
for action in list(bpy.data.actions):
    bpy.data.actions.remove(action)
rig.name = "BellKeeper_AnatomicalRig"
for b in rig.pose.bones:
    b.matrix_basis = Matrix.Identity(4)
# Map joint heights in the mesh and its rest rig together. Keep the upper limb and
# skull shapes intact, and preserve each bone's existing topology and weights.
landmarks = [(0,0), (.068,.068), (.471,.655), (.937,1.072), (1.08,1.166),
             (1.29,1.38), (1.8,1.89)]
def reshape(v, group):
    if any(tag in group for tag in ("Arm","Hand","Shoulder","Thumb","Index","Middle","Ring","Little","Head","Jaw","Neck")):
        v.z += .09
        return
    for (a,c),(b,d) in zip(landmarks, landmarks[1:]):
        if v.z <= b:
            v.z = c + (v.z-a)*(d-c)/(b-a)
            return
    v.z += .09

for v in body.data.vertices:
    group = body.vertex_groups[max(v.groups,key=lambda g:g.weight).group].name
    point=v.co.copy()
    reshape(point, group)
    v.co=point
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
for b in rig.data.edit_bones:
    head, tail=b.head.copy(), b.tail.copy()
    reshape(head,b.name)
    reshape(tail,b.name)
    b.head,b.tail=head,tail
bpy.ops.object.mode_set(mode="OBJECT")
bpy.context.view_layer.update()
if revised:
    sculpt["apply"](body, rig, revision)
    # Compute the new joint positions against the unchanged rest skeleton.
    joints = {b.name: [sculpt["extremity"](p.copy(), b.name, rig, revision)
                       for p in (b.head_local, b.tail_local)] for b in rig.data.bones}
    bpy.ops.object.mode_set(mode="EDIT")
    for b in rig.data.edit_bones:
        b.head,b.tail=joints[b.name]
    bpy.ops.object.mode_set(mode="OBJECT")
    if revision == 3:
        credit.write("Revision 3: seven open rib pairs, enlarged patellae, shortened neck and intermediate jaw.\n")
    credit.write("Revision 2: remodeled rib cage, arms, hands, feet, neck and jaw.\n")
    bpy.context.view_layer.update()

def aim(name,direction):
    b=rig.pose.bones[name]
    rot=(b.tail-b.head).rotation_difference(Vector(direction))
    old=b.matrix.copy()
    m=rot.to_matrix().to_4x4() @ old
    m.translation=old.translation
    b.matrix=m
    bpy.context.view_layer.update()

aim("Spine",(.08,.13,1))
aim("Chest",(.04,.08,1))
aim("Head",(.09,.52,1))
aim("UpperLeg_R",(-.13,-.17,-1))
aim("LowerLeg_R",(-.18,-.045,-1))
aim("UpperLeg_L",(.06,.24,-1))
aim("LowerLeg_L",(-.06,.08,-1))
aim("UpperArm_L",(.41,-.24,-1))
aim("LowerArm_L",(-.73,-.48,.81))
aim("Hand_L",(-.95,-.13,.40))
# Set sole orientation from the archive rest pose, independent of shin twist.
for name, yaw in (("Foot_R",-6),("Foot_L",20)):
    foot=rig.pose.bones[name]
    sole=Matrix.Rotation(math.radians(yaw),4,"Z") @ foot.bone.matrix_local
    sole.translation=foot.head.copy()
    foot.matrix=sole
    bpy.context.view_layer.update()
feet=body.evaluated_get(bpy.context.evaluated_depsgraph_get())
ground=min(v.co.z for v in feet.data.vertices)
rig.location.z -= ground
bpy.context.view_layer.update()
aim("UpperArm_R",(-.32,-.07,-1))
aim("LowerArm_R",(-.25,-.20,-1))
aim("Hand_R",(-.14,-.08,-1))
# The phalanges follow the metacarpals in the reference gesture.
for finger in ("Index","Middle","Ring","Little"):
    aim(finger+"1_L",(-1,.18,.25))
    aim(finger+"2_L",(-1,.25,.14))
    if rig.pose.bones.get(finger+"3_L"):
        aim(finger+"3_L",(-1,.35,.06))

scene.render.engine="BLENDER_WORKBENCH"
scene.render.use_sequencer=False
scene.render.resolution_x,scene.render.resolution_y=640,960
scene.render.resolution_percentage=100
scene.render.image_settings.file_format="PNG"
scene.render.image_settings.color_mode="RGBA"
scene.render.film_transparent=True
scene.view_settings.view_transform="Standard"
scene.view_settings.look="None"
scene.view_settings.exposure=0
shade=scene.display.shading
shade.light="STUDIO"
shade.color_type="SINGLE"
shade.single_color=(.65,.57,.44)
shade.show_cavity=True
shade.cavity_type="WORLD"
shade.cavity_ridge_factor=1.05
shade.cavity_valley_factor=1.25
shade.show_specular_highlight=False
shade.show_shadows=True
cam_data=bpy.data.cameras.new("Silhouette review")
cam=bpy.data.objects.new("Silhouette review",cam_data)
scene.collection.objects.link(cam)
scene.camera=cam
cam_data.type="ORTHO"
cam_data.ortho_scale=2.04
target=Vector((-.015,0,.93))
cam.location=target+Vector((-2.35,-5.8,-.20))
cam.rotation_euler=(target-cam.location).to_track_quat("-Z","Y").to_euler()
bpy.context.view_layer.update()
# A neutral clay render keeps small bone gaps readable at comparison scale.
scene.render.engine="CYCLES"
scene.cycles.samples=12
scene.cycles.use_denoising=True
scene.world = bpy.data.worlds.new("Review ambient")
scene.world.use_nodes=True
scene.world.node_tree.nodes["Background"].inputs[0].default_value=(.40,.42,.46,1)
scene.world.node_tree.nodes["Background"].inputs[1].default_value=.65
clay=bpy.data.materials.new("Review clay")
clay.use_nodes=True
clay.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value=(.35,.28,.20,1)
scene.view_settings.view_transform="AgX"
scene.view_settings.exposure=-.4
scene.view_layers[0].material_override=clay
for name,pos,power,size in [("Key",(-2,-3,4),280,2.7),("Fill",(2,-1,2),100,2),("Rim",(1,2,3),300,1.7)]:
    data=bpy.data.lights.new(name,"AREA")
    data.energy,data.shape,data.size=power,"DISK",size
    light=bpy.data.objects.new(name,data)
    scene.collection.objects.link(light)
    light.location=pos
    light.rotation_euler=(target-light.location).to_track_quat("-Z","Y").to_euler()
# Keep the stripped model and review pose editable in the native file.
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
bpy.context.view_layer.objects.active=body
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=="VIEW_3D":
            area.spaces.active.region_3d.view_perspective="CAMERA"
            area.spaces.active.overlay.show_overlays=False
scene.render.filepath="//BellKeeper-anatomy.png"
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(DEST))
scene.render.filepath=str(REVIEW/{1:"anatomy-base-review.png",2:"anatomy-revised.png",3:"anatomy-v3.png"}[revision])
bpy.ops.render.render(write_still=True)
def xy(v):
    p=world_to_camera_view(scene,cam,v)
    return [round(p.x*640,1),round((1-p.y)*960,1)]
deps=bpy.context.evaluated_depsgraph_get()
evaluated=body.evaluated_get(deps)
verts=[xy(evaluated.matrix_world@v.co) for v in evaluated.data.vertices]
knees=[xy(rig.matrix_world@rig.pose.bones["LowerLeg_"+s].head)[1] for s in ("L","R")]
top=min(p[1] for p in verts)
bottom=max(p[1] for p in verts)
print("REVIEW", "bounds",top,bottom,"knees",knees,"kneePercent",round(100*(sum(knees)/2-top)/(bottom-top),1))
body.data.calc_loop_triangles()
print("BODY",len(body.data.loop_triangles),"triangles,",len(rig.data.bones),"bones")

