"""Evaluate mount speeds and the joins that share an authored stance on the baked rig."""
import json
from math import degrees
from pathlib import Path
import sys
import bpy
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from original_motion import OUT, PROOF, TAKES, LOOPS, set_action

bpy.ops.wm.open_mainfile(filepath=str(OUT.with_suffix('.blend')),use_scripts=False)
sc=bpy.context.scene
rig=sc.objects['Crypt_Warden']
sockets=['SwordSocket','ShieldSocket']
def pose():
    return [rig.matrix_world @ b.matrix for b in rig.pose.bones]
def distances(a,b):
    return {'meters':max((x.translation-y.translation).length for x,y in zip(a,b)),
            'degrees':max(degrees(x.to_quaternion().rotation_difference(y.to_quaternion()).angle) % 360 for x,y in zip(a,b))}
ends={}
report={}
for name in TAKES:
    action=bpy.data.actions[name]
    set_action(rig,action)
    start=pose()
    prior=None
    peaks=[(0,0) for _ in sockets]
    for f in range(1,round(action.frame_range[1])+1):
        sc.frame_set(f)
        rotations=[sc.objects[key].matrix_world.to_quaternion() for key in sockets]
        if prior:
            for i,(before,after) in enumerate(zip(prior,rotations)):
                deg=degrees(before.rotation_difference(after).angle)
                peaks[i]=max(peaks[i],(min(deg,360-deg),f))
        prior=rotations
    ends[name]=start,pose()
    report[name]={'maximum_mount_degrees_per_frame':dict(zip(sockets,peaks))}
joins=[(n,n) for n in LOOPS]
joins += [('Idle','Alert'),('Alert','Ready'),('Ready','BlockRaise'),('BlockRaise','BlockHold'),
          ('BlockHold','BlockImpact'),('BlockImpact','BlockHold'),('BlockHold','BlockLower'),('BlockLower','Ready'),
          ('Ready','Death'),('Death','Dead')]
for n in ('Attack_Sweep','Attack_Overhead','Hit'):
    joins.extend([('Ready',n),(n,'Ready')])
for a,b in joins:
    err=distances(ends[a][1],ends[b][0])
    assert err['meters']<.0005,(a,b,err)
    assert err['degrees']<.15,(a,b,err)
report['matched_joins']=len(joins)
(PROOF/'continuity.json').write_text(json.dumps(report,indent=2))
for n in TAKES:
    print(n,report[n],flush=True)
