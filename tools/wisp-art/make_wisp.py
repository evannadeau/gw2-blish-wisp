#!/usr/bin/env python3
"""Draws Wisp's wisp: the looping flame, its light and halo, the corner icons and the logo.
Pure standard library; Chrome turns the drawings into transparent PNGs.
Run: python3 tools/wisp-art/make_wisp.py [path to Chrome]
Writes src/Wisp/ref/wisp_flame.png (128 frames, 16 x 8), wisp_light.png, wisp_halo.png, wisp_icon.png, corner_icon_active.png,
corner_icon_inactive.png, achievement_icon.png (window emblems) and closest_tab_icon.png, and docs/images/logo.png. WispAnimation.cs holds the frame count and grid."""
import math,os,subprocess,sys,tempfile
from concurrent.futures import ThreadPoolExecutor
CHROME=sys.argv[1] if len(sys.argv)>1 else 'google-chrome'
ROOT=os.path.abspath(os.path.join(os.path.dirname(__file__),'..','..'))
D=tempfile.mkdtemp(prefix='wisp-art-')
N,COLS,PX=128,16,192
TAU=2*math.pi
def tongue(t,cx,cy,R,tip,amp,waves,cyc,ph,a,lean=0,rag=.12,breath=.05,grow=1.5,n=60):
    """a flame tongue at loop time t (0..1); every motion runs a whole number of cycles, so the loop has no seam"""
    H=(cy-tip)*(1+breath*math.sin(TAU*(cyc*t)+ph*1.7)); f=lambda s:(1-s)**a*(1+a*s)
    X=lambda s:cx+lean*s**1.5+amp*s**grow*(math.sin(TAU*(waves*s-cyc*t)+ph)+.35*math.sin(TAU*(2.1*waves*s-(cyc+1)*t)+ph*2.3))
    def edge(s,side): return 1+rag*min(1,s*3)*(math.sin(TAU*(3.1*s-(cyc+1)*t)+ph+side*2.1)+.6*math.sin(TAU*(6.3*s-(cyc+2)*t)+ph*3+side))
    L=[];Q=[]
    for i in range(n+1):
        s=i/n;e=1e-3;s0,s1=max(0,s-e),min(1,s+e);dx=X(s1)-X(s0);dy=-H*(s1-s0);l=math.hypot(dx,dy);nx,ny=-dy/l,dx/l;w=R*f(s);y=cy-H*s
        k=min(1,s*4); nx,ny=1+(nx-1)*k,ny*k
        L.append((X(s)-nx*w*edge(s,0),y-ny*w*edge(s,0))); Q.append((X(s)+nx*w*edge(s,1),y+ny*w*edge(s,1)))
    foot=[(cx+R*math.cos(math.pi*j/24),cy+R*math.sin(math.pi*j/24)) for j in range(1,24)]
    return 'M'+' L'.join(f'{x:.1f},{y:.1f}' for x,y in Q[::-1]+foot+L)+'Z'
def drift(t,x,y0,rise,size,ph,sway):
    """a small wisp that breaks off, rises and fades, once per loop"""
    u=(t+ph)%1; o=math.sin(math.pi*min(1,u*1.25))**1.2 if u<.8 else 0; y=y0-rise*u; cx=x+sway*math.sin(TAU*u*1.0+ph*9); k=size*(1-.45*u)
    p=[]; m=16
    for side in (1,-1):
        for i in (range(m+1) if side>0 else range(m,-1,-1)):
            s=i/m; w=k*math.sin(math.pi*s**.8)**1.2*.5; p.append((cx+side*w+k*.5*math.sin(3*s+u*6),y-k*2.6*(s-.5)))
    return o,'M'+' L'.join(f'{a:.1f},{b:.1f}' for a,b in p)+'Z'
X,Y,R=128,190,48
def frame(t,squash=1):
    def ribbon(t,cx,cy,R,tip,*a): return tongue(t,cx,cy,R,cy-(cy-tip)*squash,*a)
    back=[ribbon(t,123,192,52,16,11,.9,2,.2,1.5),ribbon(t,101,194,26,78,8,.8,3,2.1,1.3,-13),ribbon(t,156,194,26,64,9,.9,2,3.9,1.3,13)]
    mid=[ribbon(t,122,192,43,42,9,.95,2,.5,1.6),ribbon(t,154,192,18,92,6,.9,3,4.2,1.3,10),ribbon(t,102,192,17,104,5,.8,3,2.4,1.3,-9)]
    front=[ribbon(t,123,192,35,74,7,1,2,.8,1.7),ribbon(t,148,192,16,118,4,.9,3,4.6,1.4,6)]
    dr=[drift(t,121,46,34,9,0,6),drift(t,160,84,46,7,.37,5),drift(t,96,98,50,6,.7,5)]
    return back,mid,front,dr
P=lambda L:''.join(f'<path d="{p}"/>' for p in L)
def defs(i):
    return f'''<linearGradient id="B{i}" gradientUnits="userSpaceOnUse" x1="0" y1="{Y}" x2="0" y2="14"><stop offset="0" stop-color="#5cc8ff"/><stop offset=".55" stop-color="#1c8dff"/><stop offset="1" stop-color="#1c7dff" stop-opacity=".45"/></linearGradient>
<linearGradient id="M{i}" gradientUnits="userSpaceOnUse" x1="0" y1="{Y}" x2="0" y2="44"><stop offset="0" stop-color="#e6f8ff"/><stop offset=".6" stop-color="#5cc8ff"/><stop offset="1" stop-color="#5cc8ff" stop-opacity=".55"/></linearGradient>
<linearGradient id="F{i}" gradientUnits="userSpaceOnUse" x1="0" y1="{Y}" x2="0" y2="78"><stop offset="0" stop-color="#fff"/><stop offset="1" stop-color="#e9fbff" stop-opacity=".75"/></linearGradient>
<radialGradient id="O{i}" gradientUnits="userSpaceOnUse" cx="{X}" cy="{Y}" r="{R}"><stop offset="0" stop-color="#fff"/><stop offset=".6" stop-color="#f4fcff"/><stop offset=".9" stop-color="#d3f1ff"/><stop offset="1" stop-color="#a6e2ff"/></radialGradient>
<filter id="q{i}" x="-40%" y="-40%" width="180%" height="180%"><feGaussianBlur stdDeviation="5"/></filter><filter id="z{i}"><feGaussianBlur stdDeviation=".8"/></filter>'''
def body(t,i,icon=0,squash=1):
    b,m,f,d=frame(t,squash); sil=P(b)+f'<circle cx="{X}" cy="{Y}" r="{R}"/>'; loose=''.join(f'<path d="{p}" opacity="{o:.2f}"/>' for o,p in d)
    s=''
    if icon: s+=f'<g fill="#071a33" stroke="#071a33" stroke-width="{icon}" stroke-linejoin="round">{sil}</g>'
    else: s+=f'<g filter="url(#q{i})" fill="#04203f" opacity=".35">{sil}</g><g filter="url(#q{i})" fill="#1c8dff" opacity=".75">{sil}</g>'
    if not icon: s+=f'<g filter="url(#z{i})" fill="#62c4ff">{loose}</g>'
    return s+f'<g filter="url(#z{i})"><g fill="url(#B{i})">{P(b)}</g><g fill="url(#M{i})">{P(m)}</g><g fill="url(#F{i})">{P(f)}</g></g><circle cx="{X}" cy="{Y}" r="{R}" fill="url(#O{i})"/><ellipse cx="{X}" cy="{Y-28}" rx="{R*.72}" ry="{R*.8}" fill="#f4fcff" opacity=".8" filter="url(#q{i})"/>'
def page(name,w,h,inner,vb=None): open(f'{D}/{name}.html','w').write(f'<body style="margin:0;background:transparent"><svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="{vb or f"0 0 {w} {h}"}" style="display:block">{inner}</svg>')
S=(COLS*PX,N//COLS*PX); cells=''
for k in range(N): cells+=f'<svg x="{k%COLS*PX}" y="{k//COLS*PX}" width="{PX}" height="{PX}" viewBox="0 0 256 256">{body(k/N,"a")}</svg>'
page('flame',*S,f'<defs>{defs("a")}</defs>'+cells)
page('light',PX,PX,f'''<defs><radialGradient id="H" gradientUnits="userSpaceOnUse" cx="{X}" cy="{Y-8}" r="64"><stop offset="0" stop-color="#fff"/><stop offset=".45" stop-color="#fff" stop-opacity=".95"/><stop offset=".72" stop-color="#8fdcff" stop-opacity=".55"/><stop offset="1" stop-color="#2a97ff" stop-opacity="0"/></radialGradient></defs><circle cx="{X}" cy="{Y-8}" r="64" fill="url(#H)"/>''','0 0 256 256')
page('logo',256,256,f'<defs>{defs("l")}</defs>'+body(.02,'l',12),'-2 -2 260 260')
icon=body(.02,'i',15,.72)
page('icon',32,32,f'<defs>{defs("i")}</defs>'+icon,'30 50 196 196')
# The corner icon is the same drawing in the plain light grey of Blish's other corner icons; it brightens under the mouse.
def plain(slope): return ''.join(f'<feFunc{c} type="table" tableValues="0 0 {.42*slope} {.6*slope} {.7*slope} {.77*slope} {.83*slope} {.88*slope} {.93*slope} {.97*slope} {slope}"/>' for c in 'RGB')
for name,slope in (('corner',.84),('corner2',1)):
    page(name,32,32,f'<defs>{defs("i")}<filter id="plain" color-interpolation-filters="sRGB"><feColorMatrix type="saturate" values="0"/><feComponentTransfer>{plain(slope)}</feComponentTransfer></filter></defs><g filter="url(#plain)">{icon}</g>','30 50 196 196')
page('emblem',64,64,f'<defs>{defs("e")}</defs>'+body(.02,'e',9),'-2 -2 260 260')
# Closest to done: a ring nearly full, in the grey of the other tab icons.
ring=2*math.pi*62
page('closest',64,64,f'''<g fill="none" stroke-linecap="butt"><circle cx="128" cy="128" r="62" stroke="#c9c5bf" stroke-opacity=".28" stroke-width="26"/><circle cx="128" cy="128" r="62" stroke="#c9c5bf" stroke-width="26" stroke-dasharray="{ring*.85:.1f} {ring:.1f}" transform="rotate(-90 128 128)"/></g><circle cx="128" cy="128" r="17" fill="#c9c5bf"/>''','0 0 256 256')
page('halo',PX,PX,'''<defs><radialGradient id="H" gradientUnits="userSpaceOnUse" cx="128" cy="128" r="126"><stop offset="0" stop-color="#7fd0ff" stop-opacity=".8"/><stop offset=".35" stop-color="#3aa2ff" stop-opacity=".5"/><stop offset=".65" stop-color="#1c8dff" stop-opacity=".16"/><stop offset="1" stop-color="#1c8dff" stop-opacity="0"/></radialGradient></defs><circle cx="128" cy="128" r="126" fill="url(#H)"/>''','0 0 256 256')
def shot(job):
    name,size,out=job
    subprocess.run([CHROME,'--headless=new','--disable-gpu','--hide-scrollbars',f'--user-data-dir={D}/profile-{name}','--default-background-color=00000000','--window-size=%d,%d'%(size if isinstance(size,tuple) else (size,size)),f'--screenshot={os.path.join(ROOT,out)}',f'file://{D}/{name}.html'],check=True,timeout=120,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    print(out)
R='src/Wisp/ref/'
with ThreadPoolExecutor(6) as pool:
    list(pool.map(shot,[('flame',S,R+'wisp_flame.png'),('light',PX,R+'wisp_light.png'),('halo',PX,R+'wisp_halo.png'),('icon',32,R+'wisp_icon.png'),('corner',32,R+'corner_icon_inactive.png'),('corner2',32,R+'corner_icon_active.png'),('emblem',64,R+'achievement_icon.png'),('closest',64,R+'closest_tab_icon.png'),('logo',256,'docs/images/logo.png')]))
