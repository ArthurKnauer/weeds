# CPU estimate of the terrain-hidden share of grass area in view, per pose.
import numpy as np, sys
def h32(x,y):
    x=x.astype(np.int64)&0xffffffff; y=y.astype(np.int64)&0xffffffff
    h=((x*2376512323)&0xffffffff)^((y*3625107521)&0xffffffff)
    h^=h>>13; h=(h*1274126177)&0xffffffff; h^=h>>16
    return (h>>8)*(1.0/16777216.0)
def vn(px,py):
    ix=np.floor(px); iy=np.floor(py); fx=px-ix; fy=py-iy
    cx=ix.astype(np.int64); cy=iy.astype(np.int64)
    a=h32(cx,cy); b=h32(cx+1,cy); c=h32(cx,cy+1); d=h32(cx+1,cy+1)
    ux=fx**3*(fx*(fx*6-15)+10); uy=fy**3*(fy*(fy*6-15)+10)
    l1=a+(b-a)*ux; l2=c+(d-c)*ux; return l1+(l2-l1)*uy
def fbm(px,py):
    s=0; amp=.5
    for i in range(4):
        s=s+vn(px,py)*amp; px=px*2.03+17.13; py=py*2.03+9.71; amp*=.5
    return s/0.9375
def H(x,z):
    return (fbm(x*.0045,z*.0045)-.5)*34+(vn(x*.025+31.7,z*.025+7.3)-.5)*1.6
R=180.0; plant=1.0
def hidden_share(x0,z0,yaw_deg,eye=1.65,fov=100):
    # yaw 0 looks toward -z (Godot), positive yaw turns left (toward -x)
    e=np.array([x0,H(np.array(x0),np.array(z0))+eye,z0])
    yaw=np.radians(yaw_deg)
    angs=yaw+np.radians(np.linspace(-fov/2,fov/2,61))
    ds=np.arange(2,R,1.0)
    A,D=np.meshgrid(angs,ds,indexing='ij')
    X=x0-np.sin(A)*D; Z=z0-np.cos(A)*D
    G=H(X,Z)
    slope=(G+plant-e[1])/D
    terr=(G-e[1])/D
    # horizon: running max of terrain slope before each sample
    hor=np.maximum.accumulate(np.concatenate([np.full((A.shape[0],1),-1e9),terr[:,:-1]],1),axis=1)
    hid=slope<hor
    w=D*np.where(D<40,1.0,(40/D)**1.0)  # area weight times a guessed density falloff
    return (hid*w).sum()/w.sum()
if __name__=="__main__":
    rng=np.random.default_rng(1)
    res=[]
    for i in range(400):
        x,z,y=rng.uniform(-2000,2000),rng.uniform(-2000,2000),rng.uniform(0,360)
        res.append((hidden_share(x,z,y),x,z,y))
    s=np.array([r[0] for r in res])
    print("random poses: mean %.3f median %.3f p75 %.3f p90 %.3f max %.3f"%(s.mean(),np.median(s),np.percentile(s,75),np.percentile(s,90),s.max()))
    res.sort()
    for r in [res[len(res)//2],res[int(len(res)*.75)],res[int(len(res)*.9)],res[-1]]:
        print("share %.3f pos=%.0f,%.0f yaw=%.0f"%r)
