"""Generate roadside chapel props in metres with Blender 4.3.
Run from project root: blender -b --factory-startup -P Tools/art/chapel.py
"""
from math import cos, sin, tau
from pathlib import Path
import bpy
import bmesh

OUT = Path(__file__).resolve().parents[2] / "Assets/Resources/Props"
STONE, DARK, BRONZE = range(3)


class Carving:
    def __init__(self):
        self.bm = bmesh.new()

    def solid(self, bottom, top, material):
        """Join matching perimeter loops. Closed pieces keep their own chipped edges."""
        a, b = ([self.bm.verts.new(p) for p in ring] for ring in (bottom, top))
        faces = [a[::-1], b]
        for i in range(len(a)):
            faces.append([a[i-1], a[i], b[i], b[i-1]])
        for f in faces:
            self.bm.faces.new(f).material_index = material

    def slab(self, z0, z1, width, depth, material=STONE, chamfer=.04, x=0, y=0):
        w, d = width/2, depth/2
        e = min(chamfer, w*.6, d*.6)
        profile = [(w-e, d), (-w+e, d), (-w, d-e), (-w, -d+e),
                   (-w+e, -d), (w-e, -d), (w, -d+e), (w, d-e)]
        self.solid(*[[(x+u, y+v, z) for u, v in profile] for z in (z0, z1)], material)

    def relief(self, profile, y, depth, material):
        self.solid(*[[(x, v, z) for x, z in profile] for v in (y-depth/2, y+depth/2)], material)

    def seal(self, y, z, r):
        # Raised lozenge inside the split sun, repeated on the stele and altar.
        for i in range(16):
            def point(step, radius):
                t = step*tau/16
                return r*radius*cos(t), z+r*radius*sin(t)
            self.relief([point(i, .75), point(i, 1), point(i+1, 1), point(i+1, .75)],
                        y, r*.18, BRONZE)
            if i % 2 == 0:
                self.relief([point(i-.32, 1.04), point(i, 1.55 if i%4 == 0 else 1.28),
                             point(i+.32, 1.04)], y, r*.16, BRONZE)
        self.relief([(-.32*r, z), (0, z+.65*r), (.32*r, z), (0, z-.65*r)], y, r*.3, BRONZE)

    def drum(self, z0, z1, radius, material, broken=False):
        def loop(z, fracture):
            points = []
            for i in range(24):
                t = i*tau/24
                r = radius * (1 if material != STONE or i%2 else .94)
                h = z
                if fracture:
                    h -= .39*(1+cos(t)) + .065*(1-cos(7*t))
                    if i in (3, 10, 17): h -= .19
                points.append((r*cos(t), r*sin(t), h))
            return points
        self.solid(loop(z0, False), loop(z1, broken), material)

    def export(self, name):
        bpy.ops.object.select_all(action="DESELECT")
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts)>4])
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        for mat in ("ChapelStone", "ChapelBasalt", "ChapelBronze"):
            mesh.materials.append(bpy.data.materials[mat])
        # Soften silhouette edges without smoothing across the carved panels.
        bevel = obj.modifiers.new("Edge wear", 'BEVEL')
        bevel.width = .012
        bevel.segments = 1
        bevel.limit_method = 'ANGLE'
        bevel.angle_limit = .36
        bpy.ops.object.modifier_apply(modifier=bevel.name)
        mesh = obj.data
        uv = mesh.uv_layers.new(name="Stone")
        for f in mesh.polygons:
            axis = max(range(3), key=lambda i: abs(f.normal[i]))
            a, b = ((1, 2), (0, 2), (0, 1))[axis]
            for k in f.loop_indices:
                p = mesh.vertices[mesh.loops[k].vertex_index].co
                uv.data[k].uv = p[a]/2, p[b]/2
        mesh.calc_loop_triangles()
        assert all(t.area > 1e-10 for t in mesh.loop_triangles)
        print(name, tuple(round(d, 3) for d in obj.dimensions), len(mesh.loop_triangles))
        bpy.ops.export_scene.fbx(filepath=str(OUT/(name+".fbx")), use_selection=True,
                                 object_types={'MESH'}, bake_anim=False, mesh_smooth_type='FACE',
                                 axis_forward='-Z', axis_up='Y')


def stele():
    m = Carving()
    m.slab(0, .15, .66, .42, DARK)
    m.slab(.14, .26, .6, .36)
    m.relief([(-.26,.24),(.26,.24),(.26,1.31),(.19,1.38),(.16,1.54),
              (0,1.7),(-.19,1.54),(-.21,1.42),(-.26,1.32)], 0, .235, STONE)
    m.slab(.27,.34,.55,.27,DARK)
    for sign in (-1, 1):
        m.relief([(-.19,.41),(.19,.41),(.19,1.26),(0,1.49),(-.19,1.26)], sign*.122,.026,DARK)
        m.seal(sign*.14,1.15,.12)
        for i,w in enumerate((.21,.26,.18)):
            m.slab(.62+i*.071,.642+i*.071,w,.02,STONE,y=sign*.137)
    m.export("ChapelStele")


def column():
    m = Carving()
    m.slab(0,.15,.78,.78,DARK,.12)
    m.slab(.14,.28,.7,.7,STONE,.12)
    for a,b,r,mat in [( .27,.41,.35,DARK),(.4,.47,.33,STONE),(.46,.51,.31,BRONZE),
                      (.50,1.32,.30,STONE),(1.31,1.38,.29,DARK),(1.37,2.38,.294,STONE),
                      (2.37,2.49,.31,DARK),(2.42,2.46,.32,BRONZE),(2.48,2.55,.30,STONE)]:
        m.drum(a,b,r,mat)
    m.drum(2.54,3.8,.282,STONE,True)
    m.export("ChapelColumn")


def altar():
    m = Carving()
    for a,b,w,d,mat in [(0,.18,3.5,2,DARK),(.17,.34,3.33,1.85,STONE),
                        (.33,.47,3.1,1.66,DARK),(.46,1.53,2.92,1.47,STONE),
                        (1.52,1.64,3.1,1.68,DARK),(1.63,1.72,3.21,1.77,BRONZE),
                        (1.71,1.96,3.5,2,STONE),(1.95,2,3.25,1.76,DARK)]:
        m.slab(a,b,w,d,mat,.13)
    for sign in (-1,1):
        m.slab(.48,1.51,1.08,.12,DARK,y=sign*.78)
        m.seal(sign*.851,1,.32)
        for side in (-1,1):
            for x in (.78,1.17):
                x *= side
                m.relief([(x-.14,.54),(x+.14,.54),(x+.14,1.22),(x,1.43),(x-.14,1.22)],
                         sign*.745,.075,DARK)
                m.slab(.66,1.17,.045,.04,BRONZE,y=sign*.79,x=x)
            m.slab(.45,1.55,.21,.23,DARK,x=side*1.38,y=sign*.68)
            m.slab(1.34,1.42,.24,.26,BRONZE,x=side*1.38,y=sign*.68)
    m.export("ChapelAltar")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for name,color in [('ChapelStone',(.43,.42,.39)),('ChapelBasalt',(.105,.128,.139)),
                       ('ChapelBronze',(.51,.28,.095))]:
        bpy.data.materials.new(name).diffuse_color = (*color,1)
    stele()
    column()
    altar()
