import sys, numpy as np
from PIL import Image
def map_coordinates(img,c,order=1,mode='nearest'):
    yy,xx=c; H,W=img.shape
    xx=np.clip(xx,0,W-1.001); yy=np.clip(yy,0,H-1.001)
    x0=np.floor(xx).astype(int); y0=np.floor(yy).astype(int); fx=xx-x0; fy=yy-y0
    a=img[y0,x0]*(1-fx)+img[y0,x0+1]*fx; b=img[y0+1,x0]*(1-fx)+img[y0+1,x0+1]*fx
    return a*(1-fy)+b*fy
d=sys.argv[1]; sign=float(sys.argv[2]) if len(sys.argv)>2 else 1; pitch=np.radians(float(sys.argv[3]) if len(sys.argv)>3 else 0)
H,W=900,1600; f=(H/2)/np.tan(np.radians(36)); th=sign*np.radians(20/60)
y,x=np.mgrid[0:H,0:W].astype(np.float64)
dx=(x+0.5-W/2)/f; dy=-(y+0.5-H/2)/f; dz=-np.ones_like(dx)
def rx(a,v):
    X,Y,Z=v; c,s=np.cos(a),np.sin(a); return X, c*Y-s*Z, s*Y+c*Z
def ry(a,v):
    X,Y,Z=v; c,s=np.cos(a),np.sin(a); return c*X+s*Z, Y, -s*X+c*Z
X,Y,Z=rx(-pitch,ry(th,rx(pitch,(dx,dy,dz))))
px=-X/Z*f+W/2-0.5; py=Y/Z*f+H/2-0.5
def L(i): return np.asarray(Image.open(f"{d}/f{i:08d}.png").convert('L'),dtype=np.float32)
bands={'clouds':(110,250),'horizon':(250,335)}
res={k:[] for k in bands}
prev=L(69)
for i in range(70,129):
    cur=L(i)
    w=map_coordinates(prev,[py,px],order=1,mode='nearest')
    e=np.abs(cur-w)
    for k,(a,b) in bands.items(): res[k].append(e[a:b,60:1540].mean())
    prev=cur
print(d.split('/')[-1], ' '.join(f"{k}: {np.mean(v):.3f}" for k,v in res.items()))
if len(sys.argv)>4:
    prev=L(99); cur=L(100); w=map_coordinates(prev,[py,px]); e=np.clip(np.abs(cur-w)*16,0,255).astype(np.uint8)
    Image.fromarray(e[100:400,300:1300]).save(sys.argv[4])
