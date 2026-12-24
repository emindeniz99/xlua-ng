"""Random class families of three levels: a generic base, overrides and `new` members, generic methods, hidden fields and
properties, nested types, explicit interface members, attributes and names that are Lua or C# keywords (run.py)."""
from shapes import G,PRE
KW=["end","function","local","class","event","nil","then","params","int","repeat","until","and"]
def esc(n): return "@"+n if n in("class","event","params","int") else n
class H(G):
    def m(s,name,mods,ps,ret,ident,tp="",cons="",body=True):
        return "  public %s%s %s%s(%s)%s%s\n"%(mods,ret,esc(name),tp,s.decl(ps),cons," { "+s.body(ident,ps,ret)+"}" if body else ";")
    def lcall(s,name,ps,static=False,n=6,gen=None):
        nm=name if name.isalnum() and name not in KW else None
        for _ in range(n):
            a=s.largs(ps); f=("CS.%s"%s.path if static else "o")
            if nm: e=f+(".%s(%s)"%(name,", ".join(a)) if static else ":%s(%s)"%(name,", ".join(a)))
            else: e=f+"['%s'](%s)"%(name,", ".join((["o"] if not static else [])+a))
            s.n+=1; lab="%d %s"%(s.n,e)
            s.calls.append("T([==[%s]==],function() local o=N[%r] and N[%r]() return %s end)"%(lab,s.path,s.path,e))
            if name not in KW and all(p[0] in("","in ","params ") for p in ps): s.calls.append("Q([==[%s]==],%s,%r,function() return %s end)"%(lab,"typeof(CS.%s)"%s.path if static else "N[%r] and N[%r]()"%(s.path,s.path),name,", ".join(a)))
    def get(s,e,stmt=False,setup=""):
        s.n+=1; s.calls.append("T([==[%d %s]==],function() local o=N[%r] and N[%r]() %s %s end)"%(s.n,e,s.path,s.path,"" if stmt else "return",e))
    def attr(s,virtual):
        r=s.r.random()
        return "[BlackList] " if r<.04 else "[Obsolete] " if r<.08 else "[Obsolete(\"x\"%s)] "%("" if virtual else ", true") if r<.1 else ""
    def family(s,k):
        """class F{k}A -> F{k}B -> F{k}C; A may be generic closed by B."""
        out=""; r=s.r
        gen=r.random()<.35; a="F%dA"%k; b="F%dB"%k; c="F%dC"%k
        T=s.ty() if gen else None
        while gen and T in("LuaTable",): T=s.ty()
        base=a+("<"+T+">" if gen else ""); A=a+("<T>" if gen else "")
        def sub(ps): return [[p[0],T if p[1]=="T" else p[1].replace("T[]",T+"[]") if p[1]=="T[]" else p[1],p[2]] for p in ps]
        # virtual slots
        slots=[]; seen={}
        la,lb,lc="","",""
        names=["M0","M1","M2"]
        def fresh(name,level,ps):
            sg=(s.sig(sub(ps)))
            if sg in seen.setdefault(name,{}): return False
            seen[name][sg]=level; return True
        shape={}
        for i in range(r.randint(2,5)):
            n=r.choice(names); ps=s.params(shape.get(n)); 
            if gen:
                for p in ps:
                    if r.random()<.4 and p[2] is None and p[0]!="params ": p[1]="T"
            if not fresh(n,0,ps): continue
            shape.setdefault(n,sub(ps)); ret=r.choice(["void",s.ty()]); v=r.choice(["virtual ","virtual ",""]); i_="%s.%s#%d"%(a,n,len(slots))
            slots.append((n,ps,ret,v)); la+=s.m(n,v,ps,ret,i_).replace("public ",s.attr(v)+"public ",1)
        for lvl,nm in((1,b),(2,c)):
            t=""
            for j,(n,ps,ret,v) in enumerate(slots):
                x=r.random(); ps2=sub(ps)
                if any(p[1].endswith("[,][]") for p in ps2): continue
                if v and x<.4: t+=s.m(n,"override ",ps2,ret,"%s.%s#%d"%(nm,n,j))
                elif x<.5:
                    ret2=r.choice(["void",s.ty()]); t+=s.m(n,"new "+r.choice(["","virtual "]),ps2,ret2,"%s.%s#%dnew"%(nm,n,j))
                    slots[j]=(n,ps2,ret2,"virtual " if "new virtual" in t.split("\n")[-2] else "")
                elif gen and lvl==1: slots[j]=(n,ps2,ret,v)
            if gen and lvl==1: slots=[(n,sub(ps),ret,v) for n,ps,ret,v in slots]
            for i in range(r.randint(0,3)):
                n=r.choice(names); ps=s.params(shape.get(n))
                if not fresh(n,lvl,ps): continue
                ret=r.choice(["void",s.ty()]); v=r.choice(["virtual ",""]); 
                t+=s.m(n,v,ps,ret,"%s.%s#%d"%(nm,n,len(slots))); slots.append((n,ps,ret,v))
            if lvl==1: lb=t
            else: lc=t
        # generic methods
        for i in range(r.randint(0,3)):
            n=r.choice(names+["GM"]); con=r.choice(["A","A","I1","B","List<int>","A, new()","A, I1","class","struct","","Enum"]); 
            form=r.choice([["T1"],["T1","int"],["string","T1"],["T1[]"],["List<T1>"],["T1","T1"]]); ps=[["",f,None] for f in form]; key=("g",tuple(form),)
            if key in seen.setdefault(n,{}): continue
            seen[n][key]=0; ident="%s.%s<%s>"%(b,n,con); st=False
            txt="  public %s %s<T1>(%s)%s { Fz.L(\"%s(%s)\", (object)p0); return %s; }\n"%("string",n,", ".join("%s p%d"%(f,i) for i,f in enumerate(form))," where T1 : "+con if con else "",ident,",".join(form),'"g"')
            lb+=txt; T1={"A":"A","B":"B","I1":"I1","List<int>":"List<int>","A, new()":"A","A, I1":"B"}.get(con,"A")
            s._gcalls=getattr(s,"_gcalls",[]); s._gcalls.append((n,[["",f.replace("T1",T1) if "<" not in f and "[" not in f else {"T1[]":"A[]","List<T1>":"List<S2>"}[f],None] for f in form]))
        # fields and properties, hidden
        mem=[]
        for i in range(r.randint(1,3)):
            t0=s.ty(); n="f%d"%i; la+="  public %s%s %s = Fz.Mk<%s>();\n"%(r.choice(["","","static "]),t0,n,t0); mem.append((n,t0))
            if r.random()<.35:
                t1=s.near(t0); lb+="  public new %s%s %s = Fz.Mk<%s>();\n"%(r.choice(["","static "]),t1,n,t1); mem.append((n,t1))
            if r.random()<.2: lc+="  public new %s %s { get { Fz.L(\"C.get %s\"); return Fz.Mk<%s>(); } }\n"%(t0,n,n,t0)
        for i in range(r.randint(0,2)):
            t0=s.ty(); n="p%d"%i; la+="  %spublic virtual %s %s { get { Fz.L(\"A.get %s\"); return Fz.Mk<%s>(); } set { Fz.L(\"A.set %s\", value); } }\n"%(s.attr("virtual"),t0,n,n,t0,n); mem.append((n,t0))
            x=r.random()
            if x<.3: lb+="  public override %s %s { get { Fz.L(\"B.get %s\"); return Fz.Mk<%s>(); } }\n"%(t0,n,n,t0)
            elif x<.6: lb+="  public override %s %s { set { Fz.L(\"B.set %s\", value); } }\n"%(t0,n,n)
            elif x<.75: t1=s.ty(); lb+="  public new %s %s { get { Fz.L(\"Bn.get %s\"); return Fz.Mk<%s>(); } }\n"%(t1,n,n,t1)
        for i in range(r.randint(0,1)):
            t0=s.ty(); n=r.choice(KW); la+="  public %s %s = Fz.Mk<%s>();\n"%(t0,esc(n),t0); mem.append((n,t0))
        if r.random()<.5: n=r.choice(["XK","end","class","then"]); ps=s.params(); lb+=s.m(n,r.choice(["","static "]),ps,"int","B."+n) if n not in [x[0] for x in mem] else ""; s._kw=(n,ps)
        # indexers
        ix=[]
        if r.random()<.6:
            t0=s.ty(); v=s.ty(); ix.append((t0,v)); la+="  public virtual %s this[%s k] { get { Fz.L(\"A.iget\", k); return Fz.Mk<%s>(); } set { Fz.L(\"A.iset\", k, value); } }\n"%(v,t0,v)
            if r.random()<.5: lb+="  public override %s this[%s k] { get { Fz.L(\"B.iget\", k); return Fz.Mk<%s>(); } }\n"%(v,t0,v)
            t1=s.near(t0)
            if t1!=t0 and r.random()<.6: v=s.ty(); ix.append((t1,v)); lc+="  public %s this[%s k] { get { Fz.L(\"C.iget\", k); return Fz.Mk<%s>(); } set { Fz.L(\"C.iset\", k, value); } }\n"%(v,t1,v)
            if r.random()<.3: lc+="  public int this[int a, string b] { get { return 1; } }\n"
        # static
        for i in range(r.randint(0,2)):
            n="S%d"%i; ps=s.params(); la+=s.m(n,"static ",ps,"int","%s.%s"%(a,n)) if not gen else ""
            if not gen:
                s._st=getattr(s,"_st",[]); s._st.append((n,ps))
                if r.random()<.4: ps=s.params(ps); lb+=s.m(n,"static new ",ps,"string","%s.%s"%(b,n)); s._st.append((n,ps))
        # explicit interface
        if r.random()<.4: lb+="  int I2.F(int a) { Fz.L(\"I2.F\", a); return a; } int I2.P { get; set; }\n"; bi=", I2"
        else: bi=""
        attrA=r.choice(["[LuaCallCSharp] ","[LuaCallCSharp] ",""]) if not gen else ""
        attrB=r.choice(["[LuaCallCSharp] ","[LuaCallCSharp] ",""])
        out+="%spublic %sclass %s {\n%s}\n%spublic class %s : %s%s {\n%s}\n"%(attrA,"",A,la,attrB,b,base,bi,lb)
        nest=r.random()<.3
        cc="[LuaCallCSharp] public class %s : %s {\n%s}\n"%(c,b,lc)
        if nest: out+="namespace Ns%d { public static class Out { %s } }\n"%(k,cc); pc="Ns%d.Out.%s"%(k,c)
        else: out+=cc; pc=c
        for pth in ([a] if not gen else [])+[b,pc]:
            s.path=pth
            for n,ps,ret,v in slots:
                if "[,][]" in "".join(p[1] for p in ps): continue
                s.lcall(n,ps,n=3 if pth!=pc else 5)
            for n,ps in getattr(s,"_gcalls",[]): s.lcall(n,ps,n=3)
            for n,ps in getattr(s,"_st",[]): s.lcall(n,ps,static=True,n=3)
            if getattr(s,"_kw",None): s.lcall(s._kw[0],s._kw[1],n=2)
            for n,t in mem:
                s.get("o[%r]"%n); s.get("CS.%s[%r]"%(pth,n))
                for _ in range(2): s.get("o[%r]=%s return o[%r]"%(n,s.lv(t),n),True)
            for t,v in ix:
                for _ in range(3): s.get("o[%s]"%s.lv(t)); s.get("o[%s]=%s"%(s.lv(t),s.lv(v)),True)
        s._gcalls=[]; s._st=[]; s._kw=None
        return out
def build(seed,nf=5):
    g=H(seed); g.bases=[]; cs=PRE
    for k in range(nf): cs+=g.family(k)
    cs+='[LuaCallCSharp] public static class Vs { public static object O(string n) { switch (n) { case "int_arr": return new[] { 1, 2 }; case "str_arr": return new[] { "a" }; case "list": return new List<int> { 1 }; case "dict": return new Dictionary<string, int> { { "a", 2 } }; case "fn": return new Fn(x => x * 2); case "act": return new Action(() => { }); case "date": return new DateTime(5); case "tup": return (1, "x"); case "s2arr": return new S2[1]; case "md": return new int[1, 2]; case "dec": return 1.5m; case "gn": return new Gn<int>(); case "l1": return new L1(); case "objarr": return new object[] { 1 }; case "e3arr": return new[] { E3.Big }; case "ms": return new System.IO.MemoryStream(); case "bytes": return new byte[] { 3 }; case "nulls2": return new S2?[1]; } return null; } }\n'
    lua="V=setmetatable({},{__index=function(t,k) return CS.Vs.O(k) end})\nlocal function path(p) local t=CS for w in p:gmatch('[^.]+') do t=t[w] end return t end\nN=setmetatable({},{__index=function(t,k) return function() return path(k)() end end})\n"+"\n".join(g.calls)+"\n"
    return cs,lua
