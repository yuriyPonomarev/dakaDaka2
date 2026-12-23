"""Rebake the v4 Oathbroken Knight after fit_marrow, retaining original blade samples.

Blender in the project root: Tools/Art/AssetPipeline/Invoke-Blender.ps1
Tools/Art/OathbrokenKnight/guard_pose.py --apply
"""
import hashlib
import json
import math
from pathlib import Path
import sys
import tempfile

import numpy as np
from mathutils import Euler, Matrix, Vector

sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'SkeletonMotion'))
import fit_marrow as fm

model = fm.fbx('OathbrokenKnight')
old_hash = hashlib.sha256(model.read_bytes()).hexdigest()
source_hash = '330a4f180709241bb4270297ee6b2bfc8babca9c77cedee3707810d068974b1f'
if old_hash == source_hash:
    root, version, body, clusters = fm.read(model)
else:
    # Recreate the migrated source in memory on a verification run. Do not
    # run fit_marrow.convert, which would also check unrelated costumes.
    import subprocess
    with tempfile.TemporaryDirectory() as tmp:
        base = Path(tmp)/'source.fbx'
        base.write_bytes(subprocess.check_output(['git','cat-file','blob',fm.base+':'+model.as_posix()]))
        root, version, body, clusters = fm.read(base)
    palette = json.loads(Path(fm.__file__).with_name('roster_uv.json').read_text())
    fm.update('OathbrokenKnight',body,clusters,fm.anatomy(),palette['OathbrokenKnight'])
objects = {o.props[0]: o for o in fm.get(root,'Objects').elems}
curves = {}
parents = {}
layers = {}
targets = {}
links = [c.props[1:] for c in fm.get(root,'Connections').elems]
for a,b,*extra in links:
    if a not in objects or b not in objects:
        continue
    child, parent = objects[a], objects[b]
    if child.id == parent.id == b'Model':
        parents[fm.title(child)] = fm.title(parent)
    elif child.id == b'AnimationCurveNode':
        if parent.id == b'AnimationLayer':
            layers[a] = fm.title(parent).split('|')[-1]
        elif parent.id == b'Model':
            targets[a] = fm.title(parent)
for a,b,*extra in links:
    if a in objects and objects[a].id == b'AnimationCurve' and b in targets:
        group = curves.setdefault(layers[b],{}).setdefault(targets[b],{})
        axes = group.setdefault(fm.title(objects[b]),{})
        axes[extra[0][-1]-ord('X')] = fm.val(objects[a],'KeyValueFloat')


def pose(clip,frame):
    """Y up in the FBX. The trail is independently scaled and never edited."""
    result = {}
    def matrix(key):
        if key not in result:
            cs = curves[clip][key]
            xyz = lambda chan: tuple(cs[chan][i][frame] for i in range(3))
            if not key.startswith('Trail_'):
                assert np.allclose(xyz('S'),1,atol=.00001),key
            local = Euler(tuple(map(math.radians,xyz('R')))).to_matrix().to_4x4()
            local.translation = xyz('T')
            result[key] = matrix(parents[key])@local if key in parents else local
        return result[key]
    for key in clusters:
        if not key.startswith('Trail_'):
            matrix(key)
    return result


def write(clip,frame,after):
    for k in changed:
        cs = curves[clip][k]
        local = after[parents[k]].inverted() @ after[k]
        prev = Euler(tuple(math.radians(cs['R'][i][max(0,frame-1)]) for i in range(3)))
        rot = local.to_euler('XYZ',prev)
        for i in range(3):
            cs['R'][i][frame] = math.degrees(rot[i])
            if k in ('Chest','Head','SwordSocket'):
                cs['T'][i][frame] = local.translation[i]
            else:
                assert abs(cs['T'][i][frame]-local.translation[i]) < .00001,(clip,frame,k,i)


def align(old,start,delta,aim):
    new = delta.rotation_difference(aim).to_matrix().to_4x4() @ old
    new.translation = start
    return new


def smooth(x):
    t = min(1,max(0,x))
    return t*t*(3-2*t)


def ring(start,sign,length):
    # A chord tangent to the grip, accounting for the thickness of the phalanx.
    radius = math.hypot(start.x,start.y)
    angle = math.atan2(start.y,start.x) + sign*math.acos(min(1,.026/radius))
    return Vector((-sign*math.sin(angle),sign*math.cos(angle),0))*length


ref = pose('Idle',0)
blade = ref['BladeBase'].translation
z = (ref['BladeTip'].translation-blade).normalized()
y = z.cross(ref['Hand_R'].translation-blade).normalized()
handle = Matrix((y.cross(z),y,z)).transposed().to_4x4()
handle.translation = blade
grips = {}
changed = ['Chest','Head','SwordSocket']
for side in ('_L','_R'):
    # Map the metacarpal row along the hilt; keep knuckles and thumbs clear
    # of the guard and wrap the two hands from opposite sides.
    right = side == '_R'
    joint = lambda k: ref[k+side].translation
    middle = joint('Middle1')
    z = (joint('Index1')-joint('Little1')).normalized()
    x = (joint('Hand')-middle).cross(z).normalized()
    basis = Matrix([x,z.cross(x),z]).to_4x4()
    wrist = Matrix.Rotation(math.radians(-90 if right else 180),4,'Z') @ basis
    wrist.translation = Vector((.008,.034,-.078) if right else (-.034,-.008,-.215))-wrist.to_3x3()@middle
    wrist = Matrix.Rotation(math.radians(-15 if right else 15),4,'Z') @ wrist
    grips['Hand'+side] = wrist @ ref['Hand'+side]
    changed.extend(part+side for part in ('Shoulder','UpperArm','LowerArm','Hand'))
    for digit in ('Index','Middle','Ring','Little','Thumb'):
        pos = wrist @ joint(digit+'1')
        thumb = digit == 'Thumb'
        count = 2 if thumb else 3
        for n in range(1,count+1):
            k = digit+str(n)+side
            phalanx = wrist @ ref[k]
            if n < count:
                d = wrist @ joint(digit+str(n+1))-phalanx.translation
            else:
                d = phalanx.to_3x3().col[1]*.022
            if thumb and n == 1:
                aim = (Vector((.025,-.017,-.053) if right else (.019,-.022,-.185))-pos).normalized()*d.length
            else:
                aim = ring(pos,1 if right != thumb else -1,d.length)
            grips[k] = align(phalanx,pos,d,aim)
            pos += aim
            changed.append(k)


def arm(before,after,side,wrist):
    sh,u,l,w = [k+side for k in ('Shoulder','UpperArm','LowerArm','Hand')]
    origin,upper,lower,hand = [before[k].translation for k in (sh,u,l,w)]
    a,b = (lower-upper).length,(hand-lower).length
    torso = after['Chest'] @ before['Chest'].inverted()
    center = torso @ origin
    wish = torso @ upper
    to_hand = wrist-center
    clavicle = wish-center
    c = clavicle.length
    # Follow the ribcage until extension runs out. Then rotate the clavicle
    # towards the grip, keeping the humerus and forearm rigid.
    minimum = max(0.,to_hand.length-c)
    reach = min(a+b-.0003,max(minimum+.0001, a+b-.010))
    assert minimum < a+b-.0004
    d = (wrist-(center+clavicle)).length
    if d > reach:
        axis = to_hand.normalized()
        pole = clavicle-axis*clavicle.dot(axis)
        along = (c*c+to_hand.length_squared-reach*reach)/(2*to_hand.length)
        clavicle = axis*along+pole.normalized()*math.sqrt(max(0,c*c-along*along))
    start = center+clavicle
    after[sh] = align(torso@before[sh],center,wish-(torso@origin),clavicle)
    d = (wrist-start).length
    axis = (wrist-start).normalized()
    pole = (lower-upper)-(hand-upper)*(lower-upper).dot(hand-upper)/(hand-upper).length_squared
    pole = (hand-upper).rotation_difference(axis) @ pole
    along = (a*a+d*d-b*b)/(2*d)
    elbow = start+axis*along+pole.normalized()*math.sqrt(max(0,a*a-along*along))
    after[u] = align(before[u],start,lower-upper,elbow-start)
    after[l] = align(before[l],elbow,hand-lower,wrist-elbow)



def solve(clip,i,count,before):
    result = before.copy()
    chest = before['Chest']
    # Preserve the shape of the ribcage and helmet. Open the pelvis-to-plate
    # and gorget-to-helmet clearances without scaling any armor or bones.
    lift = before['Spine'].to_3x3().col[1]*.052
    chest_up = chest.to_3x3().col[1]
    straighten = Matrix.Rotation(math.radians(-8),4,chest.to_3x3().col[0])
    result['Chest'] = straighten @ chest
    result['Chest'].translation = chest.translation+lift
    torso = result['Chest'] @ chest.inverted()
    result['Neck'] = torso @ before['Neck']
    result['Head'] = Matrix.Rotation(math.radians(-5),4,before['Head'].to_3x3().col[0]) @ before['Head']
    result['Head'].translation = torso @ before['Head'].translation + chest_up*.058
    frame = before['Hand_R'] @ ref['Hand_R'].inverted() @ handle
    for k,grip in grips.items():
        result[k] = frame @ grip
        if k.endswith('_L') and clip == 'Hit':
            # Let go for the original stagger. Blend the phalanges locally
            # so their lengths stay constant even with a quickly moving palm.
            blend = 1-smooth(min(i,count-1-i)/8)
            if k == 'Hand_L':
                result[k] = before[k].lerp(result[k],blend)
                result[k].translation = before[k].translation + blend*(
                    frame.to_3x3() @ (grip.translation - handle.inverted() @ ref[k].translation))
            else:
                p = parents[k]
                relaxed = before[p].inverted() @ before[k]
                clenched = grips[p].inverted() @ grip
                result[k] = result[p] @ relaxed.lerp(clenched,blend)
    for side in ('_L','_R'):
        arm(before,result,side,result['Hand'+side].translation)
    return result

summary = {}
for clip,data in curves.items():
    count = len(data['Hips']['T'][0])
    if clip == 'Death':
        # The fall uses its own loose weapon track and floor contacts.
        summary[clip] = {'frames':count,'unchanged':True}
        continue
    blade_error, wrist_error, posture = [], [], []
    for i in range(count):
        raw = pose(clip,i)
        new = solve(clip,i,count,raw)
        write(clip,i,new)
        check = pose(clip,i)
        for k in ('BladeBase','BladeTip'):
            blade_error.append((raw[k].translation-check[k].translation).length)
        if clip != 'Hit':
            local = check['Hand_R'].inverted() @ check['Hand_L']
            target = grips['Hand_R'].inverted() @ grips['Hand_L']
            wrist_error.append((local.translation-target.translation).length)
        if not i:
            for m in (raw,check):
                posture.append({k:round(m[k].translation.y,4) for k in ('Hips','Chest','Neck','Head')})
    summary[clip] = dict(frames=count,blade_error_mm=max(blade_error)*1000,
                         hand_drift_mm=max(wrist_error)*1000 if wrist_error else None,
                         first_frame_height_m_before_after=posture)
    print(clip,summary[clip])
    assert max(blade_error)<.00001
    assert not wrist_error or max(wrist_error)<.00001

with tempfile.TemporaryDirectory() as folder:
    output = Path(folder)/'guard.fbx'
    with fm.encode_bin.FBXElem.enable_multithreading_cm():
        tree = fm.encode(root)
    fm.encode_bin.write(str(output),tree,version)
    check,_,_,_ = fm.read(output)
    assert fm.get(root,'Objects') == fm.get(check,'Objects')
    assert fm.get(root,'Connections') == fm.get(check,'Connections')
    payload = output.read_bytes()
    if model.read_bytes() == payload:
        print('Verified',model)
    elif old_hash != source_hash or hashlib.sha256(model.read_bytes()).hexdigest() != source_hash:
        raise ValueError(f'Unexpected changes in {model}, leaving it intact')
    elif '--apply' in sys.argv:
        model.write_bytes(payload)
        print('Updated',model)
    if '--report' in sys.argv:
        report = Path(sys.argv[sys.argv.index('--report')+1])
        report.parent.mkdir(parents=True,exist_ok=True)
        report.write_text(json.dumps(summary,indent=2)+'\n')
