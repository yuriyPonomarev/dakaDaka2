"""Audit rigid solids on the finished triangulated mesh. Returns separate islands and weapon contacts."""
from mathutils.bvhtree import BVHTree
import json
def audit():
    parent=list(range(len(mesh.vertices)))
    def find(i):
        while parent[i]!=i:
            parent[i]=parent[parent[i]];i=parent[i]
        return i
    def union(a,b):parent[find(a)]=find(b)
    for edge in mesh.edges:union(*edge.vertices)
    vtx=[p.co.copy() for p in mesh.vertices]
    tris=[list(p.vertices) for p in mesh.polygons]
    groups={}
    for i,p in enumerate(vtx):groups.setdefault(find(i),[]).append(i)
    keys=[next(iter(m)) for m in weights]
    neg=[];vol={}
    for a,b,c in tris:
        k=find(a)
        vol[k]=vol.get(k,0)+vtx[a].dot(vtx[b].cross(vtx[c]))/6
    def details(g):
        return [keys[g[0]],len(g),*[round(q*1000,2) for q in sum((vtx[i] for i in g),V())/len(g)]]
    for k,g in groups.items():
        if vol[k]<0:neg.append(details(g))
    tree=BVHTree.FromPolygons(vtx,tris,all_triangles=True)
    contacts=set()
    for i,j in tree.overlap(tree):
        a,b=tris[i][0],tris[j][0]
        if keys[a]=='Greatsword':contacts.add(keys[b])
        if i<j:union(a,b)
    sets={}
    for i in range(len(vtx)):sets.setdefault(find(i),[]).append(i)
    report=dict(parts=len(groups),negativeVolumes=neg,contacts=sorted(contacts),clusters=[details(g) for g in sorted(sets.values(),key=len,reverse=True)])
    print(str(report)[:1400],flush=True)
    (proof/(mode+'-contacts.json')).write_text(json.dumps(report,indent=2))
audit()

