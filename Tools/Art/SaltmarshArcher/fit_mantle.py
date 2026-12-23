"""Final fit of the Saltmarsh mantle after BakeSaltmarshArcher. Run from the project root.
Keep the UV atlas, triangle order, cloth grid, bind matrices and torn edge stations.
"""
import re
from pathlib import Path
import numpy as np

path = Path("Assets/Emberdelve/Art/Models/Original/SaltmarshArcher/Cloth/Cloth_Mantle_Cloth.asset")
s = path.read_text()
data = bytearray.fromhex(re.search('_typelessdata: (.*)', s)[1])
bind = np.array([float(v) for v in re.findall(r'e\d\d: ([-.e+\d]+)', s)]).reshape(-1, 4, 4)
assert len(bind) == 106 and len(data) == 390 * 80
verts = np.frombuffer(data, dtype='<f', count=3900).reshape(-1, 10)
uv = np.frombuffer(data, dtype='<f', offset=15600, count=780).reshape(-1, 2)
weights = np.frombuffer(data, dtype='<f', offset=18720).reshape(-1, 8)
bones = weights.view('<i')[:, 4:]
tri = np.frombuffer(bytes.fromhex(re.search('m_IndexBuffer: (.*)', s)[1]), '<u2').reshape(-1, 3)
# Undo the packed atlas transform. U goes from the clasp to the right back edge.
u, t = np.linalg.solve(np.stack([(uv[2]-uv[1])*32, (uv[0]-uv[2])/.08], axis=1), (uv-uv[1]).T).round(3)
for row in np.unique(t):
    u[t == row] -= u[t == row].min()
assert np.allclose([u.min(), u.max(), t.min(), t.max()], [0, 1, 0, 1]) and len(tri) == 666

# Lift the side panel into an open armhole. Inside and outer edge stations in FBX metres.
stations = [
    (0,    (.014,-.15,1.545), (.009,-.187,1.276)),
    (.13,  (-.045,-.145,1.57), (-.078,-.18,1.25)),
    (.23,  (-.074,-.105,1.60), (-.092,-.167,1.442)),
    (.31,  (-.082,-.071,1.618), (-.100,-.124,1.592)),
    (.39,  (-.055,.001,1.619), (-.075,.002,1.670)),
    (.46,  (-.073,.076,1.602), (-.109,.152,1.601)),
    (.55,  (-.075,.136,1.569), (-.18,.248,1.163)),
    (.65,  (-.049,.147,1.547), (-.184,.285,.936)),
    (.78,  (.024,.15,1.55), (-.058,.266,.825)),
    (.91,  (.093,.128,1.545), (.085,.255,.921)),
    (1,    (.127,.088,1.536), (.151,.221,1.105)),
]
def edge(i):
    return np.stack([np.interp(u, [s[0] for s in stations], [s[i][axis] for s in stations])
                     for axis in range(3)], axis=1)

pos = edge(1) + (edge(2)-edge(1))*t[:, None]
fold = (.004+.014*t)*np.cos(2*np.pi*(6.4*u+.26*t))
pos[:, 1] += fold*np.clip((u-.39)*9, -1, 1)
pos[:, 2] += fold*np.maximum(0, 1-abs(u-.39)*9)
for tip, width, depth in [(.065,.012,.04),(.158,.016,.065),(.213,.006,.03),(.511,.01,.04),
                          (.645,.018,.08),(.724,.008,.05),(.835,.018,.09),(.947,.014,.055)]:
    pos[:, 2] += t**6*depth*np.maximum(0, 1-abs(u-tip)/width)
verts[:, :3] = pos
# The collar rides on Chest. Only hanging panels interpolate the three nearest cloth points.
grid = np.linalg.inv(bind[52:])[:, :3, 3]
distance = np.linalg.norm(pos[:, None, :]-grid, axis=2)
near = distance.argsort(axis=1)[:, :3]
blend = np.clip((1.49-pos[:, 2])*1.35, 0, .66) * np.where(u < .39, .24, 1)
influence = 1/(.001+np.take_along_axis(distance, near, 1)**2)
weights[:, 0] = 1-blend
bones[:, 0] = 2
weights[:, 1:4] = blend[:, None]*influence/influence.sum(axis=1)[:, None]
bones[:, 1:4] = near+52
# Unity's clockwise faces and tangent handedness.
a, b, c = tri.T
ab, ac = pos[b]-pos[a], pos[c]-pos[a]
d1, d2 = uv[b]-uv[a], uv[c]-uv[a]
det = (d1[:, 0]*d2[:, 1]-d1[:, 1]*d2[:, 0])[:, None]
def accumulate(values):
    out = np.zeros_like(pos)
    for indices in tri.T:
        np.add.at(out, indices, values)
    return out

def unit(values):
    return values/np.maximum(np.linalg.norm(values, axis=1)[:, None], 1e-10)

normal = unit(accumulate(np.cross(ab, ac)))
tangent = accumulate((ab*d2[:, 1:]-ac*d1[:, 1:])/det)
tangent = unit(tangent-normal*(tangent*normal).sum(axis=1)[:, None])
bitangent = accumulate((ac*d1[:, :1]-ab*d2[:, :1])/det)
verts[:, 3:6], verts[:, 6:9] = normal, tangent
verts[:, 9] = np.sign((np.cross(normal, tangent)*bitangent).sum(axis=1))
assert np.isfinite(verts).all()
s = re.sub('_typelessdata: .*', '_typelessdata: '+data.hex(), s)
# Both mesh and submesh bounds have to include the raised collar.
for label, values in [('Center', (pos.max(0)+pos.min(0))/2), ('Extent', (pos.max(0)-pos.min(0))/2)]:
    bounds = ', '.join(f'{axis}: {val:.8f}' for axis, val in zip('xyz', values))
    s = re.sub(r'(m_'+label+r': )\{[^}]+\}', lambda m: m[1]+'{'+bounds+'}', s)
path.write_text(s, newline='\n')
