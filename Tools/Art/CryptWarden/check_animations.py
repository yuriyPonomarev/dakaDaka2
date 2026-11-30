"""Inspect the armed clips for visible geometric crossings."""
from collections import defaultdict
import json
from pathlib import Path
import sys

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

sys.path.insert(0,str(Path(__file__).resolve().parent))
from animate import ASSETS, NAMES, PROOF, set_action

def collect(scene):
    groups=defaultdict(list)
    for obj in scene.objects:
        if obj.type!='MESH':
            continue
        prefix=obj.name.split(' |')[0]
        names={'AnatomicalSkeleton':'body','Right pauldron':'pauldron','Kettle helm':'helmet','Madder surcoat':'cloth',
               'Madder tabard':'cloth','Waist belt':'belt','Baldric':'baldric'}
        if prefix in names:
            groups[names[prefix]].append(obj)
        elif prefix.startswith('Greave'):
            groups['greaves'].append(obj)
        elif prefix=='Sword' and ('blade' in obj.name or 'guard' in obj.name or 'pommel' in obj.name):
            groups['sword' if 'pommel' not in obj.name else 'pommel'].append(obj)
        elif prefix=='Shield' and any(k in obj.name for k in ('body','rim','crossbar','boss','umbo')):
            groups['shield'].append(obj)
    return groups

def triangles(obj):
    return [tuple(face.vertices) for face in obj.data.polygons]

def surface(objects,graph,topology):
    points, faces, owners = [], [], []
    for obj in objects:
        evaluated=obj.evaluated_get(graph)
        v=np.empty(len(evaluated.data.vertices)*3,np.float32)
        evaluated.data.vertices.foreach_get('co',v)
        matrix=np.array(evaluated.matrix_world)
        offset=len(points)
        points.extend((v.reshape(-1,3)@matrix[:3,:3].T+matrix[:3,3]).tolist())
        faces.extend(tuple(offset+i for i in p) for p in topology[obj])
        owners.extend([obj.name]*len(topology[obj]))
    return BVHTree.FromPolygons(points,faces),np.array(points),faces,owners

def author_key(obj,triangle):
    polygon=obj.data.polygons[triangle]
    dominant=[]
    for index in polygon.vertices:
        groups=obj.data.vertices[index].groups
        if groups:
            dominant.append(obj.vertex_groups[max(groups,key=lambda g:g.weight).group].name)
    return max(set(dominant),key=dominant.count) if dominant else None

bpy.ops.wm.open_mainfile(filepath=str(ASSETS/'CryptWarden-Animated.blend'),use_scripts=False)
scene=bpy.context.scene
rig=bpy.data.objects['Crypt_Warden']
groups=collect(scene)
topology={ob:triangles(ob) for parts in groups.values() for ob in parts}
body=groups['body'][0]
body_regions=[author_key(body,i) for i in range(len(body.data.polygons))]
pairs=[('sword','shield')]+[(p,g) for p in ('sword','shield','pommel') for g in groups if g not in ('sword','shield','pommel')]
pairs+= [('body',g) for g in ('pauldron','cloth','greaves','belt','baldric','helmet')]
step=int(sys.argv[-1]) if '--' in sys.argv else 4
result={}
for name in NAMES:
    action=bpy.data.actions[name]
    set_action(rig,action)
    last=round(action.frame_range[1])
    records=defaultdict(list)
    samples=sorted(set(range(1,last+1,step))|{last})
    for frame in samples:
        scene.frame_set(frame)
        graph=bpy.context.evaluated_depsgraph_get()
        trees={key:surface(objs,graph,topology) for key,objs in groups.items()}
        for a,b in pairs:
            overlaps=trees[a][0].overlap(trees[b][0])
            if {a,b}=={'pommel','body'}:  # separate the hilt's holding hand
                overlaps=[(i,j) for i,j in overlaps if body_regions[j] and not
                          (body_regions[j].startswith(('Hand','Index','Ring','Little','Middle','Thumb')) and body_regions[j].endswith('_R'))]
            if overlaps:
                ids_a,ids_b=zip(*overlaps)
                source=trees[a];target=trees[b]
                record={'frame':frame,'pairs':len(overlaps),'parts':sorted({target[3][j] for j in ids_b})}
                if a=='body' or b=='body':
                    record['body_regions']=sorted(set(body_regions[k] or '?' for k in (ids_a if a=='body' else ids_b)))
                if b in ('cloth','pauldron','belt','baldric','greaves','helmet','body'):
                    record['example_m']=list(np.round(np.mean([target[1][target[2][ids_b[0]][0]],
                                                               source[1][source[2][ids_a[0]][0]]],axis=0),3))
                records[a+'-'+b].append(record)
    result[name]={'frames':last,'samples':len(samples),'hits':records}
    print('CONTACTS',name,'samples',len(samples),
          {p:(len(frames),max(f['pairs'] for f in frames)) for p,frames in records.items()},flush=True)
(PROOF/f'contacts-{step}.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
