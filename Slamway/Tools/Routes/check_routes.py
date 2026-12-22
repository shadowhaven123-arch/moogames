import sys,math,numpy as np
R={"Meridian":[(0,-380,110),(0,100,400),(70,480,400),(70,850,110),(480,850,110),(480,230,115),(120,230,350),(-180,300,350),(-450,300,115),(-450,-380,110)],
"Saltwind":[(0,-450,120),(20,0,500),(90,420,300),(40,800,250),(-60,1050,110),(-480,1050,110),(-480,600,115),(-900,600,110),(-900,-50,120),(-480,-50,110),(-480,-450,110)],
"Cinder":[(0,-480,110),(0,500,110),(300,500,115),(300,900,110),(760,900,110),(760,420,105),(1120,420,110),(1120,-60,120),(620,-60,115),(620,-480,110)]}
for name,C in R.items():
    n=len(C);P=[np.array(c[:2],float) for c in C];S=[];E=[];A=[]
    for i in range(n):
        a=P[i]-P[i-1];a/=np.linalg.norm(a);b=P[(i+1)%n]-P[i];b/=np.linalg.norm(b)
        t=math.atan2(a[0]*b[1]-a[1]*b[0],a@b);cut=C[i][2]*math.tan(abs(t)/2);S.append(P[i]-a*cut);E.append(P[i]+b*cut);A.append(t)
    d=0;pts=[];print(name)
    for i in range(n):
        j=(i+1)%n;v=S[j]-E[i];L=np.linalg.norm(v);assert v@(P[j]-P[i])>0,(name,i)
        arc=abs(A[j])*C[j][2];print(f"  straight {d:5.0f}-{d+L:5.0f}  bend {j} {'L' if A[j]>0 else 'R'} {math.degrees(abs(A[j])):.0f} r{C[j][2]} to {d+L+arc:5.0f}")
        for s in np.arange(0,L,3): pts.append((*(E[i]+v/L*s),d+s))
        u=v/L;s0=math.copysign(1,A[j]);c=S[j]+np.array([-u[1],u[0]])*C[j][2]*s0
        for s in np.arange(0,arc,3):
            w=s/C[j][2]*s0;r=S[j]-c;pts.append((c[0]+r[0]*math.cos(w)-r[1]*math.sin(w),c[1]+r[0]*math.sin(w)+r[1]*math.cos(w),d+L+s))
        d+=L+arc
    q=np.array(pts);g=np.abs((q[:,None,2]-q[None,:,2]+d/2)%d-d/2);D=np.hypot(q[:,None,0]-q[None,:,0],q[:,None,1]-q[None,:,1]);D[g<330]=9999
    k=np.unravel_index(D.argmin(),D.shape);print(f"  length {d:.0f}, closest {D.min():.0f} m at {q[k[0],2]:.0f}/{q[k[1],2]:.0f}")
