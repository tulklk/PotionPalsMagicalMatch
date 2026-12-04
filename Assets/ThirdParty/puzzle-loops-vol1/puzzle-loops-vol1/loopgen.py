# Code-synthesized seamless BGM loops (numpy only, no samples, no AI model).
import numpy as np, scipy.io.wavfile as wf, json, sys
SR=44100
def mtof(m): return 440*2**((m-69)/12)
def env(n,a,d,s,r):
    a,d,r=int(a*SR),int(d*SR),int(r*SR); e=np.full(n,s,float)
    a=min(a,n); e[:a]=np.linspace(0,1,a,endpoint=False)
    dd=min(d,n-a); e[a:a+dd]=np.linspace(1,s,dd,endpoint=False)
    r=min(r,n); e[n-r:]*=np.linspace(1,0,r); return e
def make(cfg):
    rng=np.random.default_rng(cfg['seed']); BEAT=60/cfg['bpm']; BAR=4*BEAT
    prog=cfg['prog']; bars=cfg['bars']; Lsec=bars*BAR; N=int(round(Lsec*SR)); tail=int(8*SR)
    L=np.zeros(N+tail); R=np.zeros(N+tail)
    def add(x,t,pan=0.5,g=1.0):
        i=int(t*SR); j=min(len(L),i+len(x)); x=x[:j-i]*g
        L[i:j]+=x*np.cos(pan*np.pi/2); R[i:j]+=x*np.sin(pan*np.pi/2)
    def pad(f,dur,v):
        n=int(dur*SR); t=np.arange(n)/SR; x=np.zeros(n)
        for dt in (-0.07,0,0.06):
            ff=f*2**(dt/12); ph=rng.random()*6.28
            x+=np.sin(2*np.pi*ff*t+ph)+0.35*np.sin(4*np.pi*ff*t+ph)+cfg.get('padbright',0.15)*np.sin(6*np.pi*ff*t)
        return x/3*env(n,1.0,0.5,0.8,1.0)*v
    def pluck(f,dur,v):
        n=int(dur*SR); t=np.arange(n)/SR; x=np.zeros(n)
        for h in range(1,7): x+=np.sin(2*np.pi*f*h*t)*np.exp(-t*(3+h*2.5))/h
        return x*v*env(n,0.002,0.05,1,0.05)
    def bell(f,dur,v):
        n=int(dur*SR); t=np.arange(n)/SR; I=2.0*np.exp(-t*3)
        return np.sin(2*np.pi*f*t+I*np.sin(2*np.pi*f*cfg.get('bellratio',3.5)*t))*np.exp(-t*2.2)*v*env(n,0.004,0.05,1,0.08)
    def bass(f,dur,v):
        n=int(dur*SR); t=np.arange(n)/SR
        return (np.sin(2*np.pi*f*t)+0.3*np.tanh(3*np.sin(2*np.pi*f*t)))*v*env(n,0.01,0.2,0.7,0.1)
    def kick(v):
        n=int(0.35*SR); t=np.arange(n)/SR; f=45+90*np.exp(-t*30)
        return np.sin(2*np.pi*np.cumsum(f)/SR)*np.exp(-t*9)*v
    def hat(v):
        n=int(0.06*SR); x=np.diff(np.concatenate([[0],rng.uniform(-1,1,n)]))
        return x*np.exp(-np.arange(n)/SR*70)*v
    scale=cfg['scale']; mn=len(scale)//2
    for b in range(bars):
        t=b*BAR; root,ch=prog[b%len(prog)]; sec=(b//(len(prog)*2))%4  # 4 sections cycle: sparse, groove, lead, groove
        for m in ch: add(pad(mtof(m-12),BAR+0.8,cfg['padv']),t,0.3+0.4*rng.random())
        if sec>0:
            for k in range(4): add(bass(mtof(root-12),BEAT*0.9,0.26),t+k*BEAT)
        arp=ch+[ch[1]+12,ch[2]+12]; pat=cfg['arp'] if b%2==0 else cfg['arp'][::-1]
        for k,s in enumerate(pat): add(pluck(mtof(arp[s]),BEAT*0.8,0.17),t+k*BEAT/2,0.25 if k%2 else 0.75)
        if sec in (1,2) and cfg.get('drums',True):
            for k in range(4):
                if k in (0,2): add(kick(0.45),t+k*BEAT)
                add(hat(0.07),t+k*BEAT+BEAT/2,0.6)
        if sec>=2:
            rhy=[(0,1.5),(1.5,0.5),(2,2)] if b%4!=3 else [(0,1),(1,1),(2,1),(3,1)]
            for off,d in rhy:
                mn=int(np.clip(mn+rng.choice([-2,-1,-1,0,1,1,2]),0,len(scale)-1))
                if off==0:
                    c=[i for i,s in enumerate(scale) if s%12 in [x%12 for x in ch]]; mn=min(c,key=lambda i:abs(i-mn))
                add(bell(mtof(scale[mn]),d*BEAT+0.6,0.15),t+off*BEAT,0.55)
    def verb(x):
        y=x.copy()
        for d,g in ((0.031,0.5),(0.047,0.4),(0.071,0.33),(0.113,0.27),(0.173,0.2),(0.257,0.15),(0.36,0.1)):
            k=int(d*SR); y[k:]+=x[:-k]*g
        return y
    L2=L+0.35*verb(L); R2=R+0.35*verb(np.roll(R,int(0.011*SR)))
    st=np.stack([L2,R2],1)
    loop=st[:N].copy(); loop[:tail]+=st[N:N+tail]  # wrap tail -> seamless
    loop=np.tanh(loop/np.abs(loop).max()*1.2)/np.tanh(1.2)*0.89
    return loop,Lsec
P={'Dmaj':[(50,[62,66,69,73]),(47,[62,66,69,71]),(43,[62,67,71,74]),(45,[61,64,69,73])],
   'Am':[(45,[60,64,69,71]),(41,[60,65,69,72]),(43,[62,67,71,74]),(40,[59,64,67,71])],
   'F':[(41,[60,65,69,72]),(43,[62,65,70,74]),(45,[60,64,69,72]),(46,[62,65,70,74])],
   'Em':[(40,[59,64,67,71]),(36,[60,64,67,71]),(38,[62,66,69,74]),(35,[59,63,66,71])]}
TR=[('01_tide_clock_puzzle',dict(seed=1,bpm=92,prog=P['Dmaj'],bars=48,scale=[62,64,66,69,71,74,76,78,81],arp=[0,2,1,3,2,4,3,5],padv=0.07)),
    ('02_quiet_library',dict(seed=2,bpm=76,prog=P['Am'],bars=40,scale=[60,62,64,67,69,72,74,76,79],arp=[0,1,2,3,4,3,2,1],padv=0.08,drums=False)),
    ('03_bright_tiles',dict(seed=3,bpm=108,prog=P['F'],bars=56,scale=[60,62,65,67,69,72,74,77,79],arp=[0,2,4,2,1,3,5,3],padv=0.06,bellratio=2.0)),
    ('04_night_lab',dict(seed=4,bpm=84,prog=P['Em'],bars=44,scale=[59,62,64,66,67,71,74,76,78],arp=[0,3,1,4,2,5,1,3],padv=0.08,padbright=0.3))]
meta=[]
for name,cfg in TR:
    x,sec=make(cfg); wf.write(name+'_loop.wav',SR,(x*32767).astype(np.int16))
    j=np.abs(x[-1]-x[0]).max(); meta.append(dict(file=name+'_loop.wav',bpm=cfg['bpm'],bars=cfg['bars'],seconds=round(sec,2),edge_jump=round(float(j),4)))
    print(meta[-1]); sys.stdout.flush()
json.dump(meta,open('tracks.json','w'),indent=1)
