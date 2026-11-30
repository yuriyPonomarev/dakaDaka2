"""Third fitting: build leather on the posed pelvis and weave the stole in its own UVs."""
import math

import bpy
import numpy as np
from mathutils import Vector
from mathutils.geometry import convex_hull_2d


def embroidery(u, v):
    """Two selvages, a climbing lozenge braid and three embroidered cross fleurettes."""
    mask = np.zeros_like(u)
    def stitch(distance, width, strength=1):
        np.maximum(mask, strength * np.clip(1 - np.abs(distance) / width, 0, 1), out=mask)
    for across in (u, 1-u):
        stitch(across-.046, .017)
        stitch(across-.168, .016)
        wave = .041 * np.sin(2*np.pi*v*24)
        stitch(across-.105-wave, .017, .94)
        stitch(across-.105+wave, .017, .83)
    # A second, broader stepped braid stays visible as the outer selvage turns away.
    for across in (u,1-u):
        phase=np.abs((v*17)%1-.5)*2
        centerline=.198+.061*phase
        stitch(across-centerline,.018,.98)
        stitch(across-.187,.008,.83)
    for center, span in ((.46,.031),(.645,.032),(.822,.039)):
        x = abs((u-.5)/.26)
        y = abs((v-center)/span)
        # Four leaves with an open diamond at the crossing and stitched points.
        lo, hi = np.minimum(x,y), np.maximum(x,y)
        leaf = (hi<1) & (lo<.32*np.sin(np.pi*np.clip(hi,0,1))+.034) & (lo+hi>.21)
        leaf &= ~((hi>.38)&(hi<.82)&(lo<.064*np.sin(np.pi*(hi-.38)/.44)))
        np.maximum(mask, leaf*.97, out=mask)
        stitch(x+y-.30, .09)
        for du in (-.16,.16):
            stitch(abs((u-.5-du)/.052)+abs((v-center)/.007)-1,.22,.80)
    for at in (.555,.736):
        stitch(abs((u-.5)/.10)+abs((v-at)/.011)-1,.24)
    hem = .958 - .075*abs(2*u-1)
    stitch(v-hem,.006)
    stitch(v-hem+.015,.0038,.86)
    abrasion = .87+.12*np.sin(76*v+8*u)+.07*np.cos(31*u-27*v)
    yarn = .92+.08*np.cos(2*np.pi*(87*u+244*v))
    return mask*abrasion*yarn


def build_girdle(rig, body, world, deform):
    from math import cos, sin, pi
    # The leather bridges the hollow between the iliac crests. Work in the
    # current pose; the two rims share a centreline and follow its cant.
    def level(x,y):
        return 1.081 + .185*x + .085*y
    hips = body.vertex_groups['Hips'].index
    section = [Vector((p.x,p.y)) for v,p in zip(body.data.vertices,world)
               if abs(p.z-level(p.x,p.y))<.027 and
               any(g.group==hips and g.weight>.45 for g in v.groups)]
    outline = [section[i] for i in convex_hull_2d(section)]
    origin = Vector((0,.017))
    def radius(a):
        d = Vector((sin(a),-cos(a)))
        hits = []
        for i, p in enumerate(outline):
            edge = outline[(i+1)%len(outline)] - p
            det = d.cross(edge)
            if abs(det)<1e-8:
                continue
            r = (p-origin).cross(edge)/det
            t = (p-origin).cross(d)/det
            if r>0 and 0<=t<=1:
                hits.append(r)
        return max(hits)
    def point(a,h=0,lift=0):
        # Space for the waist panels under the leather at the front.
        r = radius(a)+.007+.005*max(0,cos(a))**2+lift
        x,y = r*sin(a), origin.y-r*cos(a)
        return Vector((x,y,level(x,y)+h))
    inv = deform('Hips').inverted()
    hide = bpy.data.materials['WornHide']
    tree = hide.node_tree
    shader = tree.nodes.get('Principled BSDF')
    grain = tree.nodes.new('ShaderNodeTexNoise')
    grain.inputs['Scale'].default_value = 105
    grain.inputs['Detail'].default_value = 3.5
    coord = tree.nodes.new('ShaderNodeTexCoord')
    tree.links.new(coord.outputs['Object'],grain.inputs['Vector'])
    hide_color = tree.nodes.new('ShaderNodeValToRGB')
    for stop, color in zip(hide_color.color_ramp.elements, ((.037,.018,.010,1),(.157,.078,.039,1))):
        stop.color = color
    tree.links.new(grain.outputs['Fac'],hide_color.inputs[0])
    tree.links.new(hide_color.outputs['Color'],shader.inputs['Base Color'])
    relief=tree.nodes.new('ShaderNodeBump')
    relief.inputs['Strength'].default_value=.17
    relief.inputs['Distance'].default_value=.0014
    tree.links.new(grain.outputs['Fac'],relief.inputs['Height'])
    tree.links.new(relief.outputs['Normal'],shader.inputs['Normal'])
    brass = bpy.data.materials['BellBronze']
    dark = bpy.data.materials['RecessPatina']
    def mesh(name,verts,faces,mat):
        m=bpy.data.meshes.new(name)
        m.from_pydata([inv@v for v in verts],[],faces)
        m.materials.append(mat)
        m.update()
        obj=bpy.data.objects.new(name,m)
        bpy.context.scene.collection.objects.link(obj)
        obj.parent=rig
        obj.vertex_groups.new(name='Hips').add(list(range(len(verts))),1,'REPLACE')
        arm=obj.modifiers.new('Hip attachment','ARMATURE')
        arm.object=rig
        return obj
    def ring(name,rows,mat,closed=False):
        n=len(rows[0])
        faces=[(i*n+j,i*n+(j+1)%n,((i+1)%len(rows))*n+(j+1)%n,((i+1)%len(rows))*n+j)
               for i in range(len(rows) if closed else len(rows)-1) for j in range(n)]
        if not closed:
            faces += [tuple(reversed(range(n))),tuple((len(rows)-1)*n+j for j in range(n))]
        return mesh(name,[p for row in rows for p in row],faces,mat)
    section_profile=[(-.023,0),(-.021,.0045),(-.018,.0058),(-.0165,.0035),(-.014,.0047),(.014,.0047),(.0165,.0035),(.018,.0058),(.021,.0045),(.023,0),(.020,-.002),(-.020,-.002)]
    ring('Pelvic girdle | canted worn hide',
         [[point(i*2*pi/100,h,d) for h,d in section_profile] for i in range(100)],hide,True)
    # Frame and pin follow the tangent plane of the front leather.
    a=-.16
    middle=point(a,0,.008)
    tangent=(point(a+.04)-point(a-.04)).normalized()
    up=Vector((0,0,1))
    outward=tangent.cross(up).normalized()
    def place(x,z,depth):
        return middle+tangent*x+up*z+outward*depth
    def wire(name,path,r,mat,closed=False):
        rows=[]
        for i,p in enumerate(path):
            prev=path[(i-1)%len(path)] if closed or i else p
            nxt=path[(i+1)%len(path)] if closed or i<len(path)-1 else p
            along=(nxt-prev).normalized()
            side=outward.cross(along).normalized()
            normal=along.cross(side).normalized()
            rows.append([p+r*(side*cos(j*pi/4)+normal*sin(j*pi/4)) for j in range(8)])
        return ring(name,rows,mat,closed)
    corners=[(-.031,-.018),(-.026,-.026),(.024,-.026),(.032,-.017),(.032,.018),(.026,.026),(-.023,.026),(-.031,.019)]
    wire('Girdle | cast buckle',[place(x,z,.001) for x,z in corners],.0047,brass,True)
    wire('Girdle | buckle tongue',[place(-.028,.002,.002),place(-.003,.002,.009),place(.030,.001,.005)],.003,brass)
    ring('Girdle | leather keeper',[[point(-.58+offset,h,d) for h,d in
         ((-.026,.009),(.026,.009),(.026,.003),(-.026,.003))] for offset in (-.052,.052)],hide)
    for i in range(3):
        p=point(.32+i*.17,0,.0065)
        wire('Girdle | punched eye '+str(i+1),[p+tangent*(.0025*cos(j*pi/6))+up*(.0032*sin(j*pi/6)) for j in range(12)],.0009,dark,True)
    start=point(-.63,-.009,.008)
    rows=[]
    for t,w in ((0,.015),(.13,.016),(.35,.016),(.66,.015),(.90,.014),(1,.0015)):
        c=start+Vector((-.022*t+.013*sin(pi*t),-.021*sin(pi*t)-.009*t,-.183*t))
        rows.append([c+tangent*(sign*w)+outward*d for sign,d in ((-1,0),(1,0),(1,.004),(-1,.004))])
    ring('Girdle | folded leather end',rows,hide)
    # Interpolate the leather's front edge so linen roots sit underneath.
    front=sorted((point(i*pi/200).x,point(i*pi/200).y) for i in range(-91,92))
    def lining(x):
        y=float(np.interp(x,[p[0] for p in front],[p[1] for p in front]))
        return y+.003,level(x,y)+.007
    return lining

