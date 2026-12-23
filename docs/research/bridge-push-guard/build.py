import subprocess,sys,importlib.util,types,os
from pathlib import Path
# python3 build.py WORK NAME CHECKOUT [REF]: builds the benchmark of CHECKOUT (its files, or
# commit REF) in WORK/NAME, which must not exist, with eight more cases (x_*).
D,name,src=Path(sys.argv[1]).resolve(),sys.argv[2],sys.argv[3]; ref=sys.argv[4] if len(sys.argv)>4 else None
t=D/name; t.mkdir(parents=True)
files=['Assets/XLua/Src','Assets/XLua/Core','General','Test/Native','Test/UnitTest/xLuaTest','Tools','Assets/XLua/link.xml','global.json','Directory.Build.props']
files=[f for f in files if (Path(src)/f).exists()]
if ref: a=subprocess.run(['git','-C',src,'archive',ref]+files,capture_output=True,check=True).stdout; subprocess.run(['tar','-x','-C',str(t)],input=a,check=True)
else:
    l=subprocess.run(['git','-C',src,'ls-files']+files,capture_output=True,text=True,check=True).stdout
    subprocess.run(['tar','-C',src,'-cf',str(t/'x.tar'),'-T','-'],input=l,text=True,check=True); subprocess.run(['tar','-xf',str(t/'x.tar'),'-C',str(t)],check=True)
p=t/'Test/Native/Benchmark.cs'; s=p.read_text()
s=s.replace('    class Case\n','''    [CSharpCallLua] public delegate void ClassOp(BenchTarget o, int a);
    [CSharpCallLua] public delegate int ParamsOp(string s, params object[] rest);
    [CSharpCallLua] public interface IBenchTaker { void Take(BenchTarget o); LuaTable Slot { get; set; } }

    class Case
''',1)
s=s.replace('''            // LuaTable access from C#
''','''            add("cs_lua", "x_action_int", B, () => { var f = (LuaFunction)env.DoString("return function(a) end")[0]; return n => { for (int i = 0; i < n; i++) f.Action(i); }; });
            add("cs_lua", "x_action_object", B, () => { var f = (LuaFunction)env.DoString("return function(a) end")[0]; var o = new BenchTarget(); return n => { for (int i = 0; i < n; i++) f.Action(o); }; });
            add("cs_lua", "x_action_table", B, () => { var f = (LuaFunction)env.DoString("return function(a) end")[0]; var o = env.NewTable(); return n => { for (int i = 0; i < n; i++) f.Action(o); }; });
            add("cs_lua", "x_delegate_class", B, () => { var f = Lua<ClassOp>("return function(a) end"); var o = new BenchTarget(); return n => { for (int i = 0; i < n; i++) f(o, i); }; });
            add("cs_lua", "x_delegate_params", B, () => { var f = Lua<ParamsOp>("return function(a) return 1 end"); var o = new object[] { "a", "b" }; return n => { for (int i = 0; i < n; i++) f("s", o); }; });
            add("cs_lua", "x_interface_class", B, () => { var f = ((LuaTable)env.DoString("return {Take = function() end}")[0]).Cast<IBenchTaker>(); var o = new BenchTarget(); return n => { for (int i = 0; i < n; i++) f.Take(o); }; });
            add("cs_lua", "x_interface_set", B, () => { var f = env.NewTable().Cast<IBenchTaker>(); var o = env.NewTable(); return n => { for (int i = 0; i < n; i++) f.Slot = o; }; });
            add("cs_lua", "x_set_in_path", B, () => { var t = env.NewTable(); return n => { for (int i = 0; i < n; i++) t.SetInPath("value", i); }; });

            // LuaTable access from C#
''',1)
p.write_text(s)
sp=importlib.util.spec_from_file_location('b',t/'Test/Native/benchmark.py'); b=importlib.util.module_from_spec(sp); sp.loader.exec_module(b)
a=types.SimpleNamespace(mono='mono',compiler='mcs',define=[],mono_api=None)
print(b.build(a,t/'out',['sourcegen','sourcegen-min','emit','reflection']))
