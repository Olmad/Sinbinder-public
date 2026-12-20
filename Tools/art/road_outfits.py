"""blender -b --python Tools/art/road_outfits.py -- --out Assets/Resources/Wear/Living

Accessories in Living bind coordinates. All parts move with existing bones.
"""
import argparse
from math import cos, sin, tau
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from demo_outfits import (Item, build, export, loops, oval, stud, tube, box,
                          sphere, seam, panel, STEEL, TEAL, BRONZE, IVORY, HIDE, LINEN, GOLD)
from bandits import RED, EDGE, FELT

IRON = ("Iron Pewter", (.31, .346, .365, 1))
VOID = ("Dark Sight", (.007, .005, .006, 1))
OAT = ("Cloth Oat", (.36, .207, .083, 1))
MOSS = ("Cloth Moss", (.077, .105, .042, 1))
FUR = ("Fur Wolf", (.241, .191, .128, 1))
SLATE = ("Cloth Slate", (.066, .075, .093, 1))


def guard_helm(b):
    loops(b, [oval(*r) for r in [
        (.091,.108,.939), (.092,.108,.944), (.063,.082,.955), (.064,.082,.963),
        (.057,.074,.989), (.041,.055,1.005), (.018,.025,1.015)]],
        "Head", [1,0,2,0,0,0], capped=True)
    for i in range(-4, 5):
        a = i*.31
        stud(b, (.065*sin(a), .012-.084*cos(a), .959), "Head", 1, .0027)
    for s in (-1, 1):
        seam(b, "Head", [(s*.055,.006,.945),(s*.047,-.003,.887),
                         (s*.022,-.044,.861),(0,-.055,.861)], .0048, 3)


def cuirass(b, order=False):
    # Tapered sides keep the arm swing clear. Narrow the bib under the armpits.
    def row(z, w, depth):
        return [(u*w, -depth+.017*u*u, z+.012*u*u)
                for u in (-1,-.72,-.36,0,.36,.72,1)]
    rows = [row(*r) for r in [(.609,.089,.080),(.652,.090,.079),(.719,.096,.082),
                              (.772,.092,.084),(.802,.066,.074)]]
    panel(b,"Chest",rows,0,.012)
    for s in (-1, 1):
        seam(b,"Chest",[(s*.055,-.065,.788),(s*.063,-.048,.825),
                        (s*.056,.002,.844),(s*.049,.072,.804),
                        (s*.042,.075,.710)],.011,1)
        seam(b,"Chest",[r[0 if s<0 else -1] for r in rows],.0035,1)
        for r in rows:
            x,y,z = r[1 if s<0 else -2]
            stud(b,(x,y-.002,z),"Chest",2,.003)
    seam(b,"Chest",rows[0],.004,1)
    if order:
        # Match the cross on the existing Inquisitor tabard.
        b.add(*box((0,-.086,.704),(.022,.008,.150)), "Chest",3)
        b.add(*box((0,-.087,.739),(.106,.008,.023)), "Chest",3)
        stud(b,(0,-.092,.739),"Chest",2,.007)
    else:
        for z in (.645,.685):
            seam(b,"Chest",row(z,.09,.081),.004,1)
        seam(b,"Chest",[(0,-.089,.778),(.024,-.089,.748),(0,-.089,.718),
                        (-.024,-.089,.748),(0,-.089,.778)],.004,3)


def driver_cap(b):
    loops(b, [oval(*r) for r in [
        (.057,.076,.941),(.064,.080,.945),(.063,.082,.961),(.058,.078,.963),
        (.072,.087,.979,.020,.004),(.070,.075,.997,.026,.004,-.010),
        (.046,.051,1.010,.041,0,-.016),(.013,.023,1.012,.045,0,-.025)]],
        "Head", [1,0,1,0,0,0,0],capped=True)
    for i in range(4):
        x=.020+i*.005
        y=.012-.082*(1-(x/.065)**2)**.5
        seam(b,"Head",[(x,y-.002,.949),(x+.002,y-.002,.956)],.0011,2)


def rain_cape(b):
    # Oiled shoulder cape and a rope coil carried clear of the belt.
    def profile(t):
        def at(a):
            k = abs(sin(a))**3
            hem = .748-.264*max(0,-cos(a))**2+.009*cos(9*a)
            hem += (.837-hem)*k
            r = .169-.109*t**3+.005*cos(12*a)
            return (r*sin(a), .006-(r*.65+.010)*cos(a), hem+(.858-hem)*t)
        return at
    loops(b,[profile(t) for t in (0,.05,.22,.52,.76,.93,1)] +
          [oval(.049,.05,.852,.005)], "Chest",[1,0,0,0,0,1,0,0],36)
    for i in range(4):
        cx = .038 + i*.005
        seam(b,"Chest",[(cx+.031*cos(tau*j/18),-.119+.01*sin(tau*j/18),
                         .697+.086*sin(tau*j/18)) for j in range(19)],.003,2)
    b.add(*box((.046,-.113,.773),(.035,.020,.024)),"Chest",1)
    stud(b,(.046,-.125,.773),"Chest",3,.005)


def closed_helm(b):
    # Dark recessed eye band, low steel bevor, brass cross and six breath holes.
    loops(b, [oval(*r) for r in [
        (.066,.085,.859,0),(.070,.091,.868,0),(.074,.096,.909,0),
        (.075,.097,.916,0),(.069,.089,.917,0),(.070,.089,.935,0),
        (.076,.098,.937,0),(.074,.093,.953,0),(.072,.090,.997,0),
        (.072,.090,1.006,0),(.058,.072,1.017,0)]],
        "Head",[1,0,1,0,2,0,0,0,1,0],16,capped=True)
    b.add(*box((0,-.098,.941),(.011,.009,.128)), "Head",1)
    b.add(*box((0,-.095,.959),(.079,.008,.012)), "Head",1)
    for s in (-1,1):
        for i in range(3):
            a=s*(.25+i*.19)
            for z in (.885,.897):
                stud(b,(.071*sin(a),-.094*cos(a),z),"Head",2,.004)
        for z in (.873,.949,.986):
            stud(b,(s*.073,0,z),"Head",1,.004)
    # A second cross can be read from tactical camera height.
    b.add(*box((0,0,1.018),(.015,.119,.004)), "Head",1)
    b.add(*box((0,-.018,1.019),(.092,.015,.004)), "Head",1)


def trail_hat(b):
    def brim(r,z):
        return lambda a: (r*sin(a),.012-r*1.08*cos(a),z+.035*max(0,sin(a))**4)
    loops(b,[brim(.129,.941),brim(.129,.948),brim(.101,.952),
             oval(.067,.080,.959),oval(.063,.079,.975),
             oval(.057,.071,1.005),oval(.048,.059,1.013)],
          "Head",[1,0,0,1,0,0],32,capped=True)
    stud(b,(.037,-.054,.967),"Head",2,.007)
    seam(b,"Head",[(.039,-.054,.969),(.070,-.021,.995),(.096,.055,1.032)],.0025,2)
    for i in range(8):
        x,y,z = .051+i*.006, -.042+i*.011,.978+i*.006
        b.add(*tube((x,y,z),(x+.019,y+.025,z+.020),.005,.001,5),"Head",3)


def trail_pack(b):
    # Rucksack, blanket roll, buckle and chest straps.
    b.add(*box((0,.112,.710),(.151,.076,.171)), "Chest",0)
    b.add(*box((0,.149,.755),(.156,.019,.069)), "Chest",1)
    b.add(*tube((-.133,.119,.830),(.133,.119,.830),.044,.044,16),"Chest",2)
    for s in (-1,1):
        b.add(*tube((s*.062,.119,.830),(s*.078,.119,.830),.047,.047,16),"Chest",0)
        seam(b,"Chest",[(s*.055,.134,.792),(s*.064,.069,.826),(s*.061,0,.851),
                        (s*.07,-.057,.81),(s*.062,-.074,.744),
                        (s*.080,-.060,.651),(s*.092,.009,.647),(s*.065,.098,.65)],.009,0)
        b.add(*box((s*.063,-.078,.745),(.024,.012,.017)),"Chest",3)
    seam(b,"Chest",[(-.062,-.076,.742),(0,-.081,.726),(.062,-.076,.745)],.006,1)
    b.add(*tube((0,-.092,.728),(0,-.076,.728),.014,.014,8),"Chest",3)


def forest_cowl(b):
    # Weathered, mismatched pelt slung across one shoulder over a torn wool cape.
    def edge(t):
        def at(a):
            side = abs(sin(a))**3
            hem = .753-.278*max(0,-cos(a))**2-.029*cos(13*a)-.017*sin(7*a)
            hem += (.828-hem)*side
            r = .150-.096*t*t+.004*sin(11*a)
            return (r*sin(a),.008-(r*.69+.019)*cos(a),hem+(.852-hem)*t)
        return at
    loops(b,[edge(t) for t in (0,.15,.55,.81,1)] + [oval(.046,.044,.843)],
          "Chest",[1,0,0,0,1,1],52)
    for i in range(19):
        a = -.49+i*.157
        x,y,z = .118*sin(a),.007-.089*cos(a),.796+.040*abs(sin(a))
        b.add(*sphere((x,y,z),.023,(1.12,1,1.10),8,5),"Chest",2 if i%4 else 3)
        b.add(*tube((x,y,z),(x*1.23,y*1.29,z-.041-.025*cos(i*3)),
                    .019,.001,6),"Chest",2 if i%3 else 3)
    stud(b,(-.052,-.103,.801),"Chest",4,.014)


ITEMS = [
    Item("SaltKettle","Head",guard_helm,[STEEL,IRON,TEAL,HIDE]),
    Item("SaltJerkin","Chest",cuirass,[HIDE,EDGE,BRONZE,IVORY]),
    Item("DriverCap","Head",driver_cap,[OAT,HIDE,LINEN]),
    Item("DriverCape","Chest",rain_cape,[OAT,HIDE,LINEN,BRONZE]),
    Item("OrderHelm","Head",closed_helm,[STEEL,BRONZE,VOID]),
    Item("OrderCross","Chest",lambda b: cuirass(b, True),[IVORY,BRONZE,GOLD,RED]),
    Item("TrailHat","Head",trail_hat,[FELT,HIDE,BRONZE,IVORY]),
    Item("TrailPack","Chest",trail_pack,[HIDE,EDGE,SLATE,BRONZE]),
    Item("ForestCowl","Chest",forest_cowl,[MOSS,HIDE,FUR,EDGE,BRONZE]),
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
