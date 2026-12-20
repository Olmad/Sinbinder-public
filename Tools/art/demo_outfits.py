"""blender -b --python Tools/art/demo_outfits.py -- --out Assets/Resources/Wear

Rigid pieces in the Living/Skeleton rest frames. The apron skirt is for the
stationary village idle only. No armatures, clips or existing FBX are replaced.
"""
import argparse
from math import cos, sin, tau
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from bandits import Item, build, export, loops, oval, stud, tube, box, sphere, GOLD, HIDE

TEAL = ("Cloth Sea", (.025, .146, .155, 1))
STEEL = ("Iron Blue", (.09, .133, .18, 1))
IVORY = ("Cloth Salt", (.82, .73, .51, 1))
BRONZE = ("Brass Old", (.39, .186, .049, 1))
FADED = ("Cloth Dusk", (.102, .065, .136, 1))
DARK = ("Cloth Ash", (.042, .027, .046, 1))
RUST = ("Cloth Ochre", (.62, .201, .038, 1))
LINEN = ("Cloth Flax", (.614, .473, .283, 1))
INDIGO = ("Cloth Indigo", (.033, .087, .122, 1))
HAIR = ("Hair Chestnut", (.092, .029, .012, 1))


def seam(b, bone, path, width, material):
    for a, c in zip(path, path[1:]):
        b.add(*tube(a, c, width, width, 7), bone, material)


def panel(b, bone, rows, material, depth=.004):
    """Horizontal strips from the hem up. Solid back and sides for grazing views."""
    n = len(rows[0])
    verts = [pt for row in rows for pt in row]
    k = len(verts)
    verts += [(x, y+depth, z) for x, y, z in verts]
    faces = []
    for r in range(len(rows)-1):
        for j in range(n-1):
            a = r*n+j
            face = [a, a+1, a+n+1, a+n]
            faces += [face, [idx+k for idx in reversed(face)]]
    rim = (list(range(n)) + list(range(2*n-1, k, n)) +
           list(range(k-2, k-n-1, -1)) + list(range(k-2*n, 0, -n)))
    for i, a in enumerate(rim):
        c = rim[i-1]
        faces.append([a, c, c+k, a+k])
    b.add(verts, faces, bone, material)


def helm(b):
    # Open sallet with a gilded brow, cheek guards and a swept salt-white crest.
    loops(b, [oval(*r) for r in [
        (.061,.082,.941), (.067,.089,.947), (.065,.087,.954),
        (.065,.085,.968), (.064,.082,.972), (.057,.074,.990),
        (.038,.055,1.008), (.016,.029,1.017)]],
        "Head", [1,2,0,1,0,0,0], capped=True)
    for s in (-1, 1):
        seam(b, "Head", [(0,-.071,.970), (s*.013,-.043,.999),
                          (s*.012,0,1.019), (0,.056,1.01)], .003, 1)
        cheek = [(s*.057,.007,.893), (s*.06,.018,.922), (s*.060,.013,.956)]
        seam(b, "Head", cheek, .012, 0)
        stud(b, (s*.062,.008,.947), "Head", 1, .007)
    for i in range(-3,4):
        a = i*.38
        stud(b, (.066*sin(a),.012-.088*cos(a),.961), "Head", 1, .0028)
    b.add(*tube((0,.004,1.012),(0,.014,1.050),.015,.011,12),"Head",1)
    for i in range(-3,4):
        pts = [(0,.010,1.04), (i*.005,.035,1.09-.003*abs(i)),
               (i*.008,.099,1.099-.006*abs(i)), (i*.009,.161,1.067-.009*abs(i)),
               (i*.008,.189-.005*abs(i),1.004-.008*abs(i))]
        for j in range(4):
            w = [.007,.014,.013,.009,.001]
            b.add(*tube(pts[j],pts[j+1],w[j],w[j+1],8),"Head",2 if i%3 else 1,True)


def mantle(b):
    # Scallop the rim above the arms so the sword can swing underneath it.
    def cut(x, y, z, cy):
        def at(a):
            k = abs(sin(a))**3
            return ((x-.021*k)*sin(a), cy-y*cos(a), z+(.849-z)*.85*k)
        return at
    loops(b, [cut(*r) for r in [
        (.184,.117,.752,.005), (.185,.116,.764,.005),
        (.181,.112,.776,.005), (.179,.109,.786,.005),
        (.168,.104,.820,.005), (.133,.088,.844,.005),
        (.057,.052,.857,.005), (.052,.049,.854,.005),
        (.174,.110,.752,.005)]], "Chest", [1,0,2,0,0,0,1,0,1], 32)
    rows = []
    for z, w, cy in [(.355,.151,.149),(.374,.150,.146),(.590,.136,.11),(.797,.119,.078)]:
        rows.append([(u*w, cy-.026*u*u+.009*cos(12*u), z+.022*u*u)
                     for u in [i/10 for i in range(-10,11)]])
    panel(b,"Chest",rows,0,.009)
    seam(b,"Chest",rows[1],.004,1)
    # The lozenge on the side of the salt wagon.
    b.add(*tube((0,-.122,.783),(0,-.089,.783),.028,.028,8),"Chest",1)
    b.add(*tube((0,-.124,.783),(0,-.122,.783),.023,.023,8),"Chest",0)
    seam(b,"Chest",[(0,-.126,.804),(.015,-.126,.783),(0,-.126,.762),
                    (-.015,-.126,.783),(0,-.126,.804)],.003,2)


def shroud(b):
    # Eroded hem, short on one shoulder. Leave the jaw and lower ribs exposed.
    def fold(t, inset=0):
        def at(a):
            fray = .045*sin(11*a)+.027*sin(17*a)+.035*sin(a)
            hem = .703 + fray - .13*max(0,-cos(a))**2
            hem += (.837-hem)*abs(sin(a))**4
            r = .134-.089*t**5+inset+.005*cos(10*a)
            return (r*sin(a), .005-(.65*r+.009)*cos(a), hem+(.858-hem)*t)
        return at
    loops(b, [fold(t) for t in (0,.10,.53,.74,.83,1)] +
          [fold(t,-.006) for t in (1,.83,.74,.53,.10,0)],
          "Chest", [1,0,0,2,0,1,1,1,1,1,1,1], 56)
    # Eight-point split sun and lozenge, as on the chapel altar.
    z = .769
    b.add(*tube((0,-.100,z),(0,-.081,z),.035,.035,16),"Chest",1)
    for i in range(8):
        a = i*tau/8
        def p(angle, radius):
            return (radius*cos(angle),-.103,z+radius*sin(angle))
        seam(b,"Chest",[p(a,.024),p(a+tau/8,.024)],.003,2)
        b.add(*tube(p(a,.026),p(a,.043 if i%2==0 else .035),.006,.001,5),"Chest",2)
    seam(b,"Chest",[(0,-.103,z+.016),(.008,-.103,z),(0,-.103,z-.016),
                    (-.008,-.103,z),(0,-.103,z+.016)],.003,2)


def remnants(b):
    loops(b, [oval(*r) for r in [
        (.090,.065,.531,0),(.095,.066,.551,0),(.085,.062,.571,0),
        (.076,.050,.566,0),(.075,.052,.532,0)]],"Hips",[1,0,1,1,1])
    b.add(*box((0,-.067,.55),(.030,.010,.025)),"Hips",2)


def lappet(s):
    # The strips follow the thighs through Walk, not a rigid belt.
    def make(b):
        rows = []
        for t in (0,.32,.72,1):
            rows.append([(.064*s + u*(.026+.011*t), -.049-.010*t+.009*u*u,
                          .541-(1-t)*(.169+s*.046+.038*sin(12*u)+.022*cos(8*u)))
                         for u in [i/8 for i in range(-8,9)]])
        panel(b,"LeftUpperLeg" if s==1 else "RightUpperLeg",rows,0)
    return make


def kerchief(b):
    # High crown, folded band, knot, and two plaits behind the ears.
    loops(b, [oval(*r) for r in [
        (.055,.076,.941),(.061,.079,.948),(.061,.080,.955),(.060,.078,.961),
        (.065,.081,.970),(.070,.089,.994,.022),(.051,.075,1.012,.029),
        (.017,.038,1.022,.031)]],"Head",[2,0,1,0,0,0,0],capped=True)
    for s in (-1,1):
        for i in range(7):
            x = s*(.051+.004*cos(3*i))
            y = .009-.008*i
            b.add(*sphere((x,y,.933-.012*i),.011,(1,1.22,1.24),10,6),"Head",2,True)
        stud(b,(s*.051,-.008,.895),"Head",1,.005)
    b.add(*sphere((0,.085,.938),.020,segs=12,rings=6),"Head",0)
    for s in (-1,1):
        b.add(*tube((0,.079,.945),(s*.039,.109,.826),.017,.006,6),"Head",0)


def bib(b):
    for s in (-1,1):
        seam(b,"Chest",[(s*.043,-.071,.765),(s*.059,-.058,.813),
                        (s*.056,-.014,.842),(s*.056,.040,.834),(s*.040,.073,.755)],
             .007,0)
        stud(b,(s*.042,-.075,.766),"Chest",1,.004)
    rows = []
    for z,w in [(.580,.081),(.680,.060),(.765,.052),(.779,.053)]:
        rows.append([(w*u,-.082+.014*u*u,z-.008*(1-u*u)) for u in (-1,-.5,0,.5,1)])
    panel(b,"Chest",rows,0)
    seam(b,"Chest",rows[-2],.003,1)


def apron(b):
    def skirt(z, x, y):
        return lambda a: ((x+.006*cos(14*a))*sin(a), (y+.006*cos(14*a))*-cos(a),
                          z+.005*cos(7*a))
    loops(b,[skirt(*r) for r in [
        (.197,.214,.142),(.212,.214,.142),(.221,.211,.140),(.244,.205,.138),
        (.395,.148,.108),(.471,.128,.108),(.562,.116,.090),(.597,.109,.086),
        (.595,.097,.078),(.199,.201,.130)]],"Hips",[0,2,0,0,0,0,2,0,0,0],40)
    rows = []
    for z,w,y in [(.270,.125,.150),(.289,.125,.148),(.308,.124,.144),
                  (.467,.094,.123),(.566,.084,.104),(.601,.085,.102)]:
        rows.append([(w*u,-y*(1-.21*u*u)+.003*cos(12*u),z+.009*u*u)
                     for u in [i/8 for i in range(-8,9)]])
    panel(b,"Hips",rows,1,.005)
    for row in [rows[1],rows[2],rows[-2]]:
        seam(b,"Hips",row,.003,2)
    panel(b,"Hips",[[(-.056,-.131,.408),(-.029,-.139,.396),(0,-.140,.408)],
                    [(-.060,-.118,.463),(-.030,-.129,.463),(0,-.130,.463)]],1)
    seam(b,"Hips",[(-.060,-.118,.463),(-.030,-.129,.463),(0,-.130,.463)],.003,2)


ITEMS = {
    "Living": [
        Item("SaltHelm","Head",helm,[STEEL,GOLD,IVORY]),
        Item("SaltMantle","Chest",mantle,[TEAL,GOLD,IVORY]),
        Item("VillageKerchief","Head",kerchief,[RUST,LINEN,HAIR]),
        Item("VillageBib","Chest",bib,[LINEN,RUST]),
        Item("VillageApron","Hips",apron,[INDIGO,LINEN,RUST]),
    ],
    "Skeleton": [
        Item("ChapelShroud","Chest",shroud,[FADED,DARK,BRONZE]),
        Item("ChapelRags","Hips",remnants,[FADED,HIDE,BRONZE]),
        Item("ChapelLeft","LeftUpperLeg",lappet(1),[FADED]),
        Item("ChapelRight","RightUpperLeg",lappet(-1),[FADED]),
    ],
}

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    for shell, items in ITEMS.items():
        for item in items:
            obj = build(item)
            assert not obj.data.validate() and all(p.area > 1e-10 for p in obj.data.polygons)
            print(item.name, sum(len(p.vertices)-2 for p in obj.data.polygons), "triangles")
            export(args.out.resolve() / shell / (item.name + ".fbx"))
