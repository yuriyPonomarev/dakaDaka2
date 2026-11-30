"""Tileable metal/roughness surfaces. Keep color data separate from linear masks and tangent normals."""
import bpy
import numpy as np

def _noise(rng,size,frequency):
    # Periodic smooth value noise; features cross the tile seam continuously.
    grid=rng.random((frequency,frequency)).astype(np.float32)
    axis=np.arange(size,dtype=np.float32)*frequency/size
    i=axis.astype(int);f=axis-i;f=f*f*(3-2*f)
    j=(i+1)%frequency
    upper=grid[i[:,None],i]*(1-f)+grid[i[:,None],j]*f
    lower=grid[j[:,None],i]*(1-f)+grid[j[:,None],j]*f
    return upper*(1-f[:,None])+lower*f[:,None]

def _image(name,rgb,folder,data=False):
    h,w=rgb.shape[:2]
    image=bpy.data.images.new(name,width=w,height=h,alpha=False,is_data=data)
    image.colorspace_settings.name='Non-Color' if data else 'sRGB'
    rgba=np.ones((h,w,4),dtype=np.float32)
    rgba[:,:,:3]=np.clip(rgb,0,1)
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw=str(folder/(name+'.png'))
    image.file_format='PNG'
    image.save()
    image.pack()
    return image

def build_finish(name,kind,folder,wear_masks=None):
    folder.mkdir(parents=True,exist_ok=True)
    profiles={
        # sRGB surface, scratch, oxidation, bare roughness, recess roughness.
        'iron':((.498,.481,.464),(.83,.81,.78),(.325,.265,.223),.53,.77),
        'edge':((.68,.632,.55),(.86,.81,.72),(.35,.285,.22),.39,.69),
        'sword':((.72,.724,.728),(.88,.88,.87),(.38,.341,.298),.385,.67),
        'cuirass':((.405,.408,.408),(.72,.705,.659),(.295,.212,.152),.57,.81),
        'brass':((.77,.635,.38),(.88,.75,.49),(.35,.315,.237),.43,.69),
    }
    base,bright,oxide,base_rough,oxide_rough=profiles[kind]
    rng=np.random.default_rng(142+('iron','edge','sword','brass','cuirass').index(kind))
    size=wear_masks[0].shape[0] if wear_masks is not None else 768
    coarse=_noise(rng,size,6)
    hammer=_noise(rng,size,22)
    medium=_noise(rng,size,52)
    pits=_noise(rng,size,152)
    grain=rng.random((size,size)).astype(np.float32)
    low=coarse*.17+hammer*.18+medium*.38+pits*.27
    # Oxidation is isolated in small mottled pockets. Most of the field is forged steel.
    mask=np.clip((low-(.663 if kind=='iron' else .716))*8.5,0,1)
    scratches=np.zeros_like(low)
    for i in range(290 if kind=='iron' else 195):
        cx,cy=rng.integers(0,size,2)
        angle=rng.normal(.62 if kind=='sword' else -.34,.21 if kind=='sword' else 1.2)
        length=rng.uniform(2,24) if i%10 else rng.uniform(25,62)
        t=np.arange(-length/2,length/2,.58)
        xx=(cx+t*np.cos(angle)).astype(int)%size
        yy=(cy+t*np.sin(angle)).astype(int)%size
        scratches[yy,xx]=np.maximum(scratches[yy,xx],np.sin((t+length/2)/length*np.pi)**.45)
    wear=scratches*(.46+.42*grain)
    if wear_masks is not None:
        edge, rub = wear_masks
        # Broken burnishing at the turned lip; softer broad polish under the strap.
        broken = np.clip((hammer + .50 * medium - .47) * 2.7, 0, 1)
        wear = np.maximum(wear * .65, edge * broken * .88 + rub * (.16 + .22 * medium))
        mask = np.clip((.55 * coarse + .30 * medium + .15 * pits - .62) * 5, 0, .83)
    mask*=1-wear
    base=np.array(base);bright=np.array(bright);oxide=np.array(oxide)
    rgb=base[None,None,:]*(.97+.075*(hammer-.5)+.13*(medium-.5)+.055*(grain-.5))[:,:,None]
    rgb=rgb*(1-mask[:,:,None])+oxide*mask[:,:,None]
    rgb=rgb*(1-wear[:,:,None])+bright*wear[:,:,None]
    rough=np.clip(base_rough+.065*(hammer-.5)+.075*(pits-.5)+.032*(grain-.5),.23,.79)
    rough=rough*(1-mask)+oxide_rough*mask
    rough=rough*(1-wear)+.235*wear
    metall=(.985-.955*mask)*(1-wear)+wear
    # Microscopic hammer marks and pits share the mask with oxidation. Keep
    # their slopes shallow enough to retain the planar low-poly silhouette.
    height=1.20*hammer+.32*medium+.080*pits-.14*mask-.085*scratches
    dx=(np.roll(height,-1,axis=1)-np.roll(height,1,axis=1))*.55
    dy=(np.roll(height,-1,axis=0)-np.roll(height,1,axis=0))*.55
    normal=np.stack((-dx,-dy,np.ones_like(dx)),axis=-1)
    normal/=np.linalg.norm(normal,axis=-1)[:,:,None]
    # glTF metallic/roughness computes normal-incidence reflectance from
    # linear base color and metalness. Supply the very same F0 explicitly for
    # specular/gloss pipelines; using it a second time would double the tint.
    rgb_linear=np.where(rgb<=.04045,rgb/12.92,((rgb+.055)/1.055)**2.4)
    f0=.04*(1-metall[:,:,None])+rgb_linear*metall[:,:,None]
    def gray(field):return np.repeat(field[:,:,None],3,axis=2)
    _image(kind+'-reflectance-F0-linear',f0,folder,True)
    _image(kind+'-roughness',gray(rough),folder,True)
    _image(kind+'-metallic',gray(metall),folder,True)
    displacement=_image(kind+'-height',gray(np.clip(height/1.85+.10,0,1)),folder,True)
    surfaces=(_image(kind+'-basecolor',rgb,folder),
              _image(kind+'-metalrough',np.stack((np.ones_like(rough),rough,metall),axis=-1),folder,True),
              _image(kind+'-normal',normal*.5+.5,folder,True))
    m=bpy.data.materials.new(name);m.use_nodes=True
    m.diffuse_color=(*base,1)
    nt=m.node_tree;sh=nt.nodes.get('Principled BSDF')
    sh.inputs['Metallic'].default_value=1;sh.inputs['Roughness'].default_value=base_rough
    tex=[]
    for i,img in enumerate(surfaces):
        node=nt.nodes.new('ShaderNodeTexImage');node.image=img
        node.location=(-650,250-i*290);tex.append(node)
    nt.links.new(tex[0].outputs['Color'],sh.inputs['Base Color'])
    sep=nt.nodes.new('ShaderNodeSeparateColor');sep.location=(-330,-100)
    nt.links.new(tex[1].outputs['Color'],sep.inputs[0])
    nt.links.new(sep.outputs['Green'],sh.inputs['Roughness'])
    nt.links.new(sep.outputs['Blue'],sh.inputs['Metallic'])
    nm=nt.nodes.new('ShaderNodeNormalMap');nm.location=(-325,-320)
    nt.links.new(tex[2].outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],sh.inputs['Normal'])
    height_node=nt.nodes.new('ShaderNodeTexImage');height_node.image=displacement
    height_node.label='Height | same relief encoded in tangent normal'
    height_node.location=(-650,-685)
    return m

