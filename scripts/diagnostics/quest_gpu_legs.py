# quest_gpu_legs.py <folder> <label>...  Per-leg GPU time and stale frames from the runtime's 1 Hz VrApi line.
# Legs run back to back, so they are placed backwards from the time the receipt was completed (first line after the last leg).
import json,re,sys,datetime as D,os
T=sys.argv[1]+'/'
def pct(v,p): v=sorted(v); return v[min(len(v)-1,int(p*len(v)))] if v else float('nan')
for label in sys.argv[2:]:
    r=json.load(open(T+label+'.json')); rows=[]
    for line in open(T+label+'.log',encoding='utf8',errors='replace'):
        m=re.match(r'(\d\d-\d\d \d\d:\d\d:\d\d\.\d+).*VrApi\s*: FPS=(\d+)/',line)
        if not m: continue
        g=lambda k:float(re.search(r'[, ]'+k+r'=([\d.]+)',line)[1])
        rows.append((D.datetime.strptime(f"{r['utc'][:4]}-{m[1]}",'%Y-%m-%d %H:%M:%S.%f'),int(m[2]),g('App'),g('Stale'),g('Temp'),re.search(r'CPU\d/GPU=[^,]*,[^,]*',line)[0]))
    print(label,'runtime lines',len(rows),rows[0][0].time(),rows[-1][0].time())
    start=D.datetime.fromisoformat(r['utc'][:19]).replace(tzinfo=D.timezone.utc).astimezone().replace(tzinfo=None)
    total=sum(l['seconds'] for l in r['legs']); print(' receipt utc local',start.time(),'legs total',round(total))
    # Find the offset whose per-leg mean FPS best matches the receipt; report the misfit so a bad match is visible.
    def split(t0):
        out=[];t=t0
        for l in r['legs']:
            e=t+D.timedelta(seconds=l['seconds']); out.append([x for x in rows if t+D.timedelta(seconds=1)<=x[0]<e]); t=e
        return out
    def misfit(t0): return sum(abs(sum(x[1] for x in s)/len(s)-l['fps']) if s else 99 for s,l in zip(split(t0),r['legs']))/len(r['legs'])
    best=min((rows[0][0]+D.timedelta(seconds=k) for k in range(0,int((rows[-1][0]-rows[0][0]).total_seconds()-total)+15)),key=misfit)
    print(' legs start',best.time(),'mean FPS misfit',round(misfit(best),2))
    for s,l in zip(split(best),r['legs']):
        a=[x[2] for x in s]; print(f"{l['name']:17} fps {l['fps']:5.1f} | GPU ms p50 {pct(a,.5):5.2f} p95 {pct(a,.95):5.2f} | stale/s {sum(x[3] for x in s)/len(s):5.1f} | {s[-1][4]}C {s[-1][5]}")
