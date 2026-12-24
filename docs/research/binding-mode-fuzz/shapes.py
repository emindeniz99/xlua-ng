"""Random classes, structs and [GCOptimize] structs: constructors, fields, properties, overloaded methods with ref, out, in,
params and optional parameters, indexers, operators, events and extension methods, and Lua calls of them (run.py)."""
import random
# The types and values every program has. Fz (host.cs) logs calls, and Fz.Mk<T>() gives what Setup sets for T.
PRE='''using System; using System.Collections.Generic; using XLua;
[LuaCallCSharp] public enum E1 { A, B, C = 7 } public enum E2 : byte { X = 1, Y = 200 } [LuaCallCSharp] public enum E3 : long { A = 1, Big = 1L << 40, Neg = -5 }
public struct S1 { public int a; public string s; } [LuaCallCSharp, GCOptimize] public struct S2 { public float x, y; } [LuaCallCSharp, GCOptimize] public struct S3 { public int a; public S2 v; public E3 e; } [LuaCallCSharp, GCOptimize] public struct S4 { public int a; public float b; }
public class A { public int id; public A() {} public A(int i) { id = i; } } public class B : A, I1 { public int bb; } public class C : B { } public interface I1 { } [CSharpCallLua] public interface I2 { int F(int a); int P { get; set; } } public class Im : I2 { public int F(int a) { return a; } public int P { get; set; } }
[CSharpCallLua] public delegate int Fn(int a); [CSharpCallLua] public delegate void Vf(ref int a, string b);
public class Gn<T> { public T v; } public class L1 : List<int> { }
public static class Setup { public static void Run() { Fz.Set(3); Fz.Set(4u); Fz.Set(5L); Fz.Set(6UL); Fz.Set((short)-7); Fz.Set((ushort)8); Fz.Set((byte)9); Fz.Set((sbyte)-10); Fz.Set('k'); Fz.Set(true); Fz.Set(1.25f); Fz.Set(2.5); Fz.Set(3.75m); Fz.Set("str"); Fz.Set<object>("obj"); Fz.Set(new byte[] { 1, 2 }); Fz.Set(new[] { 1, 2, 3 }); Fz.Set(new[] { "p", "q" }); Fz.Set(new List<int> { 4, 5 }); Fz.Set(new Dictionary<string, int> { { "k", 1 } }); Fz.Set(E1.B); Fz.Set(E2.Y); Fz.Set(E3.Big); Fz.Set(new S1 { a = 1, s = "z" }); Fz.Set(new S2 { x = 1.5f }); Fz.Set(new S3 { a = 2, e = E3.Big }); Fz.Set(new S4 { a = 3 }); Fz.Set(new A(11)); Fz.Set(new B { id = 12 }); Fz.Set(new C { id = 13 }); Fz.Set<I1>(new B { id = 14 }); Fz.Set<I2>(new Im()); Fz.Set<Fn>(x => x + 1); Fz.Set<Vf>(delegate(ref int a, string b) { a++; }); Fz.Set<Action>(() => Fz.L("act")); Fz.Set<int?>(15); Fz.Set<S2?>(new S2 { y = 2 }); Fz.Set<E1?>(null); Fz.Set(new DateTime(77)); Fz.Set((1, "t")); Fz.Set(typeof(int)); Fz.Set<IComparable>(5); Fz.Set(new object[] { 1, "a" }); Fz.Set(new[] { new S2 { x = 9 } }); Fz.Set(new[,] { { 1, 2 } }); Fz.Set(new Gn<int> { v = 6 }); Fz.Set(IntPtr.Zero); Fz.Set<Array>(new[] { 7 }); Fz.Set<ValueType>(8); Fz.Set<Enum>(E1.A); Fz.Set<Delegate>(new Fn(x => x)); Fz.Set(new L1 { 1 }); Fz.Set(new[] { E3.Big, E3.A }); Fz.Set(new S1[1]); Fz.Set(new A[] { new B() }); Fz.Set<IEnumerable<int>>(new List<int> { 1 }); Fz.Set(new List<S2> { new S2() }); Fz.Set<uint?>(9u); Fz.Set<double?>(1.5); Fz.Set<bool?>(true); Fz.Set(new long[] { 1L << 40 }); Fz.Set(new[] { 1.5f }); Fz.Set(new[] { true }); } }
'''
PRIM="int uint long ulong short ushort byte sbyte char bool float double decimal".split()
REF="string object byte[] int[] string[] List<int> Dictionary<string,int> A B C I1 I2 Fn Vf Action Type IComparable object[] S2[] int[,] Gn<int> Array Delegate L1 E3[] S1[] A[] List<S2> long[] float[] bool[] ValueType Enum IEnumerable<int> LuaTable LuaFunction".split()
VAL="E1 E2 E3 S1 S2 S3 S4 DateTime IntPtr int? S2? E1? uint? double? bool?".split()+["(int,string)"]
class G:
    def __init__(s,seed): s.r=random.Random(seed); s.n=0; s.calls=[]
    def ty(s,ow=False):
        r=s.r.random()
        if r<.45: return s.r.choice(PRIM)
        if r<.8: return s.r.choice(REF)
        return s.r.choice(VAL)
    def near(s,t):
        fam=[["int","long","double","float","object","byte","uint","int?","decimal","E1","ulong","short","char","bool","E3"],["string","object","byte[]","IComparable","E1","char","int[]"],["A","B","C","I1","object","S2","S1","List<int>","LuaTable","I2"],["Fn","Vf","Action","Delegate","LuaFunction","I2","object"],["int[]","object[]","List<int>","Array","IEnumerable<int>","L1","LuaTable","string[]","long[]"],["S1","S2","S3","S4","S2?","ValueType","object","A","LuaTable"],["E1","E2","E3","Enum","ValueType","IComparable","int","E1?"]]
        c=[f for f in fam if t in f]
        return s.r.choice(s.r.choice(c)) if c and s.r.random()<.8 else s.ty()
    DEF={"int":["5","-1"],"uint":["4000000000"],"long":["1L << 40"],"ulong":["ulong.MaxValue"],"short":["-3"],"ushort":["65535"],"byte":["255"],"sbyte":["-128"],"char":["'x'"],"bool":["true"],"float":["1.5f"],"double":["double.NaN","0.1"],"decimal":["2.5m"],"string":['"d"',"null"],"E1":["E1.C"],"E2":["E2.Y"],"E3":["E3.Big"],"int?":["null","4"],"E1?":["E1.B","null"],"S2?":["null"],"double?":["2.5"],"bool?":["false"]}
    def params(s,base=None,allowopt=True):
        n=s.r.choice([0,1,1,1,2,2,3,4]) if base is None else max(0,len(base)+s.r.choice([-1,0,0,0,0,1]))
        ps=[]
        for i in range(n):
            t=s.near(base[i][1]) if base and i<len(base) and s.r.random()<.8 else s.ty()
            m=s.r.choice(["","","","","","","","ref ","out ","in "])
            ps.append([m,t,None])
        if allowopt and ps and s.r.random()<.25:
            k=s.r.randint(1,len(ps))
            for p in ps[-k:]:
                p[0]=""; p[2]=s.r.choice(s.DEF.get(p[1],["default"]))
        if s.r.random()<.15: ps.append(["params ",s.ty()+"[]",None]) if not (ps and ps[-1][1].endswith("[,]")) else None
        ps=[p for p in ps if p[1]!="int[,][]"]
        return ps
    def sig(s,ps): return tuple((p[0] in("ref ","out ","in "),{"dynamic":"object"}.get(p[1],p[1])) for p in ps)
    def decl(s,ps): return ", ".join(p[0]+p[1]+" p%d"%i+(" = "+p[2] if p[2] else "") for i,p in enumerate(ps))
    def body(s,ident,ps,ret):
        b='Fz.L("%s"%s); '%(ident,"".join(", p%d"%i for i,p in enumerate(ps) if p[0]!="out "))
        for i,p in enumerate(ps):
            if p[0] in("ref ","out "): b+="p%d = Fz.Mk<%s>(); "%(i,p[1])
        if ret!="void":
            same=[i for i,p in enumerate(ps) if p[1]==ret and p[0]==""]
            b+="return "+("p%d"%same[0] if same and s.r.random()<.6 else "Fz.Mk<%s>()"%ret)+"; "
        return b
    # Lua values
    LUA=["nil","0","1","-1","3.0","2.5","-0.0","255","256","2147483648","1<<40","math.mininteger","math.maxinteger","2^63","1e300","0/0","true","false","''","'abc'","'5'","'B'","'1.5'","'a\\0b'","{}","{1,2,3}","{1.5}","{'a','b'}","{x=1,y=2}","{a=1}","{a=1,s='q'}","{a=1,v={x=2}}","{id=5}","{k=1}","{x='z'}","{F=function(s,a) return a end,P=4}","{{x=1}}","{true}","{1,nil,3}","function(...) return ... end","function() return 1 end","print","CS.A(1)","CS.B()","CS.C()","CS.S1()","CS.S2()","CS.S3()","CS.S4()","CS.E1.B","CS.E2.X","CS.E3.Big","typeof(CS.A)","CS.A","CS.Im()","V.int_arr","V.str_arr","V.list","V.dict","V.fn","V.act","V.date","V.tup","V.s2arr","V.md","V.dec","V.gn","V.l1","V.objarr","V.e3arr","coroutine.create(print)","V.ms","V.bytes","V.nulls2"]
    FIT={"int":["1","-5","2147483647","4294967296","3.0"],"uint":["4294967295","-1"],"long":["1<<40","-1"],"ulong":["-1","7"],"short":["-3","70000"],"ushort":["65535"],"byte":["255","300"],"sbyte":["-128","200"],"char":["65","'x'"],"bool":["true","false"],"float":["1.5","1e40"],"double":["1.5","2"],"decimal":["2.5","V.dec","1"],"string":["'abc'","5","nil","'a\\0b'"],"object":["1","2.5","'o'","CS.A(3)","{1}","nil","CS.E1.B","V.dec"],"byte[]":["'by\\0t'","V.bytes","nil"],"int[]":["{1,2}","V.int_arr","nil","{}"],"string[]":["{'a'}","V.str_arr"],"List<int>":["{1,2}","V.list","V.l1"],"Dictionary<string,int>":["{k=1}","V.dict"],"A":["CS.A(1)","CS.B()","{id=5}","nil"],"B":["CS.B()","CS.C()","{bb=1,id=2}"],"C":["CS.C()","nil"],"I1":["CS.B()","nil","CS.S1()"],"I2":["CS.Im()","{F=function(s,a) return a end,P=4}","nil"],"Fn":["function(a) return a end","V.fn","nil"],"Vf":["function(a,b) return a end","nil"],"Action":["function() end","V.act"],"Type":["typeof(CS.A)","CS.A"],"IComparable":["1","'a'","nil"],"object[]":["{1,'a'}","V.objarr"],"S2[]":["{{x=1}}","V.s2arr"],"int[,]":["V.md","nil"],"Gn<int>":["V.gn","{v=3}"],"Array":["V.int_arr","{1}"],"Delegate":["V.fn","print"],"L1":["V.l1","{1}"],"E3[]":["V.e3arr","{1,CS.E3.Big}"],"S1[]":["{{a=1}}"],"A[]":["{CS.A(1),{id=2}}"],"List<S2>":["{{x=1}}"],"long[]":["{1<<40}"],"float[]":["{1.5}"],"bool[]":["{true}"],"ValueType":["1","CS.S1()","true"],"Enum":["CS.E1.B","1"],"IEnumerable<int>":["V.list","{1}"],"LuaTable":["{}","nil"],"LuaFunction":["print","nil"],"E1":["CS.E1.B","1","'C'","99"],"E2":["CS.E2.X","200"],"E3":["CS.E3.Big","1<<40","'Neg'"],"S1":["CS.S1()","{a=1,s='q'}"],"S2":["CS.S2()","{x=1}"],"S3":["CS.S3()","{a=1,v={x=2},e=5}"],"S4":["CS.S4()","{a=1}"],"DateTime":["V.date"],"IntPtr":["nil"],"int?":["1","nil"],"S2?":["CS.S2()","nil","{x=1}"],"E1?":["CS.E1.C","nil","1"],"uint?":["3","nil"],"double?":["1","nil"],"bool?":["true","nil"],"(int,string)":["V.tup","{Item1=1,Item2='x'}"]}
    def lv(s,t=None):
        if t and s.r.random()<.7:
            return s.r.choice(s.FIT[t]) if t in s.FIT else s.r.choice(s.LUA)
        return s.r.choice(s.LUA)
    def largs(s,ps,self_=None):
        a=[]
        for p in ps:
            if p[0]=="out ": continue
            if p[0]=="params ":
                for _ in range(s.r.choice([0,1,2,3])): a.append(s.lv(p[1][:-2]))
            else: a.append(s.lv(p[1]))
        r=s.r.random()
        opt=sum(1 for p in ps if p[2])
        if opt and s.r.random()<.7: a=a[:len(a)-s.r.randint(0,opt)]
        elif r<.08 and a: a=a[:-1]
        elif r<.14: a.append(s.lv())
        return ([self_] if self_ else [])+a
    def group(s,name,static,struct,ncalls=14):
        out="";ovs=[];seen=set()
        for k in range(s.r.choice([1,1,2,2,3,4])):
            ps=s.params(ovs[0][0] if ovs else None)
            if s.sig(ps) in seen: continue
            seen.add(s.sig(ps)); ret=s.r.choice(["void",s.ty(),s.ty()])
            ident="%s.%s#%d"%(s.cur,name,len(ovs)); ovs.append((ps,ret))
            out+="  public %s%s %s(%s) { %s}\n"%("static " if static else "",ret,name,s.decl(ps),s.body(ident,ps,ret))
        for _ in range(ncalls):
            ps=s.r.choice(ovs)[0]
            if static: s.call("CS.%s.%s(%s)"%(s.cur,name,", ".join(s.largs(ps))))
            else: s.call("o:%s(%s)"%(name,", ".join(s.largs(ps))))
        return out
    def call(s,e,stmt=False):
        s.n+=1; s.calls.append("T([==[%d %s]==],function() local o=N.%s() %s %s end)"%(s.n,e,s.cur,"" if stmt else "return",e))
    def typ(s,k):
        s.cur="T%d"%k; kind=s.r.choice(["class","class","class","struct","gco","derived"]); 
        if kind=="derived" and not s.bases: kind="class"
        name=s.cur; body=""
        if kind=="gco": head="[LuaCallCSharp, GCOptimize] public struct "+name
        elif kind=="struct": head="[LuaCallCSharp] public struct "+name
        elif kind=="derived": s.base=s.r.choice(s.bases); head="[LuaCallCSharp] public class %s : %s"%(name,s.base)
        else: head="[LuaCallCSharp] public class "+name
        st=kind in("struct","gco")
        if not st: body+="  public %s() {}\n"%name; s.bases.append(name)
        # ctors
        seen={()} ; cps=[]
        for _ in range(s.r.choice([0,1,2])):
            ps=s.params(None if not cps else cps[0]); 
            if s.sig(ps) in seen: continue
            seen.add(s.sig(ps)); cps.append(ps)
            init="this = default(%s); "%name if st else ""
            body+="  public %s(%s) { %s%s}\n"%(name,s.decl(ps),init,s.body(name+".ctor#%d"%len(cps),ps,"void"))
        for ps in cps:
            for _ in range(6): s.call("CS.%s(%s)"%(name,", ".join(s.largs(ps))))
        fields=[]
        for i in range(s.r.randint(1,3)):
            t=s.ty() if kind!="gco" else s.r.choice(PRIM+["S2"]); f="f%d_%d"%(k,i); fields.append((f,t)); body+="  public %s %s%s;\n"%(t,f,"" if st else " = Fz.Mk<%s>()"%t)
        for i in range(s.r.randint(0,2)):
            t=s.ty(); f="s%d_%d"%(k,i); body+="  public static %s %s = Fz.Mk<%s>();\n"%(t,f,t)
            s.call("CS.%s.%s"%(name,f)); 
            for _ in range(3): v=s.lv(t); s.call("local old = CS.%s.%s CS.%s.%s = %s local r = CS.%s.%s CS.%s.%s = old return r"%(name,f,name,f,v,name,f,name,f),stmt=True)
        for i in range(s.r.randint(0,2)):
            t=s.ty(); f="p%d_%d"%(k,i); acc=s.r.choice(["{ get { Fz.L(\"get %s\"); return Fz.Mk<%s>(); } set { Fz.L(\"set %s\", value); } }"%(f,t,f)]*3+["{ get { return Fz.Mk<%s>(); } }"%t,"{ set { Fz.L(\"set %s\", value); } }"%f]); body+="  public %s %s %s\n"%(t,f,acc); fields.append((f,t))
        for f,t in fields:
            s.call("o."+f)
            for _ in range(4): v=s.lv(t); s.call("o.%s = %s return o.%s"%(f,v,f),stmt=True)
        for i in s.r.sample(range(4),s.r.randint(1,3)): body+=s.group("M%d"%i,False,st)
        for i in range(s.r.randint(0,2)): body+=s.group("SM%d"%i,True,st)
        # indexers
        ks=[]
        for _ in range(s.r.choice([0,0,1,2])):
            t=s.ty() if not ks else s.near(ks[0]); 
            if t in ks: continue
            ks.append(t); v=s.ty(); body+="  public %s this[%s k] { get { Fz.L(\"iget %s\", k); return Fz.Mk<%s>(); } set { Fz.L(\"iset %s\", k, value); } }\n"%(v,t,t,v,t)
            for _ in range(6): s.call("o[%s]"%s.lv(t)); s.call("o[%s] = %s"%(s.lv(t),s.lv(v)),stmt=True)
        # operators
        if s.r.random()<.5:
            op,l=s.r.choice([("+","+"),("-","-"),("*","*"),("/","/"),("%","%"),("&","&"),("|","|"),("^","~")]); sn=set(); ts=[]
            for _ in range(s.r.choice([1,2,3])):
                t=s.r.choice([name,s.ty()] if not ts else [name,s.near(ts[0])]); left=s.r.random()<.7
                key=(t,left or t==name)
                if key in sn: continue
                sn.add(key); ts.append(t); a,b=(name,t) if left else (t,name); rt=s.r.choice([name,s.ty()])
                body+="  public static %s operator %s(%s a, %s b) { Fz.L(\"%s.op%s(%s,%s)\", (object)a == null, (object)b == null); return %s; }\n"%(rt,op,a,b,name,op,a,b,"default(%s)"%rt)
                for _ in range(5):
                    v=s.lv(t if t!=name else None) if s.r.random()<.8 else "N.%s()"%name
                    s.call("o %s (%s)"%(l,v) if s.r.random()<.7 else "(%s) %s o"%(v,l))
        # events
        if s.r.random()<.3 and not st:
            t=s.r.choice(["Fn","Vf","Action"]); body+="  public event %s Ev%d;\n"%(t,k)
            for v in ["function(a) return a end","nil","1","V.fn","V.act","{}"]: s.call("o:Ev%d(%s,%s)"%(k,s.r.choice(["'+'","'-'","'+'","'*'","nil"]),v),stmt=True)
        return head+" {\n"+body+"}\n"
    def ext(s,k,targets):
        s.cur="X%d"%k; b=""; name=s.cur
        for i in range(s.r.randint(1,3)):
            t=s.r.choice(targets+["E1","S2","S1","A","E3"]); mn=s.r.choice(["M0","M1","XM%d"%i]); ovs=[]
            ps=s.params(); ret=s.r.choice(["void",s.ty()])
            b+="  public static %s %s(this %s self%s) { %s}\n"%(ret,mn,t,"".join(", "+s.decl(ps)) if ps else "",s.body("X%d.%s(%s)"%(k,mn,t),ps,ret))
            save=s.cur
            for _ in range(8):
                e=":%s(%s)"%(mn,", ".join(s.largs(ps))); s.n+=1
                s.calls.append("T([==[%d %s%s]==],function() local o=N.%s() return o%s end)"%(s.n,t,e,t,e))
        return "[LuaCallCSharp] public static class %s {\n%s}\n"%(name,b)
def build(seed,nt=14):
    g=G(seed); g.bases=[]; cs=PRE
    names=[]
    for k in range(nt): cs+=g.typ(k); names.append("T%d"%k)
    cs+=g.ext(0,names)+g.ext(1,names)
    cs+='[LuaCallCSharp] public static class Vs { public static T Get<T>() { return Fz.Mk<T>(); } public static object O(string n) { switch (n) { case "int_arr": return new[] { 1, 2 }; case "str_arr": return new[] { "a" }; case "list": return new List<int> { 1 }; case "dict": return new Dictionary<string, int> { { "a", 2 } }; case "fn": return new Fn(x => x * 2); case "act": return new Action(() => { }); case "date": return new DateTime(5); case "tup": return (1, "x"); case "s2arr": return new S2[1]; case "md": return new int[1, 2]; case "dec": return 1.5m; case "gn": return new Gn<int>(); case "l1": return new L1(); case "objarr": return new object[] { 1 }; case "e3arr": return new[] { E3.Big }; case "ms": return new System.IO.MemoryStream(); case "bytes": return new byte[] { 3 }; case "nulls2": return new S2?[1]; } return null; } }\n'
    lua="V=setmetatable({},{__index=function(t,k) return CS.Vs.O(k) end})\nN=setmetatable({E1=function() return CS.E1.B end,E3=function() return CS.E3.Big end},{__index=function(t,k) return CS[k] end})\n"+"\n".join(g.calls)+"\n"
    return cs,lua
