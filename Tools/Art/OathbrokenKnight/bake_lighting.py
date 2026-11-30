"""Bake pose-specific lighting to UV1, independent of the tiling metallic finish on UV0."""
import bpy
import bmesh
import numpy as np
from math import radians

def bake_metal_light(scene,objects,materials,folder):
    metals=[ob for ob in objects if ob.data.materials[0] in materials]
    vertices=[];faces=[];ranges=[]
    bpy.ops.object.select_all(action='DESELECT')
    for ob in metals:
        # Freeze only thickness and edge chamfers. The armature remains live.
        bpy.context.view_layer.objects.active=ob
        for mod in list(ob.modifiers):
            if mod.type!='ARMATURE':
                bpy.ops.object.modifier_apply(modifier=mod.name)
        # Closed shells must face the incident light, including the blade and
        # pommel. Shading can look fine on a two-sided mesh with inward faces
        # while the UV-space irradiance would otherwise be black.
        bm=bmesh.new();bm.from_mesh(ob.data)
        if bm.faces and all(e.is_manifold for e in bm.edges):
            bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
            bm.to_mesh(ob.data);ob.data.update()
        bm.free()
        bpy.context.view_layer.update()
        ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
        offset=len(vertices)
        vertices.extend(ev.matrix_world@v.co for v in ev.data.vertices)
        faces.extend(tuple(offset+i for i in f.vertices) for f in ev.data.polygons)
        ranges.append(len(ob.data.loops))
    combined=bpy.data.meshes.new('Metal UV transfer')
    combined.from_pydata(vertices,[],faces);combined.update()
    proxy=bpy.data.objects.new('Metal lighting bake',combined)
    scene.collection.objects.link(proxy)
    proxy.select_set(True);bpy.context.view_layer.objects.active=proxy
    charts=combined.uv_layers.new(name='Lighting UV')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=radians(62),island_margin=.003,area_weight=.45)
    bpy.ops.object.mode_set(mode='OBJECT')
    coords=np.empty(len(combined.loops)*2,dtype=np.float32)
    charts=combined.uv_layers['Lighting UV']
    charts.data.foreach_get('uv',coords)
    start=0
    for ob,count in zip(metals,ranges):
        dst=ob.data.uv_layers.new(name='Lighting UV')
        dst.data.foreach_set('uv',coords[start:start+count*2])
        ob.data.uv_layers.active_index=0
        ob.data.uv_layers[0].active_render=True
        ob.hide_render=True
        start+=count*2
    assert start==len(coords)
    # White diffuse receiver records irradiance from the studio in a linear EXR.
    mat=bpy.data.materials.new('Bake | unit diffuse');mat.use_nodes=True
    nt=mat.node_tree
    white=nt.nodes.new('ShaderNodeBsdfDiffuse');white.inputs['Color'].default_value=(1,1,1,1)
    nt.links.new(white.outputs[0],nt.nodes.get('Material Output').inputs[0])
    combined.materials.append(mat)
    target=nt.nodes.new('ShaderNodeTexImage');nt.nodes.active=target
    original_samples=scene.cycles.samples
    scene.cycles.samples=64
    scene.render.bake.margin_type='EXTEND'
    for name,typ in (('knight-occlusion','AO'),('knight-studio-irradiance','DIFFUSE')):
        hdr=typ=='DIFFUSE'
        im=bpy.data.images.new(name,width=1024,height=1024,alpha=False,float_buffer=hdr,is_data=True)
        im.colorspace_settings.name='Non-Color'
        target.image=im
        opts={'type':typ,'margin':2,'use_clear':True}
        if hdr:opts['pass_filter']={'DIRECT','INDIRECT'}
        bpy.ops.object.bake(**opts)
        im.filepath_raw=str(folder/(name+('.exr' if hdr else '.png')))
        im.file_format='OPEN_EXR' if hdr else 'PNG'
        im.save();im.pack()
        if hdr:lightmap=im
        else:ao=im
    scene.cycles.samples=original_samples
    for ob in metals:ob.hide_render=False
    bpy.data.objects.remove(proxy,do_unlink=True)
    # glTF recognizes this group as a UV1 occlusion texture. Dynamic Blender
    # lighting already resolves these contacts. Irradiance is a separate option.
    name='glTF Material Output'
    group=bpy.data.node_groups.get(name)
    if group is None:
        group=bpy.data.node_groups.new(name,'ShaderNodeTree')
        group.interface.new_socket(name='Occlusion',in_out='INPUT',socket_type='NodeSocketFloat')
    for m in materials:
        tree=m.node_tree
        uv=tree.nodes.new('ShaderNodeUVMap');uv.uv_map='Lighting UV';uv.location=(-1100,-1080)
        a=tree.nodes.new('ShaderNodeTexImage');a.image=ao;a.location=(-850,-1040)
        tree.links.new(uv.outputs['UV'],a.inputs['Vector'])
        exporter=tree.nodes.new('ShaderNodeGroup');exporter.node_tree=group;exporter.location=(-520,-1070)
        tree.links.new(a.outputs['Color'],exporter.inputs['Occlusion'])
        light=tree.nodes.new('ShaderNodeTexImage');light.image=lightmap;light.location=(-860,-1360)
        light.label='Baked studio irradiance | optional static lighting'
        tree.links.new(uv.outputs['UV'],light.inputs['Vector'])

