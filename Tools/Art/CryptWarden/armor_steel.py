"""Use the Oathbroken Knight cuirass finish on the Warden's outer armor."""
from pathlib import Path
import sys

import bpy
import numpy as np

ROOT = Path.cwd()
sys.path.insert(0, str(ROOT / 'Tools/Art/OathbrokenKnight'))
from forged_metal import _noise as surface_noise
DONOR = ROOT / 'SourceArt/Original/OathbrokenKnight/OathbrokenKnight.blend'
DONOR_FINISH = 'Cuirass | rubbed gunmetal'
FINISH = 'Warden | cuirass gunmetal'
PARTS = ('Kettle helm | ', 'Right pauldron | ')
LINING = 'Warden | soot inside the helmet'


WEATHERING_VERSION = 1
TILE_SIZE = 512
TILE_REGIONS = (
    ((.09, .865), (.77, .116)),  # helmet
    ((.21, .866), (.31, .114)),  # pauldron cap
    ((.49, .862), (.29, .119)),  # lower lame
    ((.36, .860), (.19, .060)),  # folded edge and rivets
)


def surface_tile(obj):
    if 'rivet' in obj.name or 'lip' in obj.name:
        return 3
    if obj.name.startswith('Kettle helm'):
        return 0
    return 2 if 'articulated lame' in obj.name else 1


def sample_region(pixels, region):
    origin, span = region
    w, h = pixels.shape[1], pixels.shape[0]
    steps = (np.arange(TILE_SIZE, dtype=np.float32) + .5) / TILE_SIZE
    x = (origin[0] + span[0] * steps) * (w - 1)
    y = (origin[1] + span[1] * steps) * (h - 1)
    xi, yi = x.astype(int), y.astype(int)
    fx, fy = (x - xi)[None, :, None], (y - yi)[:, None, None]
    lower = pixels[yi[:, None], xi] * (1 - fx) + pixels[yi[:, None], xi + 1] * fx
    upper = pixels[yi[:, None] + 1, xi] * (1 - fx) + pixels[yi[:, None] + 1, xi + 1] * fx
    return lower * (1 - fy) + upper * fy


def packed_atlas(name, rgb, data):
    width = height = TILE_SIZE * 2
    image = bpy.data.images.new(name, width, height, alpha=False, is_data=data)
    image.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
    pixels = np.ones((height, width, 4), dtype=np.float32)
    pixels[:, :, :3] = np.clip(rgb, 0, 1)
    image.pixels.foreach_set(pixels.ravel())
    image.file_format = 'PNG'
    image.pack()
    return image


def weathered_tile(donor, tile):
    rng = np.random.default_rng(1823 + tile)
    noise = [surface_noise(rng, TILE_SIZE, frequency) for frequency in (5, 17, 43, 112, 212)]
    broad, mottled, granular, pits, grain = noise
    u, v = np.meshgrid(*(np.linspace(0,1,TILE_SIZE,dtype=np.float32),)*2)
    # Rain and dirt accumulate below the turn of the brim and between the
    # shoulder plates. The projecting lip is worn through in a few spots.
    waterline = .087*np.exp(-((v - (.82 + .045*np.sin(u*15))) / .14)**2)
    seams = .065*np.exp(-((v-.14)/.16)**2) if tile in (1,2) else 0
    corrosion = .45*broad+.28*mottled+.15*granular+.08*pits+.04*grain
    corrosion += waterline+seams
    if tile==3:
        corrosion -= .09
    oxide = np.clip((corrosion-.463)/.221,0,1)
    oxide = oxide*oxide*(3-2*oxide)
    flecks = np.clip((granular*.44 + pits*.36 + grain*.20-.66)*4.5,0,1)
    oxide = np.maximum(oxide, .68*flecks * np.clip((corrosion-.34)*3.1,0,1))
    rub = np.exp(-((v-.975)/.032)**2)*np.clip((mottled-.32)*1.8,0,1)
    oxide *= 1-.58*rub
    pitted = np.clip((pits*.62+grain*.38-.63)*3.4,0,1)*(oxide*.75+.15)

    base, metalrough, tangent = (sample_region(pixels,TILE_REGIONS[tile]) for pixels in donor)
    neutral = base*(.72+.12*broad-.15*pitted)[:, :, None]
    dark = np.asarray((.124,.081,.063))
    scale = np.asarray((.318,.175,.111))-dark
    fresh_oxide = np.clip((mottled*.55+granular*.30+pits*.15)*1.75-.29,0,1)
    flaking = np.clip((granular*.4+pits*.6-.59)*2.8,0,1)*oxide
    brown = dark + fresh_oxide[:, :, None]*scale
    brown *= (.74+.24*grain-.24*pitted)[:, :, None]
    brown += flaking[:, :, None]*np.asarray((.040,.015,.004))
    color = neutral*(1-oxide[:, :, None])+brown*oxide[:, :, None]
    color += rub[:, :, None]*(1-oxide[:, :, None])*.026

    roughness = np.clip(.66+.18*mottled+.14*oxide+.08*pitted-.18*rub+.20*(metalrough[:,:,1]-.57),.52,.97)
    metalness = metalrough[:,:,2]*(1-oxide*.93)
    packed = np.stack((np.ones_like(oxide),roughness,metalness),axis=-1)

    height = -.72*pitted + .23*oxide*granular + .075*flaking + .040*grain
    dy, dx = np.gradient(height)
    normal = tangent*2-1
    normal[:, :, 0] -= .97*dx
    normal[:, :, 1] -= .97*dy
    normal /= np.maximum(np.linalg.norm(normal,axis=-1,keepdims=True),1e-5)
    return color, packed, normal*.5+.5


def build_weathering(material):
    tree = material.node_tree
    shader = next(node for node in tree.nodes if node.type=='BSDF_PRINCIPLED')
    base = shader.inputs['Base Color'].links[0].from_node
    channels = shader.inputs['Metallic'].links[0].from_node
    properties = channels.inputs[0].links[0].from_node
    normals = shader.inputs['Normal'].links[0].from_node.inputs['Color'].links[0].from_node
    textures = (base, properties, normals)

    donor = []
    for node in textures:
        width, height = node.image.size
        values = np.empty(width*height*4,dtype=np.float32)
        node.image.pixels.foreach_get(values)
        donor.append(values.reshape(height,width,4)[:, :, :3])

    atlases = [np.empty((2*TILE_SIZE,2*TILE_SIZE,3),dtype=np.float32) for _ in textures]
    for tile in range(4):
        x,y = (tile % 2)*TILE_SIZE,(tile // 2)*TILE_SIZE
        for atlas,values in zip(atlases,weathered_tile(donor,tile)):
            atlas[y:y+TILE_SIZE,x:x+TILE_SIZE] = values
    for index,(node,pixels,name) in enumerate(zip(textures,atlases,
                                      ('Base color','Metallic roughness','Tangent normal'))):
        node.image = packed_atlas('Warden | weathered steel | '+name,pixels,data=index>0)
    for node in list(tree.nodes):
        if node.type=='TEX_IMAGE' and all(not output.is_linked for output in node.outputs):
            tree.nodes.remove(node)
    material['weathering_version'] = WEATHERING_VERSION


def apply_cuirass_steel(objects):
    """Assign the weathered donor finish and keep the dark liner."""
    parts = [obj for obj in objects if obj.type == 'MESH' and obj.name.startswith(PARTS)]
    material = bpy.data.materials.get(FINISH)
    if material is None:
        with bpy.data.libraries.load(str(DONOR), link=False) as (available, loaded):
            assert DONOR_FINISH in available.materials, DONOR
            loaded.materials = [DONOR_FINISH]
        material = loaded.materials[0]
        material.name = FINISH
        material['source'] = 'OathbrokenKnight.blend / ' + DONOR_FINISH
        for node in material.node_tree.nodes:
            if node.type == 'TEX_IMAGE' and node.image and node.image.packed_file is None:
                node.image.pack()

    update = material.get('weathering_version') != WEATHERING_VERSION
    if update:
        build_weathering(material)

    # The donor occlusion was baked for the cuirass. The new atlas does
    # not share its UVs, so only the new surface maps go into the export.
    for node in list(material.node_tree.nodes):
        if node.type != 'TEX_IMAGE' or node.image is None:
            continue
        if node.image.name.startswith('knight-occlusion'):
            material.node_tree.nodes.remove(node)
        elif node.image.name.startswith('Warden | weathered steel | '):
            # FBX importers use the extension when extracting embedded PNGs.
            channel = node.image.name.rsplit(' | ', 1)[-1].lower().replace(' ', '-')
            node.image.filepath = f'//warden-weathered-steel-{channel}.png'

    for obj in parts:
        slots = [i for i, slot in enumerate(obj.material_slots)
                 if slot.material is not None and slot.material.name != LINING
                 and (update or slot.material != material)]
        if not slots:
            continue
        mesh = obj.data
        uv = mesh.uv_layers.active.data
        loops = [i for poly in mesh.polygons if poly.material_index in slots for i in poly.loop_indices]
        minimum = [min(uv[i].uv[j] for i in loops) for j in range(2)]
        extent = [max(uv[i].uv[j] for i in loops)-minimum[j] for j in range(2)]
        tile = surface_tile(obj)
        origin = ((tile % 2)*.5+.008,(tile // 2)*.5+.008)
        for i in loops:
            coordinates = tuple((uv[i].uv[j]-minimum[j])/max(.00001,extent[j]) for j in range(2))
            if 'forged pointed crown' in obj.name:
                coordinates = (.40+.20*coordinates[0],.017+.046*coordinates[1])
            uv[i].uv = tuple(origin[j]+.484*coordinates[j] for j in range(2))
        for index in slots:
            mesh.materials[index] = material
    return parts, material


def main():
    from mathutils import Vector

    path = Path(sys.argv[sys.argv.index('--')+1]).resolve()
    bpy.ops.wm.open_mainfile(filepath=str(path), use_scripts=False)
    scene = bpy.context.scene
    parts, material = apply_cuirass_steel(scene.objects)
    assert parts and all(any(slot.material == material for slot in obj.material_slots) for obj in parts)
    print('CUIRASS',path.name,material.name,'meshes',len(parts),flush=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(path))

    if '--review' not in sys.argv:
        return
    proof = ROOT / 'Logs/acceptance/crypt-warden'
    camera = scene.camera
    scene.render.image_settings.file_format = 'PNG'
    def view(filename, target, offset, scale):
        target=Vector(target)
        scene.objects['Studio backdrop'].hide_render=offset[1]>0
        camera.location=target+Vector(offset).normalized()*6
        camera.rotation_euler=(target-camera.location).to_track_quat('-Z','Y').to_euler()
        camera.data.ortho_scale=scale
        scene.render.filepath=str(proof/filename)
        bpy.ops.render.render(write_still=True)

    front=(-.37,-1,.077)
    target=(-.12,0,1.63)
    view('Warden-Helmet-Shoulder.png',target,front,.75)
    view('CryptWarden.png',(.025,0,.965),front,2.14)
    view('Warden-Waist.png',(-.082,0,1.027),front,.91)
    view('Shield-Face.png',(.02,0,1.01),(.47,-1,.11),2.35)
    view('Shield-Back.png',(.056,0,1.01),(-.20,1,.11),2.43)
    view('Warden-Baldric-Rear.png',(-.035,0,1.36),(-.24,1,.17),.83)
    rig=bpy.data.objects['Crypt_Warden']
    action=bpy.data.actions['Warden_Guard_Pose']
    rig.animation_data.action=action
    rig.animation_data.action_slot=action.slots[0]
    scene.frame_set(1)
    view('Warden-Guard.png',(-.045,-.04,1.07),(-.36,-1,.12),2.44)
    action=bpy.data.actions['Warden_Reference_Pose']
    rig.animation_data.action=action
    rig.animation_data.action_slot=action.slots[0]
    scene.frame_set(1)

    key = scene.objects['Key']
    key.location.x = 2.6
    key.data.color = (1,1,1)
    key.rotation_euler = (Vector((0,0,1.12))-key.location).to_track_quat('-Z','Y').to_euler()
    view('Warden-Steel-Raking.png',target,front,.75)


if __name__ == '__main__':
    main()
