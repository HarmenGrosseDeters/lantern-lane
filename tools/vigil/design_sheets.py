"""Plans and pictures of docs/vigil/design-sheets.md, and rooms.json with the same coordinates.

It also checks each room: ghosts and hunter start on free floor, a ghost of radius 0.6 gets everywhere, stones keep 1.3 m apart.
Needs matplotlib and shapely.  python3 tools/vigil/design_sheets.py
"""
import json
import math,os
import matplotlib; matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import Polygon,Circle,Wedge,Rectangle
from shapely.geometry import Polygon as SP,LineString,Point
from shapely.ops import unary_union
D=os.path.join(os.path.dirname(os.path.abspath(__file__)),"..","..","docs","vigil")
O=os.path.join(D,"pictures","")
BG="#11131c";ST="#8b8f9f";FL="#2a2d3b";WARM="#ffb45c";COLD="#7fd0ff";RED="#e0564a";VIO="#a79bff";TXT="#e9e9f2"
def axes(w,h,size):
    f,a=plt.subplots(figsize=size,dpi=110);f.patch.set_facecolor(BG);a.set_facecolor(BG);a.set_aspect("equal");a.axis("off");a.set_xlim(*w);a.set_ylim(*h);return f,a
def octo(c,r): return [(c[0]+r*math.cos(math.pi/8+k*math.pi/4),c[1]+r*math.sin(math.pi/8+k*math.pi/4)) for k in range(8)]
def rect(x0,y0,x1,y1): return [(x0,y0),(x1,y0),(x1,y1),(x0,y1)]
def T(a,x,y,s,c=TXT,z=9,ha="center"): a.text(x,y,s,color=c,fontsize=z,ha=ha,va="center")
def shadow(room,obs,eye):
    out=[]
    for p in obs:
        q=SP(p)
        far=[(eye[0]+(x-eye[0])*40,eye[1]+(y-eye[1])*40) for x,y in p]
        out.append(unary_union([SP([p[i],p[(i+1)%len(p)],far[(i+1)%len(p)],far[i]]).buffer(0) for i in range(len(p))]))
    return unary_union(out).intersection(room).difference(unary_union([SP(p) for p in obs]))
ROOMS={
"choir":dict(t="1 The choir (built)",outer=[(2.4,0),(15.6,0),(18,2.4),(18,10.6),(15.6,13),(2.4,13),(0,10.6),(0,2.4)],pillars=[octo(c,.85) for c in((5.4,4.1),(12.6,4.1),(5.4,8.9),(12.6,8.9))],walls=[],start=(9,2.6),ghosts=[((9,10.4),"Verger"),((14.6,12.2),"Lurker, later")]),
"crypt":dict(t="2 The low crypt",outer=[(1,0),(21,0),(22,1),(22,13),(21,14),(1,14),(0,13),(0,1)],pillars=[octo((x,y),.55) for x in(4,8.7,13.3,18) for y in(3.6,10.4)],walls=[rect(9.4,6.2,12.6,7.8)],start=(2,7),ghosts=[((20,7),"Bell-ringer"),((11,12.6),"Lurker, later")]),
"glass":dict(t="3 The glazier's workshop",outer=[(0,0),(16,0),(16,9),(12,13),(4,13),(0,9)],pillars=[octo((8,6.6),.95)],walls=[rect(3.2,4.4,3.5,7.4),rect(12.5,4.4,12.8,7.4)],start=(8,1.6),ghosts=[((8,11.2),"Glazier")]),
"tower":dict(t="4 The bell loft",outer=[(7.5+7.5*math.cos(math.pi/12+i*math.pi/6),7.5+7.5*math.sin(math.pi/12+i*math.pi/6)) for i in range(12)],pillars=[octo((7.5+4.9*math.cos(a),7.5+4.9*math.sin(a)),.5) for a in(math.pi/4,3*math.pi/4,5*math.pi/4,7*math.pi/4)],walls=[octo((7.5,7.5),1.7)],start=(7.5,1.5),ghosts=[((6.2,13.2),"Servers, a pair"),((8.8,13.2)," "),((13,7.5),"Bell-ringer, later")]),
"wax":dict(t="5 The wax chamber",outer=[(0,0),(14,0),(14,5),(19,5),(19,14),(5,14),(5,9),(0,9)],pillars=[octo((7,4.4),.75),octo((12,9.6),.75)],walls=[],start=(2,2),ghosts=[((16.6,11.6),"Chandler"),((9,12.4),"Servers, later")])}
def check():
    for k,r in ROOMS.items():
        room=SP(r["outer"]);assert room.is_valid and room.exterior.is_ccw,k
        obs=[SP(p) for p in r["pillars"]+r["walls"]]
        free=room.buffer(-.6).difference(unary_union([o.buffer(.6) for o in obs]))
        assert free.geom_type=="Polygon",(k,"a warden of radius 0.6 cannot reach everything")
        for p,_ in r["ghosts"]+[(r["start"],"")]: assert free.contains(Point(p)),(k,p)
        for i in range(len(obs)):
            assert room.contains(obs[i])
            for j in range(i): assert obs[i].distance(obs[j])>1.3,(k,i,j)
        sh=shadow(room,r["pillars"]+r["walls"],r["start"])
        assert min(math.dist(r["start"],p) for p,_ in r["ghosts"])>5
        print(k,"area %.0f m2, free for a warden %.0f, dark from the start %.0f %%"%(room.area,free.area,100*sh.area/room.area))
def rooms():
    for k,r in ROOMS.items():
        xs=[p[0] for p in r["outer"]];ys=[p[1] for p in r["outer"]]
        f,a=axes((min(xs)-1.4,max(xs)+1.4),(min(ys)-1.6,max(ys)+1.4),(7.4,7.4*(max(ys)+3-min(ys))/(max(xs)+2.8-min(xs))))
        a.add_patch(Polygon(r["outer"],fc="#5a5148",ec=ST,lw=5))
        room=SP(r["outer"]);sh=shadow(room,r["pillars"]+r["walls"],r["start"])
        for g in getattr(sh,"geoms",[sh]):
            if g.geom_type=="Polygon": a.add_patch(Polygon(list(g.exterior.coords),fc="#171a2b",ec="#5b74d8",lw=1))
        for p in r["pillars"]: a.add_patch(Polygon(p,fc=ST,ec=TXT,lw=1))
        for p in r["walls"]: a.add_patch(Polygon(p,fc="#4a4d5a",ec=TXT,lw=1))
        a.add_patch(Circle(r["start"],.34,fc=RED,ec=TXT));T(a,r["start"][0],r["start"][1]-.75,"start")
        for (x,y),n in r["ghosts"]: a.add_patch(Circle((x,y),.6 if "Lurk" not in n else .42,fc=COLD if "Lurk" not in n else VIO,ec=TXT));T(a,x,y+(.95 if y<max(ys)-1.6 else -.95),n)
        y=min(ys)-.9;a.annotate("",(max(xs),y),(min(xs),y),arrowprops=dict(arrowstyle="<->",color=TXT));T(a,(max(xs)+min(xs))/2,y-.4,"%.1f m"%(max(xs)-min(xs)))
        T(a,(max(xs)+min(xs))/2,max(ys)+.8,r["t"],WARM,12)
        f.savefig(O+"room-"+k+".png",facecolor=BG,bbox_inches="tight");plt.close(f)
def arc(a,mid,deg,r,c,al=.35,r0=.3): a.add_patch(Wedge((0,0),r,mid-deg/2,mid+deg/2,width=r-r0,fc=c,ec=c,alpha=al))
def body(a,r,c,n): a.add_patch(Circle((0,0),r,fc=c,ec=TXT,alpha=.9)); a.annotate("",(0,r+.35),(0,0),arrowprops=dict(arrowstyle="->",color=TXT)); T(a,0,-r-.3,n)
def built():
    A=[("Sweep\n0.62 s",90,140,2.35),("Late sweep\n1.02 s",90,140,2.35),("Hook left\n0.66 s",152,120,2.65),("Hook right\n0.66 s",28,120,2.65),("Blow down\n0.78 s",None,0,3.4)]
    f,ax=plt.subplots(1,6,figsize=(15,3.4),dpi=110);f.patch.set_facecolor(BG)
    for a,(n,m,d,r) in zip(ax,A):
        a.set_xlim(-2.9,2.9);a.set_ylim(-1.5,4.4);a.set_aspect("equal");a.axis("off")
        if m is None: a.add_patch(Rectangle((-.45,.2),.9,3.0,fc=COLD,ec=COLD,alpha=.35))
        else: arc(a,m,d,r,COLD)
        body(a,.6,"#3f78a8","");T(a,0,3.9,n);a.add_patch(Circle((0,1.75),.34,fc=RED,ec=TXT,alpha=.75))
    a=ax[5];a.set_xlim(-2.9,2.9);a.set_ylim(-1.5,5.4);a.set_aspect("equal");a.axis("off");a.add_patch(Rectangle((-.8,0),1.6,4.6,fc=VIO,alpha=.3));body(a,.42,"#6a5ec0","");T(a,0,5.0,"Lurker's leap\n0.72 s")
    f.savefig(O+"attacks-built.png",facecolor=BG,bbox_inches="tight");plt.close(f)
def ringer():
    f,a=axes((-6,6),(-3,7),(6.2,5.2));P=[octo((2.2,3.2),.55),octo((-2.6,2.4),.55)]
    disc=Point(0,0).buffer(5.5);sh=shadow(disc,P,(0,0))
    for r in(2,3.75,5.5): a.add_patch(Circle((0,0),r,fill=False,ec=WARM,lw=2,alpha=.9-r*.1))
    a.add_patch(Circle((0,0),5.5,fc=WARM,alpha=.12))
    for g in getattr(sh,"geoms",[sh]): a.add_patch(Polygon(list(g.exterior.coords),fc="#1c2036",ec="#5b74d8"))
    for p in P: a.add_patch(Polygon(p,fc=ST,ec=TXT))
    a.add_patch(Circle((3.05,4.35),.34,fc=RED,ec=TXT));T(a,4.6,5.2,"safe: the pillar\nstops the sound");body(a,.55,"#b98945","Bell-ringer");T(a,-3.9,5.7,"ring of sound, 5.5 m,\nruns out in 0.8 s",WARM)
    f.savefig(O+"enemy-bell-ringer.png",facecolor=BG,bbox_inches="tight");plt.close(f)
def glazier():
    f,a=axes((-6,6),(-3,6),(6.2,4.8));a.add_patch(Circle((-4.2,.4),.34,fc=RED,ec=TXT))
    pane=[(-.06,-.7),(.06,-.7),(.06,1.1),(-.06,1.1)];eye=(-3.8,.45)
    room=SP(rect(-6,-3,6,6));s=shadow(room,[pane],eye);a.add_patch(Polygon(list(s.exterior.coords),fc="#7a2230",alpha=.55))
    a.add_patch(Polygon(pane,fc="#ff6a5a",ec=TXT));T(a,0,1.6,"pane 1.8 m")
    a.add_patch(Circle((3.2,.4),.5,fc="#c85a4a",ec=TXT));T(a,3.2,-.5,"Glazier: can only be hit\nin the light of a pane")
    a.plot([-.5,.5],[.8,-.4],color=WARM,lw=3);T(a,-1.5,-1.4,"a stroke cuts the pane:\nthe upper part falls, the light changes",WARM)
    T(a,-4.2,-.4,"lantern")
    f.savefig(O+"enemy-glazier.png",facecolor=BG,bbox_inches="tight");plt.close(f)
def servers():
    f,a=axes((-6,6),(-2.6,4.6),(6.2,4.0))
    for x in(-2.4,2.4): a.add_patch(Circle((x,1.2),.34,fc=COLD,ec=TXT));a.annotate("",(x,-1.3),(x,.8),arrowprops=dict(arrowstyle="->",color=COLD))
    a.plot([-2.4,2.4],[1.2,1.2],color="#ff9a5c",lw=4);T(a,0,1.65,"glowing cord, 2.5 to 5 m");a.add_patch(Circle((0,-.9),.34,fc=RED,ec=TXT))
    a.plot([-.5,.6],[.4,2.0][::-1],color=WARM,lw=2,ls="--");T(a,2.4,3.0,"a stroke across the cord cuts it:\nboth fall over for 1.6 s",WARM);T(a,-4.3,-1.8,"they run past on both sides\nand the cord sweeps the room")
    f.savefig(O+"enemy-servers.png",facecolor=BG,bbox_inches="tight");plt.close(f)
def chandler():
    f,a=axes((-6,6),(-3,5),(6.2,4.3))
    tr=LineString([(-5,-1.5),(-2.5,1.5),(0,.4),(2.6,1.6)]).buffer(.55);a.add_patch(Polygon(list(tr.exterior.coords),fc="#e8d9a8",alpha=.7));T(a,-4.2,2.6,"wax, 1.1 m wide:\nhalf speed for the hunter")
    a.add_patch(Circle((2.6,1.6),.7,fc="#c9b06a",ec=TXT));T(a,2.6,2.7,"Chandler")
    a.add_patch(Circle((0,-1.2),.34,fc=RED,ec=TXT));a.add_patch(Circle((0,-.75),1.6,fill=False,ec=WARM,ls="--"));T(a,3.6,-1.9,"the lantern melts wax\nwithin 1.6 m in 1.2 s",WARM)
    f.savefig(O+"enemy-chandler.png",facecolor=BG,bbox_inches="tight");plt.close(f)
check();rooms();built();ringer();glazier();servers();chandler()
R=lambda ps:[[round(x,3),round(y,3)] for x,y in ps]
with open(os.path.join(D,"rooms.json"),"w") as f:
    f.write("{\n"+",\n".join(' "%s": '%k+json.dumps({"title":r["t"],"outer":R(r["outer"]),"pillars":[R(p) for p in r["pillars"]],"walls":[R(p) for p in r["walls"]],"start":r["start"],"ghosts":[{"at":p,"who":n} for p,n in r["ghosts"]]}) for k,r in ROOMS.items())+"\n}\n")
