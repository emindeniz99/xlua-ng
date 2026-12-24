"""Random [CSharpCallLua] delegates and interfaces that C# calls, and the Lua functions and tables behind them (run.py)."""
from shapes import G,PRE,build as shapes
class D(G):
    def rvs(s,ps,ret):
        """random Lua results for a signature"""
        ts=([ret] if ret!="void" else [])+[p[1] for p in ps if p[0] in("ref ","out ")]
        v=[s.lv(t) for t in ts]
        r=s.r.random()
        if r<.12 and v: v=v[:-1]
        elif r<.2: v.append(s.lv())
        return ", ".join(v)
    def lfun(s,ps,ret,self_=False):
        r=s.r.random(); pre="self," if self_ else ""
        if r<.08: return "function(...) error('boom') end"
        if r<.12: return "function(...) error({}) end"
        if r<.16: return s.r.choice(["nil","1","{}","'x'","print","V.fn"])
        if r<.3: return "function(%s...) LA(...) return ... end"%pre
        return "function(%s...) LA(...) return %s end"%(pre,s.rvs(ps,ret))
    def callcs(s,f,ps,ret):
        dec="".join("%s q%d%s; "%(p[1],i," = Fz.Mk<%s>()"%p[1] if p[0]=="ref " else "") for i,p in enumerate(ps) if p[0] in("ref ","out "))
        args=", ".join((p[0]+"q%d"%i if p[0] in("ref ","out ") else "Fz.Mk<%s>()"%p[1]) for i,p in enumerate(ps))
        outs="".join(", q%d"%i for i,p in enumerate(ps) if p[0] in("ref ","out "))
        c="%s(%s)"%(f,args)
        return "try { %s%s Fz.L(\"ret\"%s%s); } catch (Exception e) { Fz.L(\"THROW \" + e.GetType().Name); }"%(dec,"var r = "+c+";" if ret!="void" else c+";",", r" if ret!="void" else "",outs)
def build(seed,nd=25,ni=6):
    g=D(seed); cs=PRE; lua=[]
    for k in range(nd):
        ps=g.params(allowopt=g.r.random()<.3); ret=g.r.choice(["void",g.ty(),g.ty(),g.ty()])
        ps=[p if p[0]!="ref " or g.r.random()<.9 else p for p in ps]
        g.cur="D%d"%k
        cs+="[CSharpCallLua] public delegate %s DD%d(%s);\n[LuaCallCSharp] public static class D%d { public static DD%d Keep; public static void Go(DD%d d) { %s } public static void Re() { %s } public static void Raw(object o) { Fz.L(\"raw\", o is DD%d); } }\n"%(ret,k,g.decl(ps),k,k,k,g.callcs("d",ps,ret),g.callcs("Keep",ps,ret),k)
        for _ in range(10):
            f=g.lfun(ps,ret); g.n+=1; lua.append("T([==[%d D%d %s]==],function() CS.D%d.Go(%s) return LT() end)"%(g.n,k,f,k,f))
        f=g.lfun(ps,ret); g.n+=1; lua.append("T([==[%d D%d keep %s]==],function() CS.D%d.Keep=%s CS.D%d.Re() CS.D%d.Keep(%s) return LT() end)"%(g.n,k,f,k,f,k,k,", ".join(g.largs(ps))))
        for _ in range(4): g.n+=1; a=", ".join(g.largs(ps)); lua.append("T([==[%d D%d call(%s)]==],function() CS.D%d.Keep=function(...) LA(...) return %s end return CS.D%d.Keep(%s) end)"%(g.n,k,a,k,g.rvs(ps,ret),k,a))
    for k in range(ni):
        g.cur="I%d"%k; body=""; calls=""; members=[]; sigs=set()
        base=" : IT%d"%(k-1) if k and g.r.random()<.3 else ""
        for i in range(g.r.randint(1,4)):
            n=g.r.choice(["M0","M1","end","M%d_%d"%(k,i)]) if g.r.random()<.7 else "class"; e="@"+n if n=="class" else n
            ps=g.params(); 
            if (n,g.sig(ps)) in sigs: continue
            sigs.add((n,g.sig(ps))); ret=g.r.choice(["void",g.ty(),g.ty()]); body+="  %s %s(%s);\n"%(ret,e,g.decl(ps)); members.append((n,ps,ret)); calls+="    "+g.callcs("((IT%d)x).%s"%(k,e),[[p[0],p[1],None] for p in ps],ret).replace("Fz.L(\"ret\"","Fz.L(\"ret %s\""%n)+"\n"
        props=[]
        for i in range(g.r.randint(0,3)):
            t=g.ty(); n="P%d_%d"%(k,i) if g.r.random()<.8 else g.r.choice(["then","repeat"])+"%d_%d"%(k,i); acc=g.r.choice(["{ get; set; }","{ get; set; }","{ get; }","{ set; }"]); body+="  %s %s %s\n"%(t,n,acc); props.append((n,t))
            if "get" in acc: calls+="    try { Fz.L(\"get %s\", x.%s); } catch (Exception e) { Fz.L(\"THROW \" + e.GetType().Name); }\n"%(n,n)
            if "set" in acc: calls+="    try { x.%s = Fz.Mk<%s>(); Fz.L(\"set %s\"); } catch (Exception e) { Fz.L(\"THROW \" + e.GetType().Name); }\n"%(n,t,n)
        if g.r.random()<.4:
            t=g.ty(); v=g.ty(); body+="  %s this[%s k] { get; set; }\n"%(v,t); calls+="    try { x[Fz.Mk<%s>()] = Fz.Mk<%s>(); Fz.L(\"idx\", x[Fz.Mk<%s>()]); } catch (Exception e) { Fz.L(\"THROW \" + e.GetType().Name); }\n"%(t,v,t); members.append(("get_Item",[["",t,None]],v)); members.append(("set_Item",[["",t,None],["",v,None]],"void"))
        if g.r.random()<.3: body+="  event Fn Ev%d;\n"%k; calls+="    try { x.Ev%d += Fz.Mk<Fn>(); Fz.L(\"ev\"); } catch (Exception e) { Fz.L(\"THROW \" + e.GetType().Name); }\n"%k; members.append(("add_Ev%d"%k,[["","Fn",None]],"void"))
        cs+="[CSharpCallLua] public interface IT%d%s {\n%s}\n[LuaCallCSharp] public static class IC%d { public static void Go(IT%d x) {\n%s  } }\n"%(k,base,body,k,k,calls)
        for _ in range(10):
            fs=[]; done=set()
            for n,ps,ret in members:
                if n in done or g.r.random()<.1: continue
                done.add(n); fs.append("[%r]=%s"%(n,g.lfun(ps,ret,True)))
            for n,t in props:
                if g.r.random()<.85: fs.append("[%r]=%s"%(n,g.lv(t)))
            tb="{"+", ".join(fs)+"}"; g.n+=1
            lua.append("T([==[%d I%d %s]==],function() local x=%s CS.IC%d.Go(x) return LT(),Pr(x) end)"%(g.n,k,tb,tb,k))
    vs=shapes(1,0)[0]; vs=vs[vs.index("[LuaCallCSharp] public static class Vs"):]
    pre="V=setmetatable({},{__index=function(t,k) return CS.Vs.O(k) end})\nlocal LG={}\nfunction LA(...) local a=table.pack(...) for i=1,a.n do a[i]=Show(a[i],0) end LG[#LG+1]='('..table.concat(a,',')..')' end\nfunction LT() local s=table.concat(LG) LG={} return s end\nlocal call=T\nfunction T(l,f) LG={} call(l,f) if #LG>0 then call(l..' log',LT) end end\nfunction Pr(x) local k={} for n,v in pairs(x) do if type(v)~='function' then k[#k+1]=tostring(n)..'='..Show(v,0) end end table.sort(k) return table.concat(k,';') end\n"
    return cs+vs,pre+"\n".join(lua)+"\n"
