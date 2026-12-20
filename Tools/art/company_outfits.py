"""blender -b --python Tools/art/company_outfits.py -- --out Assets/Resources/Wear

Village trades, camp chief and the Order. All dimensions in the source
bodies' bind space. Each FBX is rigid and follows one existing bone.
"""
import argparse
from math import cos, sin, tau
from pathlib import Path
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from demo_outfits import (Item, build, export, loops, oval, stud, tube, box,
                          sphere, seam, panel, STEEL, BRONZE, IVORY, HIDE,
                          LINEN, GOLD, HAIR, TEAL)
from bandits import RED, EDGE, WINE, FELT
from road_outfits import IRON, FUR
from wear import held
from mathutils import Matrix, Vector

STRAW = ("Straw Honey", (.58, .345, .105, 1))
RUSH = ("Reed", (.345, .164, .041, 1))
SOOT = ("Leather Soot", (.066, .035, .024, 1))
SILVER = ("Steel Moon", (.55, .565, .58, 1))
COPPER = ("Hair Copper", (.294, .064, .018, 1))
WHITE = ("Hair Frost", (.53, .484, .378, 1))
BLUE = ("Cloth Woad", (.038, .074, .175, 1))


def band(b, spec, mats, bone="Head", n=24):
    loops(b, [oval(*r) for r in spec], bone, mats, n, capped=True)


def lock(b, a, end, r, mat=0, bone="Head"):
    b.add(*tube(a, end, r, .001, 7), bone, mat)


def hair(b, mat=0, length=.885):
    # Scalloped hairline, open at the brow.
    def ring(r, z, drop):
        def at(a):
            k = (1-cos(a))*.5
            v = r*(1+.033*cos(16*a))
            return (.060*v*sin(a), .016-.079*v*cos(a), z-drop*k)
        return at
    loops(b, [ring(.87,.948,.948-length), ring(1,.967,.052),
              ring(.88,.989,.017),ring(.54,1.005,.004),ring(.16,1.011,0)],
          "Head",[mat]*4,32,capped=True)
    for s in (-1,1):
        for i in range(5):
            a=s*(1.01+.39*i)
            x,y=.052*sin(a),.014-.069*cos(a)
            lock(b,(x,y,.947),(x*1.17,y+.016,length+.022*cos(a)+.008*sin(i*3)),.016,mat)


def beard(b, mat, length, fork=False):
    for s in (-1,1):
        lock(b,(.002*s,-.067,.893),(.039*s,-.065,.872),.009,mat)
        for i in range(5):
            u=i/5
            lock(b,(s*(.004+.051*u),-.053+.042*u*u,.875+.021*u),
                 (s*(.006+.038*u+(.011 if fork else 0)),-.079+.036*u*u,
                  .874-length*(1-u*u)+.007*cos(i*4)), .015, mat)


def straw_hat(b):
    band(b,[(.142,.149,.932),(.144,.151,.939),(.106,.116,.949),
            (.071,.087,.963),(.066,.082,.980),(.062,.076,.984),
            (.045,.058,1.008),(.021,.029,1.015)],[1,0,0,2,2,0,0],n=32)
    for radius,z in [(.137,.942),(.119,.947),(.097,.955),(.083,.961)]:
        seam(b,"Head",[ (radius*sin(i*tau/24), .012-(radius+.009)*cos(i*tau/24),z)
                         for i in range(25)],.0017,1)
    for i in range(5):
        lock(b,(.051,-.047,.968),(.081+i*.009,-.057,1.052-i*.012),.004,1 if i%2 else 0)


def basket(b):
    # A wicker pannier with alternately raised horizontal reeds and willow rods.
    for s in (-1,1):
        seam(b,"Chest",[(s*.063,.092,.662),(s*.058,.045,.838),(s*.052,-.030,.839),
                        (s*.036,-.080,.749),(s*.084,-.057,.620)],.009,2)
    seam(b,"Chest",[(-.038,-.079,.741),(0,-.091,.731),(.038,-.079,.741)],.005,2)
    stud(b,(0,-.092,.731),"Chest",3,.010)
    band(b,[(.079,.050,.511,.155),(.115,.076,.780,.155),
            (.115,.076,.794,.155),(.105,.068,.798,.155),
            (.102,.065,.758,.155)],[1,0,0,1],"Chest")
    for j in range(11):
        t=j/10
        def row(a):
            i=round(a*32/tau)
            r=.083+t*.035+(-1)**(i+j)*.003
            return (r*sin(a),.155-.68*r*cos(a),.520+.265*t)
        band_row = [lambda a,d=d: (row(a)[0],row(a)[1],row(a)[2]+d) for d in (-.005,.005)]
        loops(b,band_row,"Chest",[0 if j%3 else 1],32,capped=True)
    for i in range(16):
        a=tau*i/16
        b.add(*tube((.082*sin(a),.155-.055*cos(a),.516),
                    (.12*sin(a),.155-.081*cos(a),.803),.004,.005,5),"Chest",0)
    for i in range(15):
        u=(i-7)/7
        root=(.068*u,.158+.033*cos(i*3),.756)
        tip=(u*.215,.175+.048*cos(i*3),1.012-.088*abs(u)+.03*sin(i*5))
        b.add(*tube(root,tip,.005,.002,6),"Chest",i%2)
        if i%2:
            lock(b,(tip[0]*.85,tip[1],tip[2]-.051),(tip[0]+.037,tip[1],tip[2]+.004),.013,4,"Chest")


def inn_cap(b):
    band(b,[(.060,.073,.938),(.068,.081,.955),(.065,.080,.967),
            (.092,.091,.986,.018,.009,.010),(.087,.084,1.005,.017,.010,.008),
            (.046,.051,1.015,.021,.005,.011)],[0,1,0,0,0])
    stud(b,(-.044,-.056,.96),"Head",2,.009)
    for s in (-1,1):
        seam(b,"Head",[(s*.003,-.069,.893),(s*.019,-.076,.889),
                       (s*.039,-.067,.885),(s*.051,-.059,.899)],.007,3)


def apron(b):
    for s in (-1,1):
        seam(b,"Chest",[(s*.052,-.076,.776),(s*.048,-.057,.819),
                        (s*.041,.007,.847),(s*.062,.067,.767)],.009,1)
    rows=[]
    for z,w,d in [(.535,.091,.088),(.610,.090,.09),(.772,.058,.081),(.790,.056,.080)]:
        rows.append([(u*w,-d+.021*u*u,z+.009*u*u) for u in (-1,-.66,-.32,0,.32,.66,1)])
    panel(b,"Chest",rows,0,.009)
    seam(b,"Chest",rows[-2],.004,1)
    for s in [-1,1]:
        stud(b,(s*.043,-.077,.778),"Chest",2,.006)


def waist(b, smith=False):
    rows=[[(u*w,-d+.021*u*u,z+.009*u*u) for u in (-1,-.66,-.32,0,.32,.66,1)]
          for z,w,d in [(.353,.119,.126),(.369,.118,.124),(.495,.108,.118),(.560,.102,.107)]]
    panel(b,"Hips",rows,0,.009)
    seam(b,"Hips",rows[1],.004,1)
    for s in (-1,1):
        for i in range(4):
            stud(b,(s*(.086+i*.005),-.095-i*.006,.548-.055*i),"Hips",2,.0038)
    band(b,[(.115,.125,.544,0),(.116,.125,.570,0)], [1],"Hips")
    b.add(*box((0,-.126,.558),(.037,.009,.028)),"Hips",2)
    if smith:
        for i in range(3):
            x=.041+.013*i
            b.add(*tube((x,-.113,.494),(x+.006,-.107,.611),.005,.006,7),"Hips",3)
        b.add(*box((.055,-.122,.523),(.052,.012,.029)),"Hips",1)
    else:
        # A folded serving towel hanging out of the belt.
        panel(b,"Hips",[[(x,-.138+.011*cos(95*x),z) for x in (.018,.04,.055,.072,.089)]
                         for z in (.396,.558,.575)],3)
        for z in (.419,.433):
            seam(b,"Hips",[(x,-.144+.011*cos(95*x),z) for x in (.018,.04,.055,.072,.089)],.003,1)


def grip(b, axes):
    # Living's relaxed hand is rolled relative to the T-pose.
    pivot = Vector(held(0))
    rot = Matrix(axes).transposed().to_quaternion().to_matrix()
    b.verts = [pivot+rot@(Vector(v)-pivot) for v in b.verts]


def tankard(b):
    # Palm wraps a side handle. Axis follows the hand in the relaxed pose.
    x,y,z=held(0)
    cx=x-.075
    band(b,[(.038,.038,z+dz,0,0,cx) for dz in (-.052,-.044,.037,.046)] +
           [(.031,.031,z+.046,0,0,cx),(.031,.031,z+.022,0,0,cx)],
         [1,0,1,1,2],"RightHand",16)
    for i in range(12):
        a=tau*i/12
        q=cx+.038*sin(a),.038*cos(a)
        b.add(*tube((*q,z-.043),(*q,z+.038),.0014,.0014,5),"RightHand",2)
    seam(b,"RightHand",[(cx+.033,0,z-.031),(x,0,z-.031),(x,0,z+.028),
                         (cx+.032,0,z+.028)],.006,1)
    grip(b,[(0,-.42,-.91),(.09,.91,-.42),(.995,-.08,.04)])


def smith_head(b):
    hair(b,0,.913)
    beard(b,0,.082)
    band(b,[(.061,.080,.945),(.063,.082,.954),(.064,.082,.968),(.062,.081,.974)],
         [1,2,1])
    for s in (-1,1):
        b.add(*tube((s*.024,-.070,.96),(s*.024,-.080,.96),.022,.021,12),"Head",3)
        b.add(*tube((s*.024,-.080,.96),(s*.024,-.082,.96),.016,.016,12),"Head",4)


def hammer(b):
    bone="RightHand"
    b.add(*tube(held(-.091),held(.160),.012,.011,10),bone,0)
    b.add(*box(held(.13),(.058,.060,.152)),bone,1)
    for s in (-1,1):
        b.add(*box(held(.13,s*.079),(.066,.065,.015)),bone,2)
    b.add(*tube(held(-.091),held(-.076),.014,.014,10),bone,2)

    grip(b,[(-.068,.92,-.38),(.826,-.155,-.535),(-.554,-.343,-.760)])


def chief(b):
    # A mantle of overlapping wolf fur, with a pair of ivory tusks at the clasp.
    for i in range(32):
        a=tau*i/32
        x,y=.129*sin(a),.008-.081*cos(a)
        z=.826+.024*abs(sin(a))
        b.add(*sphere((x,y,z),.034,(1,.86,.81),8,5),"Chest",i%2)
        lock(b,(x,y,z),(x*1.35,y*1.40,z-.068-.025*cos(i*4)),.024,i%2,"Chest")
    for s in (-1,1):
        lock(b,(s*.043,-.102,.807),(s*.009,-.117,.714),.014,2,"Chest")
    stud(b,(0,-.106,.812),"Chest",3,.021)


def banner(b):
    # Back frame keeps the weapon hand free. Both faces carry the cross.
    bone="Chest"
    x,y=.093,.128
    b.add(*tube((x,y,.565),(x,y,1.357),.010,.007,10),bone,0)
    b.add(*tube((x-.035,y,1.293),(x+.306,y,1.293),.008,.008,10),bone,1)
    for z in (.786,.830,1.248,1.295,1.334):
        stud(b,(x,y,z),bone,1,.014)
    lock(b,(x,y,1.334),(x,y,1.407),.022,1,bone)
    for s in (-1,1):
        seam(b,bone,[(s*.055,-.065,.801),(s*.055,0,.853),(s*.059,.081,.812),
                     (x,y,.761)],.010,0)
    def at(u,v,d=0):
        return (x+.014+.265*u,y+.032*sin(5*u+1.3*v)+.030*(1-v)+d,
                1.294-(1-v)*.292-(1-v)**4*.092*abs(2*u-1))
    rows=[[at(i/16,v) for i in range(17)] for v in (0,.05,.22,.52,.79,.96,1)]
    panel(b,bone,rows,2,.007)
    for d in (-.004,.010):
        for v in (.054,.94):
            seam(b,bone,[at(i/16,v,d) for i in range(17)],.005,1)
        for u in (.028,.972):
            seam(b,bone,[at(u,i/8,d) for i in range(9)],.005,1)
        seam(b,bone,[at(.50,i/10,d) for i in range(2,9)],.017,3)
        seam(b,bone,[at(i/16,.64,d) for i in range(3,14)],.015,3)


def heir_helm(b):
    band(b,[(.063,.079,.929),(.066,.081,.942),(.065,.083,.957),
            (.064,.082,.962),(.059,.073,.985),(.033,.050,1.013),(.007,.017,1.026)],
         [1,0,1,0,0,0])
    for s in (-1,1):
        b.add(*tube((s*.062,.008,.959),(s*.068,-.024,.869),.020,.009,6),"Head",0)
        stud(b,(s*.061,-.026,.941),"Head",1,.012)
        for i in range(4):
            lock(b,(s*.059,0,.953+i*.004),(s*(.121-.013*i),.063+.009*i,1.008+i*.025),
                 .012,1 if i==0 else 2)
    lock(b,(0,-.071,.971),(0,-.078,.907),.010,1)
    for i in range(11):
        a=tau*.52*i/10
        lock(b,(0,.014-.057*cos(a),.956+.055*sin(a)),
             (0,.011-.104*cos(a),.970+.145*sin(a)),.015,3)


def heir_plate(b):
    from road_outfits import cuirass
    cuirass(b,True)
    for z in (.602,.636,.670):
        seam(b,"Chest",[(-.091,-.065,z),(-.052,-.085,z-.015),(0,-.091,z-.029),
                        (.052,-.085,z-.015),(.091,-.065,z)],.005,1)


def braid(b):
    hair(b,0,.864)
    for s in (-1,1):
        for i in range(8):
            x=s*(.059+.006*sin(i*2.7)+i*.003)
            y=.035+.007*cos(i*2.7)
            b.add(*sphere((x,y,.901-i*.012),.013,(1,1,1.25),8,5),"Head",0 if i!=6 else 2)
    band(b,[(.062,.081,.945),(.063,.082,.954),(.062,.081,.958)],[1,2])
    stud(b,(0,-.071,.952),"Head",2,.009)
    # A high tied tail, swept back, with two silver cuffs.
    for i in range(7):
        a=tau*i/7
        root=(.019*sin(a),.062+.016*cos(a),.983)
        mid=(.026*sin(a),.118+.023*cos(a),1.040)
        b.add(*tube(root,mid,.011,.016,8),"Head",0)
        lock(b,mid,(.049*sin(a),.175+.017*cos(a),.889+.048*cos(a)),.017,0)
    b.add(*tube((0,.073,.992),(0,.086,1.008),.033,.035,12),"Head",2)


def cape(b):
    # Short divided cloak and a cross-shaped silver brooch.
    def profile(t):
        def at(a):
            k=abs(sin(a))**3
            z=.752-.296*max(0,-cos(a))**2+.010*cos(11*a)
            z+=(.839-z)*k
            r=.162-.106*t**3+.005*cos(12*a)
            return r*sin(a),.007-(r*.68+.009)*cos(a),z+(.855-z)*t
        return at
    loops(b,[profile(t) for t in (0,.04,.16,.50,.92,1)]+
          [lambda a: (.052*sin(a),-.068*cos(a),.846)],"Chest",[2,0,0,0,2,1,1],36)
    for s in (-1,1):
        seam(b,"Chest",[(s*.086,-.091,.783),(s*.026,-.113,.766),(0,-.118,.781)],.005,2)
    b.add(*box((0,-.119,.783),(.012,.009,.071)),"Chest",2)
    b.add(*box((0,-.119,.796),(.051,.009,.012)),"Chest",2)
    b.add(*tube((.021,.151,.560),(.073,.151,.894),.035,.051,12),"Chest",1)
    b.add(*tube((.072,.151,.876),(.076,.151,.900),.054,.054,12),"Chest",2)
    for i in range(4):
        x=.026+.014*i
        b.add(*tube((x,.151,.702),(x+.042,.151,1.014+.019*sin(i*4)),.003,.003,6),"Chest",1)
        lock(b,(x+.042,.151,1.012+.019*sin(i*4)),(x+.051,.151,1.052+.019*sin(i*4)),.009,2,"Chest")


def rune_head(b):
    hair(b,0,.895)
    beard(b,0,.121,True)
    for s in (-1,1):
        # Tapered open ears with a contrasting inner ridge.
        b.add(*tube((s*.046,.010,.916),(s*.131,.046,.986),.022,.001,5),"Head",1)
        b.add(*tube((s*.062,-.002,.923),(s*.122,.035,.974),.009,.001,5),"Head",2)
        stud(b,(s*.070,-.005,.914),"Head",2,.008)
        b.add(*tube((s*.024,-.078,.786),(s*.022,-.076,.798),.014,.016,9),"Head",2)
    band(b,[(.060,.080,.945),(.062,.082,.950),(.062,.082,.968),(.059,.079,.973)],
         [2,3,2])
    stud(b,(0,-.074,.96),"Head",2,.013)


def rune_mail(b):
    from road_outfits import cuirass
    cuirass(b)
    for row in range(4):
        for i in range(-3,4):
            x=i*.023
            y=-.094+.013*(i/3)**2
            z=.655+row*.033+.005*abs(i)
            panel(b,"Chest",[[(x-.001,y,z-.018),(x+.001,y,z-.018)],
                             [(x-.011,y,z-.006),(x+.011,y,z-.006)],
                             [(x-.011,y+.005,z+.014),(x+.011,y+.005,z+.014)]],
                  1 if i==0 else 0)
    b.add(*box((0,-.100,.720),(.106,.010,.014)),"Chest",1)


def diadem(b):
    b.add(*box((0,-.071,.923),(.132,.012,.022)),"Head",0)
    b.add(*box((0,-.072,.917),(.016,.017,.103)),"Head",0)
    for s in (-1,1):
        b.add(*box((s*.064,.004,.922),(.013,.161,.021)),"Head",0)
        for i in range(3):
            lock(b,(s*.063,i*.029-.024,.932),(s*(.115-.012*i),i*.041-.019,1.006+i*.026),.019,1)
    stud(b,(0,-.083,.923),"Head",2,.012)


def stone_seal(b):
    bone="Spine"
    for s in (-1,1):
        seam(b,bone,[(s*.043,-.088,.689),(s*.097,-.070,.784),
                     (s*.108,.004,.826),(s*.081,.089,.709)],.014,0)
        for i in range(4):
            stud(b,(s*(.041+.015*i),-.099+.005*i,.693+.026*i),bone,1,.006)
    for y,r,m in [(-.079,.088,1),(-.088,.079,2),(-.096,.067,3)]:
        b.add(*tube((0,y+.016,.687),(0,y,.687),r,r,12),bone,m)
    b.add(*box((0,-.104,.684),(.019,.011,.124)),bone,1)
    b.add(*box((0,-.104,.703),(.094,.011,.018)),bone,1)
    for i in range(12):
        a=tau*i/12
        stud(b,(.074*sin(a),-.092,.687+.074*cos(a)),bone,1,.005)


ITEMS = {
    "Living": [
        Item("RushHat","Head",straw_hat,[STRAW,RUSH,FELT]),
        Item("WillowBasket","Chest",basket,[STRAW,RUSH,HIDE,GOLD,FELT]),
        Item("InnCap","Head",inn_cap,[WINE,RED,GOLD,HAIR]),
        Item("InnTowel","Hips",waist,[LINEN,WINE,GOLD,IVORY]),
        Item("InnApron","Chest",apron,[LINEN,WINE,GOLD]),
        Item("Tankard","RightHand",tankard,[EDGE,IRON,SOOT]),
        Item("ForgeBeard","Head",smith_head,[SOOT,HIDE,EDGE,BRONZE,STEEL]),
        Item("ForgeBelt","Hips",lambda b: waist(b,True),[SOOT,EDGE,BRONZE,IRON]),
        Item("ForgeApron","Chest",apron,[SOOT,EDGE,BRONZE]),
        Item("ForgeHammer","RightHand",hammer,[EDGE,STEEL,IRON]),
        Item("ChiefPelt","Chest",chief,[FUR,SOOT,IVORY,GOLD]),
        Item("HighBanner","Chest",banner,[HIDE,GOLD,RED,IVORY]),
        Item("HeirHelm","Head",heir_helm,[STEEL,GOLD,IVORY,BLUE]),
        Item("HeirPlate","Chest",heir_plate,[STEEL,GOLD,SILVER,IVORY]),
        Item("HuntBraid","Head",braid,[COPPER,WINE,SILVER]),
        Item("HuntCape","Chest",cape,[RED,WINE,SILVER]),
        Item("RuneBeard","Head",rune_head,[WHITE,LINEN,GOLD,TEAL]),
        Item("RuneMail","Chest",rune_mail,[STEEL,GOLD,BRONZE,TEAL]),
    ],
    "Golem": [
        Item("StoneSeal","Spine",stone_seal,[HIDE,GOLD,STEEL,RED]),
        Item("StoneDiadem","Head",diadem,[BRONZE,GOLD,RED]),
    ]
}

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--out",type=Path,required=True)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:])
    for shell,items in ITEMS.items():
        for item in items:
            obj=build(item)
            assert not obj.data.validate() and all(p.area>1e-10 for p in obj.data.polygons),item.name
            assert {p.material_index for p in obj.data.polygons} == set(range(len(item.materials))),item.name
            print(item.name,sum(len(p.vertices)-2 for p in obj.data.polygons),"triangles")
            export(args.out.resolve()/shell/(item.name+".fbx"))
