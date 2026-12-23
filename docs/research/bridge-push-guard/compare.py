import subprocess,os,re,json,statistics as st,sys,random
# python3 compare.py WORK LIB 'before after copy' 'sourcegen emit' ROUNDS [FILTER]
# WORK is build.py's folder, LIB the folder of libxlua.so. The first build is the base.
D=sys.argv[1]+'/'; SO=sys.argv[2]
V=sys.argv[3].split(); modes=sys.argv[4].split(); rounds=int(sys.argv[5]); flt=sys.argv[6:]
res={}
for r in range(rounds):
    for m in modes:
        order=V[r%len(V):]+V[:r%len(V)]; order=order[::-1] if (r//len(V))%2 else order
        for v in order:
            env=dict(os.environ,LD_LIBRARY_PATH=SO)
            o=subprocess.run(['mono',D+v+'/out/bin/'+m+'/XLuaBench.exe','--mode',m,'--runs','5','--warmup','1','--scale',os.environ.get('SCALE','0.25'),'--groups',os.environ.get('GROUPS','cs_lua,table')]+(['--filter',flt[0]] if flt else []),env=env,capture_output=True,text=True).stdout
            for l in o.splitlines():
                if l.startswith('XLUA_BENCH {'):
                    d=json.loads(l[11:]); res.setdefault((m,d['name']),{}).setdefault(v,[]).append(d['min_ns_per_op'])
json.dump({'|'.join(k):v for k,v in res.items()},open(D+'last.json','w'))
for (m,n),d in res.items():
    a=d[V[0]]; o='%-14s %-24s %6.0f'%(m,n,st.median(a))
    for v in V[1:]:
        rat=[y/x for x,y in zip(a,d[v])]; o+='  | %s %6.0f med %+5.1f%% min %+5.1f%% paired %+5.1f%%'%(v,st.median(d[v]),100*(st.median(d[v])/st.median(a)-1),100*(min(d[v])/min(a)-1),100*(st.median(rat)-1))
    print(o)
