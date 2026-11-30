"""Sculpt the keeper's rigidly skinned anatomical landmarks in armature rest space."""
from math import cos, pi, sin

import bmesh
import bpy
from mathutils import Vector


class Surface:
    def __init__(self, mesh, body, ivory):
        self.mesh = mesh
        self.body = body
        self.bone = body.data.materials.find(ivory.name)
        self.dark = body.data.materials.find("EyeSocket")
        self.weights = mesh.verts.layers.deform.verify()
        self.points = {}
        self.new_faces = []

    def vertex(self, owner, position):
        key = (owner, *(round(v, 7) for v in position))
        if key not in self.points:
            vertex = self.mesh.verts.new(position)
            vertex[self.weights][self.body.vertex_groups[owner].index] = 1.
            self.points[key] = vertex
        return self.points[key]

    def face(self, owner, coords, dark=False):
        verts = list(dict.fromkeys(self.vertex(owner, v) for v in coords))
        if len(verts) < 3:
            return
        face = self.mesh.faces.new(verts)
        face.material_index = self.dark if dark else self.bone
        self.new_faces.append(face)

    def bridge(self, owner, row_a, row_b, closed=False, dark=False):
        for i in range(len(row_a) if closed else len(row_a)-1):
            j = (i + 1) % len(row_a)
            self.face(owner, [row_a[i], row_a[j], row_b[j], row_b[i]], dark)

    def rings(self, owner, rows):
        for a, b in zip(rows, rows[1:]):
            self.bridge(owner, a, b, closed=True)
        self.face(owner, rows[0])
        self.face(owner, list(reversed(rows[-1])))


def skull(s):
    # Forehead, brow and zygoma share the socket's boundary. A recessed return
    # wall and buried floor give each orbit depth in both front and oblique views.
    socket = [(.010,.107,1.813),(.028,.105,1.835),(.055,.100,1.835),
              (.074,.085,1.817),(.071,.092,1.794),(.056,.104,1.781),
              (.030,.108,1.783),(.014,.110,1.793)]
    border = [(0,.099,1.820),(.024,.096,1.854),(.062,.082,1.855),
              (.085,.040,1.827),(.086,.062,1.781),(.069,.095,1.765),
              (.032,.106,1.758),(.013,.118,1.775)]
    for sign in (-1, 1):
        def row(points):
            return [Vector((sign*x, -f, z)) for x,f,z in points]
        extent = row(border)
        opening = row(socket)
        cavity = row([(.043 + .83*(x-.043), f-.032, 1.807+.80*(z-1.807))
                      for x, f, z in socket])
        floor = row([(.044 + .66*(x-.043), f-.050, 1.808+.58*(z-1.807))
                     for x, f, z in socket])
        s.bridge("Head", extent, opening, True)
        s.bridge("Head", opening, cavity, True)
        s.bridge("Head", cavity, floor, True, True)
        s.face("Head", floor, True)
        brow = extent[:4] + row([(.087,-.037,1.829),(.059,-.098,1.824),(0,-.115,1.817)])
        temple = [extent[i] for i in (7,6,5,4)] + row([(.079,-.033,1.784),(.053,-.089,1.773),(0,-.102,1.766)])
        upper = row([(0,.070,1.878),(.025,.068,1.880),(.061,.051,1.881),(.081,.011,1.872),
                     (.078,-.047,1.866),(.052,-.097,1.855),(0,-.110,1.854)])
        cap = row([(0,.033,1.907),(.021,.032,1.908),(.041,.018,1.905),(.055,-.008,1.899),
                   (.055,-.043,1.894),(.034,-.073,1.893),(0,-.082,1.892)])
        s.bridge("Head", brow, upper)
        s.bridge("Head", upper, cap)
        for a,b in zip(cap,cap[1:]):
            s.face("Head",[a,b,Vector((0,.023,1.915))])
        s.bridge("Head", brow[3:], temple[3:])
        # Short muzzle slopes under the malar process. The triangular nasal
        # cavity stays open to the lip of the maxilla.
        muzzle = row([(.017,.102,1.747),(.036,.105,1.746),(.055,.087,1.747),(.059,.052,1.750),
                      (.054,-.015,1.750),(.033,-.065,1.742),(0,-.075,1.741)])
        gum = row([(0,.109,1.736),(.034,.101,1.735),(.050,.085,1.737),(.053,.054,1.741),
                   (.045,-.012,1.738),(.021,-.045,1.729),(0,-.050,1.728)])
        s.bridge("Head",temple,muzzle)
        s.bridge("Head",muzzle,gum)
        # Close the two half-shells against the sagittal seam.
        nasal = [extent[0],extent[7],muzzle[0],gum[0]]
        nasal_back = [Vector((0, v.y+.019, v.z)) for v in nasal]
        nasal_back[0], nasal_back[-1] = nasal[0], nasal[-1]
        s.bridge("Head",nasal,nasal_back,dark=True)
        s.face("Head",gum)

    # One continuous U-shaped mandible, rising into the two rami behind the
    # cheekbones. The flattened chin bridges both sides below the mouth gap.
    path = [(.065,.015,1.761,.012,.014),(.064,.030,1.730,.015,.022),
            (.057,.053,1.703,.014,.018),(.041,.083,1.695,.014,.015),
            (.022,.099,1.695,.012,.013),(0,.104,1.694,.013,.013)]
    jaw = path + [(-x,f,z,w,h) for x,f,z,w,h in reversed(path[:-1])]
    rows = []
    for i,(x,f,z,w,h) in enumerate(jaw):
        before,after=jaw[max(0,i-1)],jaw[min(len(jaw)-1,i+1)]
        tangent=Vector((after[0]-before[0],before[1]-after[1],0)).normalized()
        normal=Vector((-tangent.y,tangent.x,0))
        center=Vector((x,-f,z))
        rows.append([center+normal*(w*side)+Vector((0,0,h*up))
                     for side,up in ((-.72,1.0),(.6,.92),(1,.25),(.72,-.74),
                                     (-.10,-1),(-.92,-.56),(-1,.40))])
    s.rings("Head",rows)
    # Each arcade is one scalloped ridge. Shallow grooves separate clusters
    # and retain the dark opening instead of setting a picket of tiny loose teeth.
    for lower in (False,True):
        arcade=[]
        for x in (-.046,-.039,-.033,-.028,-.020,-.016,-.007,0,.011,.016,.026,.031,.039,.046):
            notch = abs(x) in (.039,.028,.016,0,.031)
            forward=(.105 if lower else .112) - .022*(x/.046)**2
            z=(1.714 if lower else 1.729) + .004*(x/.046)**2
            edge = z + ((.004 if notch else .008) if lower else -(.005 if notch else .010))
            root = z + (-.009 if lower else .009)
            arcade.append([(x,-forward+.005,root),(x,-forward-.002,root),
                           (x,-forward-.004,edge),(x,-forward+.004,edge)])
        s.rings("Head",arcade)


def limb(s, name, sign, sections, sides=9):
    # Sections are deliberately offset around the mechanical bone axis.
    rows=[]
    for x,f,z,wx,wy in sections:
        rows.append([(sign*(x+wx*cos(2*pi*i/sides)), -(f+wy*sin(2*pi*i/sides)), z)
                     for i in range(sides)])
    s.rings(name,rows)


def lower_skeleton(s):
    for suffix,sign in (("L",-1),("R",1)):
        # Shallow twisted ilium. Each wing broadens towards a curved crest and
        # has two inclined faces around the iliac fossa.
        outline=[(.091,.025,.965),(.111,.045,1.014),(.166,.023,1.062),
                 (.174,-.004,1.101),(.158,-.043,1.122),(.125,-.069,1.120),
                 (.084,-.073,1.093),(.066,-.063,1.054),(.082,-.035,1.012)]
        front=[Vector((sign*x,-f,z)) for x,f,z in outline]
        back=[v+Vector((-sign*.008,.017,-.004)) for v in front]
        basin=Vector((sign*.122,.003,1.057))
        crest=Vector((sign*.113,.036,1.067))
        s.bridge("Hips",front,back,True)
        for i in range(len(front)):
            n=(i+1)%len(front)
            s.face("Hips",[front[i],front[n],basin])
            s.face("Hips",[back[n],back[i],crest])

        thigh="Thigh"+suffix
        shin="Shin"+suffix
        # Femoral neck, trochanter and forward-curved shaft. Widen gradually
        # into the distal condyles; the pair of lobes shows in silhouette.
        limb(s,thigh,sign,[(.105,.000,.974,.021,.022),(.113,.001,.957,.027,.027),
                            (.141,-.010,.939,.034,.030),(.146,-.011,.915,.043,.032),
                            (.144,-.005,.888,.035,.029),(.137,.011,.829,.026,.023),
                            (.128,.030,.716,.022,.023),(.129,.034,.647,.024,.024),
                            (.135,.027,.578,.031,.030),(.138,.022,.550,.040,.035),
                            (.140,.019,.532,.043,.032),(.140,.019,.517,.035,.025)])
        for offset,zshift in ((-.021,-.003),(.021,.003)):
            limb(s,thigh,sign,[(.140+offset,.020,.545+zshift,.020,.025),
                                (.140+offset,.014,.527+zshift,.026,.032),
                                (.140+offset,.013,.513+zshift,.024,.029),
                                (.140+offset,.016,.506+zshift,.014,.020)],7)
        # Broad tibial plateau, palpable anterior crest, medial ankle.
        limb(s,shin,sign,[(.140,.023,.512,.039,.031),(.138,.021,.498,.042,.034),
                           (.136,.019,.474,.035,.032),(.133,.016,.449,.028,.025),
                           (.132,.009,.404,.024,.023),(.131,-.006,.310,.017,.018),
                           (.130,-.022,.197,.016,.016),(.133,-.029,.135,.022,.021),
                           (.130,-.026,.112,.028,.023),(.123,-.024,.098,.020,.016)],8)
        limb(s,shin,sign,[(.166,.001,.496,.012,.013),(.176,-.001,.480,.017,.016),
                           (.174,-.005,.464,.012,.012),(.164,-.016,.386,.008,.010),
                           (.153,-.032,.264,.007,.008),(.155,-.044,.151,.009,.010),
                           (.160,-.041,.119,.013,.015),(.161,-.041,.100,.012,.012),
                           (.160,-.040,.094,.008,.008)],7)
        # Patella is triangular from the front and wedge-shaped in profile.
        limb(s,shin,sign,[(.136,.046,.551,.012,.009),(.141,.052,.542,.025,.013),
                           (.141,.056,.529,.029,.017),(.139,.055,.513,.024,.015),
                           (.137,.049,.498,.016,.009),(.135,.045,.491,.008,.006)],7)


def sculpt(body, rig, ivory):
    mesh=bmesh.new()
    mesh.from_mesh(body.data)
    weights=mesh.verts.layers.deform.verify()
    replace={'Head','ThighL','ThighR','ShinL','ShinR'}
    original=[v for v in mesh.verts if any(body.vertex_groups[i].name in replace
                                            for i in v[weights].keys())]
    bmesh.ops.delete(mesh,geom=original,context='VERTS')
    # Keep the pubic arch and sacrum. Remove just the old disconnected wings.
    unvisited=set(v for v in mesh.verts if any(body.vertex_groups[i].name=='Hips'
                                               for i in v[weights].keys()))
    wings=[]
    while unvisited:
        todo=[unvisited.pop()]
        island=[]
        while todo:
            v=todo.pop()
            island.append(v)
            for edge in v.link_edges:
                other=edge.other_vert(v)
                if other in unvisited:
                    unvisited.remove(other)
                    todo.append(other)
        if min(v.co.z for v in island)>.93 and max(v.co.z for v in island)>1.10:
            if min(v.co.x for v in island)>0 or max(v.co.x for v in island)<0:
                wings.extend(island)
    bmesh.ops.delete(mesh,geom=wings,context='VERTS')
    surface=Surface(mesh,body,ivory)
    if surface.bone<0 or surface.dark<0:
        raise ValueError('Anatomy requires AgedBone and EyeSocket material slots')
    skull(surface)
    lower_skeleton(surface)
    bmesh.ops.recalc_face_normals(mesh,faces=surface.new_faces)
    bmesh.ops.triangulate(mesh,faces=surface.new_faces)
    mesh.to_mesh(body.data)
    mesh.free()
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active=body
    body.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=.73,island_margin=.006)
    bpy.ops.object.mode_set(mode='OBJECT')
