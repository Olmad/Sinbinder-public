"""Blender -b --python Tools/art/bandits.py -- --out Assets/Resources/Wear/Living

Rigid wardrobe pieces, modelled in the Living bind pose (height 1, facing -Y).
Reuse the wardrobe exporter so bone pivots and file units match existing gear.
"""
import argparse
from math import cos, sin, tau
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Assets/Scripts/Tools/blender"))
from wear import Item, build, export, box, sphere, tube
from mathutils import Vector

RED = ("Cloth Madder", (.32, .043, .025, 1))
WINE = ("Cloth Wine", (.136, .015, .012, 1))
GOLD = ("Brass", (.63, .34, .095, 1))
HIDE = ("Leather Russet", (.118, .046, .022, 1))
EDGE = ("Leather Edge", (.274, .124, .045, 1))
FELT = ("Cloth Pine", (.036, .081, .074, 1))


def loops(b, rows, bone, mats, count=24, capped=False):
    """Sweep a closed cross section around the head or waist, outside first."""
    verts = [row(tau * i / count) for row in rows for i in range(count)]
    faces = []
    for r in range(len(rows) - int(capped)):
        lower, upper = r * count, (r + 1) % len(rows) * count
        for i in range(count):
            j = (i + 1) % count
            faces.append((lower+i, lower+j, upper+j, upper+i))
    materials = [m for m in mats for _ in range(count)]
    if capped:
        faces.extend([list(reversed(range(count))), list(range(len(verts)-count, len(verts)))])
        materials.extend([mats[0], mats[-1]])
    assert len(faces) == len(materials)
    b.add(verts, faces, bone, materials)


def oval(x, y, z, cy=.012, tilt=0, dx=0):
    return lambda a: (dx+x*sin(a), cy-y*cos(a), z+tilt*sin(a))


def stud(b, at, bone, mat=2, radius=.003):
    b.add(*sphere(at, radius, segs=8, rings=5), bone, mat, True)


def mask(b):
    # The raised seam covers the nose, dips below each eye, then ties at the nape.
    def fold(t, puff):
        def point(a):
            front = max(0, cos(a))
            top = .909 + .009*front**24 - .007*sin(a)**2
            hem = .874 - .062*front**5 + .007*sin(a)
            ripple = puff + .002*cos(6*a + 4*t)
            x = (.055 + ripple) * sin(a) + .008*(1-t)*front**3
            y = .005 - (.075 + ripple + .011*front**8 + .004*(1-t))*cos(a)
            return (x, y, hem + (top-hem)*t)
        return point
    loops(b, [fold(t, p) for t, p in ((0,0),(.09,.002),(.41,.005),(.47,.001),
          (.73,.005),(.83,.002),(.90,.005),(1,.004),(1,-.002),(0,-.004))],
          "Head", [1,0,1,0,1,0,0,1,1,1], 32)
    # Three diagonal tally stitches on the front.
    for i in range(3):
        x = (i-1)*.008
        b.add(*tube((x-.002,-.087,.861), (x+.002,-.088,.874), .0013,.0013,6), "Head", 2)


def kerchief(b):
    loops(b, [oval(*row) for row in [
        (.056,.075,.941,.013,-.006),(.060,.079,.951,.013,-.004),
        (.057,.076,.956),(.061,.079,.967,.013,.004),(.056,.070,.983),
        (.042,.055,1.001,.018,.002,.006),(.018,.030,1.009,.020,0,.011),
        (.002,.003,1.011,.020,0,.011)]],
        "Head", [1,0,1,0,0,0,0], capped=True)
    knot = (-.049,.058,.952)
    b.add(*sphere(knot,.017,segs=12,rings=6), "Head", 1)
    for end, mat in [((-.107,.111,.875),0),((-.070,.139,.907),1)]:
        b.add(*tube(knot,end,.011,.004,5), "Head",mat)


def cap(b):
    # Slouched crown with an upturned leather rim and a brass pin.
    loops(b, [oval(*row) for row in [
        (.059,.077,.945,.012,-.008),(.067,.082,.953,.012,-.008),
        (.071,.085,.974,.012,-.009),(.066,.081,.979,.012,-.009),
        (.062,.079,.973,.012,-.008),(.080,.088,.998,.022,-.013,.009),
        (.074,.074,1.017,.027,-.015,.017),(.036,.054,1.034,.035,-.009,.021),
        (.003,.005,1.036,.033,0,.022)]],
        "Head", [1,1,2,1,0,0,0,0], capped=True)
    stud(b,(.041,-.055,.961),"Head",2,.009)
    # Two cut feathers tucked under the pin.
    for tip in [(.114,-.013,1.064),(.124,.010,1.020)]:
        root = Vector((.041,-.055,.961))
        axis = Vector(tip)-root
        b.add(*tube(root,tip,.0025,.0006,6), "Head",2)
        for i in range(7):
            t = .16 + .10*i
            for sign in (-1,1):
                edge = root + axis*(t+.21) + Vector((-.7,0,.7))*sign*(.014*sin(t*3.6))
                b.add(*tube(root+axis*t,edge,.005,.001,5), "Head",3)


def harness(b):
    # Strap across chest and back with a riveted buckle.
    path = [(-.087,-.044,.625),(-.057,-.068,.667),(-.021,-.074,.710),
            (.020,-.075,.756),(.056,-.066,.797),(.075,-.043,.830),
            (.078,.004,.849),(.072,.050,.837),(.054,.078,.796),
            (-.014,.080,.714),(-.065,.070,.661),(-.090,.043,.625),(-.098,0,.618)]
    verts, faces, mats = [], [], []
    for i, p in enumerate(path):
        tangent = (Vector(path[(i+1)%len(path)])-Vector(path[i-1])).normalized()
        width = Vector((.77,0,-.64))
        normal = tangent.cross(width).normalized()
        across = normal.cross(tangent)
        for w, d in ((-1,-1),(1,-1),(1,1),(-1,1)):
            verts.append(Vector(p) + across*(.014*w) + normal*(.004*d))
        for j in range(4):
            k = (j+1)%4
            a, c = 4*i, 4*((i+1)%len(path))
            faces.append((a+j,a+k,c+k,c+j))
            mats.append(j%2)
    b.add(verts,faces,"Chest",mats)
    u, v = Vector((.75,0,-.66)), Vector((.66,0,.75))
    p = Vector((.003,-.081,.737))
    for sign in (-1,1):
        for x,y in [(u,v),(v,u)]:
            q = p+x*(sign*.016)
            b.add(*tube(q-y*.017,q+y*.017,.0026,.0026,6),"Chest",2)
        stud(b,p+v*(sign*.029),"Chest")
    for x,z in [(-.038,.690),(.043,.781)]:
        stud(b,(x,-.074,z),"Chest")


def sash(b):
    loops(b,[oval(*row) for row in [
        (.100,.077,.550,.004,-.010),(.106,.079,.561,.004,-.009),
        (.102,.076,.569,.004,-.006),(.104,.080,.584,.004,.002),
        (.097,.076,.599,.004,.009),(.085,.061,.599,.004,.009),
        (.085,.060,.550,.004,-.010)]],"Hips",[1,0,0,1,1,1,1])
    # Coin purse on the opposite side to the stowed blade.
    b.add(*sphere((-.077,-.055,.540),.033,(1,.68,1.06),12,8), "Hips",3)
    b.add(*box((-.077,-.073,.552),(.053,.014,.025)), "Hips",4)
    stud(b,(-.077,-.082,.546),"Hips",2,.005)
    for i in (-1,1):
        b.add(*box((i*.018,-.077,.574),(.005,.007,.035)),"Hips",2)
        b.add(*box((0,-.077,.574+i*.015),(.036,.007,.005)),"Hips",2)


ITEMS = [
    Item("BanditMask", "Head", mask, [RED,WINE,GOLD]),
    Item("BanditKerchief", "Head", kerchief, [RED,WINE]),
    Item("BanditCap", "Head", cap, [FELT,HIDE,GOLD,RED]),
    Item("BanditHarness", "Chest", harness, [HIDE,EDGE,GOLD]),
    Item("BanditSash", "Hips", sash, [RED,WINE,GOLD,HIDE,EDGE]),
]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    for item in ITEMS:
        obj = build(item)
        assert not obj.data.validate() and all(p.area > 1e-10 for p in obj.data.polygons)
        print(item.name, sum(len(p.vertices)-2 for p in obj.data.polygons), "triangles")
        export(args.out.resolve() / (item.name + ".fbx"))
