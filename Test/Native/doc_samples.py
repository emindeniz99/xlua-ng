"""Compile every code sample of the guides, and run those that can run.

    python3 Test/Native/doc_samples.py --plugin BUILD/libxlua.so --output DIR

The plugin is a Lua 5.5.1 library of the bridge with LuaScript
(cmake -DXLUA_LUASCRIPT=ON), since the guides show both APIs.

xLua is compiled as a Unity player compiles it, from Assets/XLua/Core and
Assets/XLua/Src without XLUA_GENERAL and without UNITY_EDITOR, against the
UnityEngine stubs in Test/Native/DocSamples and .NET. The samples go into an
assembly of their own with the xLua source generator, as in a project's
Assembly-CSharp. So a sample that uses a member that is not public, or a
delegate without [CSharpCallLua], fails here as it does for a reader. The
tutorial's scripts (Assets/XLua/Tutorial) are compiled with them, since the
guides use their types.

Every ```csharp and ```lua block (~~~ too) of FILES is taken:

- C#: a block with type declarations or assembly attributes compiles as it is;
  a type that an earlier sample declared goes into a namespace of its own.
  Any other block is a fragment and needs an entry in FRAGMENTS, by one of its
  lines, that says where the fragment would stand. RUN_CS lists the types to
  run and what they must print.
- Lua: every block must compile as a whole chunk. RUN_LUA runs a block after
  its setup and compares the output; every other block is in ONLY_COMPILED
  with the reason.
- Shell: the scripts that a ```sh block names must exist, and the options it
  gives them must be in their source.

A new block that is in none of the tables fails with the line to add, and so
does an entry whose block is gone. Errors name the guide and its line.

--unity-engine DIR compiles the C# also against real UnityEngine assemblies
(for example Unity's Editor/Data/Managed/UnityEngine), which checks the stubs;
--netstandard names the folder of Unity's netstandard.dll and its facades.
"""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "Test/Native"))
sys.path.insert(0, str(REPO / "Tools"))
import build_source_generator  # noqa: E402
import source_gen_build  # noqa: E402
FILES = ["README.md", "General/README.md", "build/README.md", "docs/*.md", "Assets/XLua/Doc/*.md"]
DEFINES = ["UNITY_5_3_OR_NEWER", "UNITY_2019_1_OR_NEWER", "UNITY_2021_3_OR_NEWER", "UNITY_STANDALONE",
           "UNITY_STANDALONE_LINUX", "HOTFIX_ENABLE", "XLUA_LUASCRIPT", "XLUA_MEMORY_DIAGNOSTICS",
           # The quick start switches it on, so every sample must run with it.
           "XLUA_STRICT_ARGUMENTS"]
USINGS = ["System", "System.Collections", "System.Collections.Generic", "System.IO", "System.Reflection",
          "System.Runtime.InteropServices", "System.Threading", "System.Threading.Tasks", "UnityEngine",
          "UnityEngine.AddressableAssets", "UnityEngine.UI", "XLua", "XLuaTest"]
# Assembly attributes of the guides name types without a namespace, as a file with these usings may.
ATTRIBUTE_USINGS = ["System", "System.Collections.Generic", "UnityEngine", "XLua"]

ENV = "LuaEnv luaenv = new LuaEnv(); "
SCRIPT = "LuaScript lua = new LuaScript(); "
# Fragments, by one of their lines: (kind, code in front of it, what running it must print or None).
# kind: "statements", "coroutine" (it may yield), "async" (it may await), "members" (of a class; the code in
# front is more members), "static members" (extension methods).
FRAGMENTS = {
    "luaEnv.FullGc();                    // Lua lets go of the C# objects":
        ("statements", "LuaEnv luaEnv = new LuaEnv(); ", []),
    "void Stop()          // a method of its own: nothing of it is left on the stack for Dispose":
        ("members", "LuaEnv luaenv = new LuaEnv(); Action onStop, onUpdate; ", None),
    "luaenv.AddBuildin(\"rapidjson\", RapidJson.Load);": ("statements", ENV, None),
    "lua.ModuleResolver = (string name, out string code, out string chunkName) =>":
        ("statements", SCRIPT, []),
    "using (LuaTableRef cfg = lua.Globals.GetTable(\"config\"))   // an owning handle: dispose it":
        ("statements", SCRIPT + "lua.Load(\"config = {dropRate = 0.5, hp = 3, items = {1, 2}}\", \"config\"); ", ["2"]),
    "using (LuaCoroutine co = lua.Start(\"quest\", 3))   // runs to the first yield":
        ("statements", SCRIPT + "lua.Load(@\"@LUA:function quest(level)@\", \"quest\"); ", []),
    "StartCoroutine(co.Run((c, reply) => Serve(c, reply)));   // in a MonoBehaviour":
        ("statements", SCRIPT + "LuaCoroutine co = default(LuaCoroutine); "
                       "Func<LuaCoroutine, LuaReply, IEnumerator> Serve = (c, reply) => null; ", None),
    "IEnumerator Serve(LuaCoroutine co, LuaReply reply)": ("members", "", None),
    "await co.RunAsync(async (c, reply, ct) => { reply.Set(await LoadRewardAsync(ct)); }, ct);":
        ("async", SCRIPT + "lua.Load(\"function f() return coroutine.yield() end\", \"f\"); "
                  "LuaCoroutine co = lua.Start(\"f\"); CancellationToken ct = default(CancellationToken); ", []),
    "luaenv.AddLoader(StreamingAssetsLoader.Load);   // require 'a.b' reads StreamingAssets/a/b.lua":
        ("statements", ENV, []),
    "var sources = new Dictionary<string, byte[]>();":
        ("coroutine", ENV + "string[] moduleNames = { \"main\" }; ", None),
    "var root = Path.Combine(Application.persistentDataPath, \"lua\");": ("statements", ENV, []),
    "luaenv.AddLoader((ref string filepath) =>": ("statements", ENV, None),
    # The build step of the guide first, from a folder Lua as a project has it, and then what it made: a module, and an
    # error with the line of the source.
    "luaenv.AddLoader((ref string module) =>": ("statements", ENV + (
        "Directory.CreateDirectory(\"Lua/ui\"); "
        "File.WriteAllText(\"Lua/ui/shop.lua\", \"print('gold', 1 << 40)\\nlocal t\\nreturn t.price\"); "
        "new CompileLua().OnPreprocessBuild(null); "
        "byte[] made = File.ReadAllBytes(\"Assets/LuaBytecode/Resources/ui/shop.lua.bytes\"); Console.WriteLine(made[0]); "
        "try { luaenv.DoString(made); } catch (LuaException e) { Console.WriteLine(e.Message); } "
        "File.WriteAllText(\"Lua/ui/shop.lua\", \"local = 1\"); "
        "try { new CompileLua().OnPreprocessBuild(null); } catch (LuaException e) { Console.WriteLine(e.Message); } "),
        ["27", "gold\t1099511627776", "ui/shop.lua:3: attempt to index", "ui/shop.lua:1: <name> expected"]),
    "var before = luaEnv.TakeMemorySnapshot();   // runs a full Lua collection first":
        ("statements", "LuaEnv luaEnv = new LuaEnv(); ", None),
    "LuaTable sandbox = luaenv.NewTable();":
        ("statements", ENV + "string untrustedSource = \"assert(api.score() == 42 and not CS and not xlua and not load)\"; ", []),
    "var env = new LuaEnv(new LuaOptions {": ("statements", "", []),
    "LuaEnv luaenv = new LuaEnv();": ("statements", "", ["hello", "ret=1"]),
    "int hp = table.ContainsKey(\"hp\") ? table.Get<int>(\"hp\") : 100;":
        ("statements", ENV + "LuaTable table = luaenv.NewTable(); ", []),
    "using var lua = new LuaScript(new LuaOptions {":
        ("statements", "long level = 3; string remoteCode = \"log('hi') quest = {onStart = function(id, first) "
                       "return id end} function calcReward(level, kind) return bonus(level, 1) end\"; ", ["hi"]),
    "foreach (var marker in assembly.GetCustomAttributes(typeof(XLua.Binding.GeneratedBindingsAttribute), false))":
        ("statements", "Assembly assembly = typeof(SampleContext).Assembly; ", []),
    "luaenv.DoString(\"print('hello world')\");": ("statements", ENV, ["hello world"]),
    "luaenv.DoString(\"require 'byfile'\");":
        ("statements", ENV + "luaenv.AddLoader((ref string f) => f == \"byfile\" ? "
                       "System.Text.Encoding.UTF8.GetBytes(\"print('from the file')\") : null); ", ["from the file"]),
    "int a = luaenv.Global.Get<int>(\"a\");":
        ("statements", ENV + "luaenv.DoString(\"a, b, c = 1, 'hello', true\"); ", []),
    "var newGameObj = new UnityEngine.GameObject();": ("statements", "", []),
    "public void VariableParamsFunc(int a, params string[] strs) { }": ("members", "", None),
    "public void Foo(B b) { }": ("members", "", None),
    "luaenv.DoString(@\"": ("statements", ENV, None),
}

# Types of the samples to run, by guide: (type, methods, what they must print[, a line of the guide's Lua block whose
# text the methods get]).
RUN_CS = {
    "README.md": [("HelloLua", "Start,Update,OnDestroy", ["gold: 5", "bonus: 30"]),
                  ("RewardRules", "Reward", ["=> 120"])],
    "docs/QUICKSTART_ZH.md": [("HelloLua", "Start,OnDestroy", ["hello from Lua", "32"])],
    "docs/EXAMPLES.md": [("Level", "Play", ["10 shots, 15 coins"], "local wave, coins = {}, 0")],
    "General/README.md": [("XLuaTest", "Main", ["hello world"])],
    "Assets/XLua/Doc/LuaScript.md": [("RewardRules", "Start,OnDestroy", ["reward 120"])],
}
# The samples of the package (Assets/XLua/Examples and Tutorial), played by DocSamples/PackageSamples.cs: what they
# must print.
PACKAGE_SAMPLES = {
    "Helloworld": ["hello world"],
    "U3DScripting": ["lua start...", "injected object\tlight", "lua destroy", "turned True, red True"],
    "UIEvent": ["clicked, you input is 'typed'"],
    "InvokeLua": ["sum(*10) =30", "sum(*100)=300", "list[1]=eeee"],
    "NoGc": ["g_int:123", "123:456"],
    "Coroutine": ["coroutine a started", "i am coroutine b", "i am coroutine a", "coroutine a stoped"],
    "Async": ["Your balance is too low", "Top up 10 yuan?", "recharge result:\ttrue\t10", "Top-up successful!",
              "recharge finished"],
    "GenericMethod": ["PlainExtension", "Extension1<", "Test1<", "Test2<"],
    "SignatureLoader": ["signatured1: this source was signatured!"],
    "RawObject": ["type:System.Int64, value:1234", "type:System.Int32, value:1234"],
    "ReImplementInLua": ["before change metatable", "after change metatable", "vector3 { 100.0", "struct { 5, 4}"],
    "LuaLoaders": ["read from persistentDataPath", "read from Resources/XLuaLoadersExample"],
    "CSharpCallLua": ["_G.a = 1", "_G.d:add(1, 2)=3", "ret.d = {f1=1024", "i am e"],
    "LuaCallCSharp": ["ComplexFunc ret:", "lua_event_callback2", "cast to interface ICalc", "-----",
                      "cast to interface ICalc"],
    "ByString": ["hello world"],
    "ByFile": ["hello world"],
    "Loader": ["InMemory.ccc=\t9999"],
}
TESTOBJ = "testobj = CS.Tutorial.DerivedClass() testobj.DMF = 7 "
DIC = ("dic = CS.System.Collections.Generic.Dictionary(CS.System.String, CS.System.Int32)() ")
GENERIC = ("CS.UnityEngine.GameObject('a')", ["System.Int32", "System.Double", "100", "System.Double",
                                              "UnityEngine.GameObject", "2"])
HOTFIX = "needs an injected assembly (hotfix_check.py)"
# Lua blocks to run, by one of their code lines: (setup, what they must print[, Lua to run after the block]).
RUN_LUA = {
    "local Bag = {VERSION = 2}": ("", []),  # Test/UnitTest runs it with values (CaseStringPackVersionedMessage)
    "local f = template.compile([[": ("", []),
    "local wave, coins = {}, 0":
        ("", ["10 shots, 15 coins"], "start(3) while shoot({Shots = 10, Fire = function() return 7 end}) do end"),
    "go:GetButton().onClick:AddListener(function()":
        ("go = CS.UnityEngine.GameObject('button') go:AddComponent(typeof(CS.UnityEngine.UI.Button))", [],
         "go:GetButton().onClick:RemoveAllListeners()"),
    "local foo_generic = xlua.get_generic_method(CS.GetGenericMethodTest, 'Foo')": GENERIC,
    "dic:set_Item('a', 1)": (DIC, ["1", "2"]),
    "print(go:GetComponent('Animator'):IsNull())":
        ("go = CS.UnityEngine.GameObject('a') go:AddComponent(typeof(CS.UnityEngine.Animator))", ["false"]),
    "local List_String = CS.System.Collections.Generic.List(CS.System.String)": ("", ["true\t(1, 2, 3)"]),
    "local lst = CS.System.Collections.Generic[\"List`1[System.String]\"]()": ("", []),
    "local dic = CS.System.Activator.CreateInstance(CS.System.Type.GetType('System.Collections.Generic.Dictionary`2"
    "[[System.String, mscorlib],[UnityEngine.Vector3, UnityEngine]],mscorlib'))": ("", ["true\t(1, 2, 3)"]),
    "require('xlua.util').print_func_ref_by_csharp()": ("", []),
    "local d1 = util.createdelegate(CS.TestDelegate, obj, CS.TestClass, 'Foo', {typeof(CS.System.Int32)}) "
    "-- Foo is an instance method; argument 2 must be a TestClass instance.":
        ("obj = CS.TestClass() obj_has_TestDelegate = CS.DelegateHolder()", []),
    "local m1 = typeof(CS.TestOverload):GetMethod('Add', {typeof(CS.System.Int16), typeof(CS.System.Int16)})":
        ("", ["short version", "int version"]),
    "print(obj:ToString(nil, invariant))   -- decimal, double, DateTime and other IFormattable types":
        ("obj = CS.System.DateTime(2026, 1, 2)", ["01/02/2026 00:00:00"]),
    "enemy.Position.x = 1            -- changes a copy that nobody keeps":
        ("enemy = CS.CopiedPosition()", ["1.0\t0 0 1 "], "print(enemy.Position.x, enemy.Reads)"),  # the first write had no effect
    "behaviour:StartCoroutine(util.cs_generator(function()   -- behaviour: any MonoBehaviour of the scene":
        ("behaviour = CS.UnityEngine.GameObject('waves'):AddComponent(typeof(CS.XLuaTest.Coroutine_Runner))",
         ["wave 1", "wave 2", "wave 3", "no more waves"], "for _ = 1, 400 do CS.UnityEngine.MonoBehaviour.Advance() end"),
    # The module shop changes, then has a mistake. raise writes to its own module, and the table that main has shows it.
    "function reload(name)":
        ("local shop shop = 'local M = {price = 5} function M.raise() M.price = M.price + 1 end return M' "
         "package.preload.shop = function() return assert(load(shop))() end "
         "local held = require 'shop' function change(text) shop = text reload('shop') if held.raise then held.raise() end "
         "local n = 0 for _ in pairs(held) do n = n + 1 end print(held.price, held.old, n) end",
         ["8\tnil\t2", "[string \"return {\"]:1:", "9\tnil\t2"],
         "change('local M = {price = 7} function M.raise() M.price = M.price + 1 end return M') change('return {')"),
    "player.Gold = player.Gold + 5": ("player = {Gold = 0}", ["gold: 5"]),
    "function quest(level)": ("", []),
    "print(profiler.report('TOTAL'))": ("", ["FUNCTION"]),
    "local diff = memory.diff(before, memory.snapshot())": ("", []),
    "local v1=CS.UnityEngine.Vector3(1,1,1)": ("", []),
    "print(CS.UnityEngine.Vector3.one)": ("", ["(1, 1, 1)"]),
    "print(CS.UnityEngine.Vector3.Distance(v1, v2))": ("", ["(100, 1, 1)", "100.0\t1.0", "(1, 1, 1)", "140.0"]),
    "newGameObj:AddComponent(typeof(CS.UnityEngine.ParticleSystem))":
        ("newGameObj = CS.UnityEngine.GameObject()", []),
    "xlua.private_accessible(CS.UnityEngine.GameObject)": ("", []),
    "cast(calc, typeof(CS.Tutorial.ICalc))": (TESTOBJ + "calc = testobj:GetCalc()", []),
    "local newGameObj = CS.UnityEngine.GameObject()": ("", []),
    "local newGameObj2 = CS.UnityEngine.GameObject('helloworld')": ("", []),
    "print(CS.UnityEngine.Time.deltaTime)": ("", ["0.0"]),
    "CS.UnityEngine.Time.timeScale = 0.5": ("", []),
    "CS.UnityEngine.GameObject.Find('helloworld')": ("", []),
    "local GameObject = CS.UnityEngine.GameObject": ("", []),
    "print(testobj.DMF)": (TESTOBJ, ["7"]),
    "testobj.DMF = 1024": (TESTOBJ, []),
    "testobj:DMFunc()": (TESTOBJ, ["Derived Member Func, DMF = 7"]),
    "testobj:TestFunc(100)": (TESTOBJ, ["TestFunc(int i)", "TestFunc(string i)"]),
    "testobj:VariableParamsFunc(5, 'hello', 'john')": (TESTOBJ, ["a =5", "str:hello", "str:john"]),
    "testobj:EnumTestFunc(CS.Tutorial.TestEnum.E1)": (TESTOBJ, ["EnumTestFunc: e=E1"]),
    "CS.Tutorial.TestEnum.__CastFrom('E1')": ("", []),
    "testobj:TestEvent('+', lua_event_callback)":
        (TESTOBJ + "function lua_event_callback() print('called') end", ["called"],
         "testobj:CallEvent() testobj:TestEvent('-', lua_event_callback)"),
    "testobj:TestEvent('-', lua_event_callback)":
        (TESTOBJ + "function lua_event_callback() end testobj:TestEvent('+', lua_event_callback)", []),
    "obj:Foo({b = {a = 100}, c = 200})":
        ("obj = setmetatable({}, {__index = {Foo = function(_, v) local t = CS.TableTarget() t:Foo(v) "
         "assert(t.Sum == 300) end}})", []),
    "print(typeof(CS.UnityEngine.ParticleSystem))": ("", ["UnityEngine.ParticleSystem"]),
}
# Lua blocks that only have to compile, by one of their code lines: why they do not run here.
ONLY_COMPILED = {
    "local rapidjson = require('rapidjson')": "needs lua-rapidjson in the plugin",
    "util.hotfix_ex(CS.HotfixTest, 'Add', function(self, a, b)": HOTFIX,
    "xlua.hotfix(CS.BaseTest, 'Foo', function(self, p)": HOTFIX,
    "xlua.hotfix(CS.HotfixCalc, 'Add', function(self, a, b)": HOTFIX,
    "xlua.hotfix(CS.StatefullTest, {": HOTFIX,
    "CS.XLua.HotfixDelegateBridge.SetSlot('Assembly-CSharp', 2, func)": HOTFIX,
    "(require 'xlua.util').auto_id_map()": HOTFIX,
    "return {": "an example of a hotfix id map",
    "local id = CS.Game.Player.Id          -- a C# long": "LuaJIT only: uint64.band",
    "coroutine.resume(co, ...)": "shows a mistake",
    "assert(coroutine.resume(co, ...))": "one line of a user's function",
    "local m, where = require \"a.b\"  -- where is \"lua/a/b.lua\" on Lua 5.4 and 5.5": "two files in one block",
}

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True, help="libxlua built with -DXLUA_LUASCRIPT=ON")
p.add_argument("--output", type=Path, required=True)
p.add_argument("--timeout", type=int, default=120, help="seconds for each compiler run and for the run of the samples")
p.add_argument("--unity-engine", type=Path, help="also compile the C# against the UnityEngine*.dll of this folder")
p.add_argument("--netstandard", type=Path, help="with --unity-engine: the folder of netstandard.dll and its facades")
a = p.parse_args()
if a.unity_engine and not a.netstandard:
    p.error("--unity-engine needs --netstandard")
if not a.plugin.is_file():
    p.error("no such plugin: " + str(a.plugin))
out = a.output.resolve()
out.mkdir(parents=True, exist_ok=True)
problems = []


class Block:
    def __init__(self, file, line, lang, code):
        self.file, self.line, self.lang, self.code = file, line, lang, code
        lines = [l.strip() for l in code.split("\n") if l.strip()]
        self.lines, self.first = lines, lines[0] if lines else ""
        self.label = "%s:%d" % (file, line)


def blocks():
    found = []
    for pattern in FILES:
        for path in sorted(REPO.glob(pattern)):
            rel = path.relative_to(REPO).as_posix()
            lines = path.read_text(encoding="utf-8").replace("\r\n", "\n").split("\n")
            i = 0
            while i < len(lines):
                fence = re.match(r"^( *)(```|~~~)\s*(\w*)", lines[i])
                if not fence:
                    i += 1
                    continue
                indent, mark, lang = len(fence.group(1)), fence.group(2), fence.group(3).lower()
                end = i + 1
                while end < len(lines) and lines[end].strip() != mark:
                    end += 1
                if end == len(lines):
                    problems.append("%s:%d: the code block has no end" % (rel, i + 1))
                body = [l[indent:] if l[:indent].strip() == "" else l for l in lines[i + 1:end]]
                found.append(Block(rel, i + 2, lang, "\n".join(body)))
                i = end + 1
    return found


def entry(block, table):
    """The key of table that is a line of the block (the last such line), or None."""
    return next((line for line in reversed(block.lines) if line in table), None)


all_blocks = blocks()
csharp = [b for b in all_blocks if b.lang in ("csharp", "cs")]
lua = [b for b in all_blocks if b.lang == "lua"]
shell = [b for b in all_blocks if b.lang in ("sh", "bash", "bat")]
if not csharp or not lua:
    sys.exit("found no samples; the guides moved?")

# ---- C# ----
TYPE = re.compile(r"^(?:\[.*\]\s*)*(?:(?:public|internal|static|sealed|abstract|partial|unsafe)\s+)*"
                  r"(?:class|struct|interface|enum|delegate\s+[\w<>\[\], .]+?)\s+(\w+)", re.M)
samples = out / "samples"
shutil.rmtree(samples, ignore_errors=True)
samples.mkdir()
# XLuaTest is the namespace of the examples.
declared, sources, plan, expected, used, type_names = {"XLuaTest"}, [], [], {}, set(), {}


def line_directive(block, offset=0):
    return '#line %d "%s"' % (block.line + offset, block.file)


for n, b in enumerate(csharp):
    name = "S%03d" % n
    code = b.code.split("\n")
    whole = TYPE.search(b.code) or "[assembly:" in b.code
    key = None if whole else entry(b, FRAGMENTS)
    if key:
        used.add(key)
        kind, before, prints = FRAGMENTS[key]
        for marker in re.findall(r'@"@LUA:(.*?)@"', before):
            chunk = [x for x in lua if marker in x.lines]
            if not chunk:
                problems.append("%s: no lua block has the line %r" % (b.label, marker))
                continue
            before = before.replace('@"@LUA:%s@"' % marker, json.dumps(chunk[0].code))
        own = [l for l in code if re.match(r"using [\w.]+;$", l)]
        code = ["" if l in own else l for l in code]
        head = "\n".join("using %s;" % u for u in USINGS) + "\n" + "\n".join(l for l in own if l[6:-1] not in USINGS)
        body = line_directive(b) + "\n" + "\n".join(code) + "\n#line default\n"
        base = " : SampleContext" if not kind.startswith("static") else ""
        if kind in ("statements", "coroutine", "async"):
            result = {"statements": "void", "coroutine": "IEnumerator", "async": "async Task"}[kind]
            tail = " yield break;" if kind == "coroutine" else ""
            text = "%s\npublic class %s%s\n{\n    public %s Run()\n    {\n%s\n%s%s    }\n}\n" \
                % (head, name, base, result, before, body, tail)
        else:
            static = "static " if kind.startswith("static") else ""
            text = "%s\npublic %sclass %s%s\n{\n%s\n%s}\n" % (head, static, name, base, before, body)
        if prints is not None:
            plan.append("cs\t%s\t%s\tRun" % (b.label, name))
            expected[b.label] = prints
    elif whole:
        names = TYPE.findall(b.code)
        clash = [x for x in names if x in declared]
        declared.update(names)
        # using directives and assembly attributes stay in front; the declarations may move into a namespace.
        split = 0
        for i, l in enumerate(code):
            if re.match(r"\s*using [\w.= ]+;", l) or re.match(r"\s*(//|\[assembly:|typeof)", l) or not l.strip():
                split = i + 1
                continue
            break
        if not any(l.strip() for l in code[split:]):
            split = len(code)
        head = "" if any(re.match(r"\s*using ", l) for l in code) else \
            "".join("using %s;\n" % u for u in (USINGS if names else ATTRIBUTE_USINGS))
        space = "Sample%d" % n if clash else None
        text = head + line_directive(b) + "\n" + "\n".join(code[:split]) + "\n"
        if split < len(code):
            text += ("namespace %s\n{\n" % space if space else "") + line_directive(b, split) + "\n" \
                + "\n".join(code[split:]) + "\n#line default\n" + ("}\n" if space else "")
        for t in names:
            type_names[(b.file, t)] = (space + "." if space else "") + t
    else:
        problems.append("%s: a C# fragment without an entry; add one of its lines to FRAGMENTS in doc_samples.py: %r"
                        % (b.label, b.first))
        continue
    path = samples / (name + ".cs")
    path.write_text(text, encoding="utf-8")
    sources.append(path)
for key in set(FRAGMENTS) - used:
    problems.append("FRAGMENTS has an entry without a block: %r" % key)
for file, runs in RUN_CS.items():
    for type_name, methods, prints, *lua_line in runs:
        if (file, type_name) not in type_names:
            problems.append("RUN_CS: %s declares no type %s" % (file, type_name))
            continue
        label = "%s:%s" % (file, type_name)
        text = ""
        if lua_line:
            chunk = [b for b in lua if b.file == file and lua_line[0] in b.lines]
            if not chunk:
                problems.append("RUN_CS: %s has no lua block with the line %r" % (file, lua_line[0]))
                continue
            path = samples / (type_name + ".argument.lua")
            path.write_text(chunk[0].code, encoding="utf-8")
            text = "\t%s" % path
        plan.append("cs\t%s\t%s\t%s%s" % (label, type_names[(file, type_name)], methods, text))
        expected[label] = prints

for name, prints in PACKAGE_SAMPLES.items():
    plan.append("cs\tsample:%s\tPackageSamples\t%s" % (name, name))
    expected["sample:" + name] = prints

# ---- Lua ----
used = set()
for n, b in enumerate(lua):
    script = samples / ("%s.%d.lua" % (Path(b.file).name, b.line))
    # Empty lines in front, so that errors name the line of the guide.
    script.write_text("\n" * (b.line - 1) + b.code + "\n", encoding="utf-8")
    setup = after = "-"
    key = entry(b, {**RUN_LUA, **ONLY_COMPILED})
    if key in RUN_LUA:
        before, prints, *rest = RUN_LUA[key]
        after = samples / (script.stem + ".after.txt")
        after.write_text(rest[0] if rest else "", encoding="utf-8")
        setup = samples / (script.stem + ".setup.txt")
        setup.write_text(before, encoding="utf-8")
        expected[b.label] = prints
    elif not key:
        problems.append("%s: a Lua block without an entry; add one of its lines to RUN_LUA or ONLY_COMPILED in "
                        "doc_samples.py: %r" % (b.label, b.first))
    used.add(key)
    plan.append("lua\t%s\t%s\t%s\t%s" % (b.label, script, setup, after))
for key in (set(RUN_LUA) | set(ONLY_COMPILED)) - used:
    problems.append("RUN_LUA or ONLY_COMPILED has an entry without a block: %r" % key)

# ---- shell ----
for b in shell:
    joined = re.sub(r"\s*(\\|\^)\n\s*", " ", b.code)
    for command in joined.split("\n"):
        command = command.split(" #")[0]
        for script in re.findall(r"(?:^|[\s(;&])((?:\./|[\w.-]+[/\\])*[\w-]+\.(?:sh|bat|py))\b", command):
            # The quick start runs next to its clone of this repository.
            rel = script.replace("\\", "/").removeprefix("xlua-ng/")
            path = REPO / "build" / rel if "cd build" in command else REPO / rel
            if not path.is_file():
                problems.append("%s: no such script: %s" % (b.label, script))
                continue
            if path.suffix == ".py":
                text = path.read_text(encoding="utf-8")
                for option in re.findall(r"\s(--[a-z][\w-]*)", command):
                    if '"%s"' % option not in text:
                        problems.append("%s: %s has no option %s" % (b.label, script, option))

if problems:
    sys.exit("\n".join(problems))


# ---- compile and run ----
def run(cmd, log, env=None, cwd=None):
    proc = subprocess.Popen([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env,
                            cwd=cwd, errors="backslashreplace", start_new_session=True)
    try:
        output, _ = proc.communicate(timeout=a.timeout)
    except subprocess.TimeoutExpired:
        os.killpg(proc.pid, signal.SIGKILL)
        output, _ = proc.communicate()
        sys.exit("%s\ntimed out after %d s: %s" % (output[-4000:], a.timeout, cmd[0]))
    (out / log).write_text(output, encoding="utf-8")
    return proc.returncode, output


analyzer = build_source_generator.build(out / "source-gen-build")
dotnet = build_source_generator.dotnet_path()
sdk = Path(dotnet).resolve().parent
csc = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
packs = sorted(sdk.glob("packs/Microsoft.NETCore.App.Ref/*/ref/net*"))
if not packs:
    sys.exit("no .NET reference pack in " + str(sdk))
framework = packs[-1]


def compile_cs(dest, files, refs, library=True, defines=DEFINES):
    dest.parent.mkdir(parents=True, exist_ok=True)
    generated = dest.parent / (dest.stem + ".generated")
    shutil.rmtree(generated, ignore_errors=True)
    generated.mkdir()
    # C# 9, the language version of Unity 2021.3 to 6000.
    lines = ["-main:DocSamplesRunner"] * (not library) + ["-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-optimize", "-deterministic",
             "-target:" + ("library" if library else "exe"), "-define:" + ";".join(defines),
             "-nowarn:0067,0108,0162,0168,0169,0219,0414,0618,0649,1591,8632,8981,CA2255",
             "-analyzer:" + str(analyzer), "-generatedfilesout:" + str(generated), "-out:" + str(dest)] \
        + ["-r:" + str(r) for r in refs] + [str(f) for f in files]
    rsp = dest.parent / (dest.stem + ".rsp")
    rsp.write_text("\n".join('"%s"' % l if " " in l else l for l in lines) + "\n", encoding="utf-8")
    code, output = run([dotnet, csc, "-noconfig", "@" + str(rsp)], dest.stem + ".csc.log", cwd=REPO,
                       env=build_source_generator.dotnet_environment())
    if code != 0 or re.search(source_gen_build.LOAD_PROBLEMS + r"|(error|warning) XLSG", output):
        sys.exit(output.replace(str(samples) + os.sep, "") + "\n%s does not compile" % dest.name)


def runtime_sources(folder):
    folder = REPO / folder
    return [f for f in sorted(folder.rglob("*.cs")) if "Editor" not in f.relative_to(folder).parts]


def compile_all(folder, engine, base, plays=True):
    core, bridge = folder / "XLua.Core.dll", folder / "XLua.dll"
    compile_cs(core, runtime_sources("Assets/XLua/Core"), base + engine)
    compile_cs(bridge, runtime_sources("Assets/XLua/Src"), base + engine + [core])
    here = REPO / "Test/Native/DocSamples"
    # The attributes of the Editor settings (CSObjectWrapEditor): the file that declares them, which also
    # compiles without UnityEditor (XLuaGenerate has it).
    settings = folder / "XLua.Editor.dll"
    compile_cs(settings, [REPO / "Assets/XLua/Src/Editor/Generator.cs"], base + [core, bridge],
               defines=DEFINES + ["XLUA_GENERAL"])
    app = folder / "Assembly-CSharp.dll"
    compile_cs(app, sources + runtime_sources("Assets/XLua/Tutorial")
               + [f for f in runtime_sources("Assets/XLua/Examples") if not plays or f.parent.name not in ("08_Hotfix", "14_HotfixAsyncAwait")]
               + [here / "Fixtures.cs", here / "Runner.cs"] + ([here / "PackageSamples.cs"] if plays else []),
               base + engine + [core, bridge, settings], library=False)
    return app


work = out / "run"
stubs = work / "UnityEngine.dll"
net = sorted(framework.glob("*.dll"))
editor = REPO / "Test/Native/DocSamples/UnityEditorStubs.cs"
compile_cs(stubs, [REPO / "Test/Native/DocSamples" / f for f in ["UnityStubs.cs", "SampleStubs.cs"]] + [editor], net)
app = compile_all(work, [stubs], net)
if a.unity_engine:
    engine = sorted(a.unity_engine.glob("UnityEngine*.dll"))
    if not engine:
        sys.exit("no UnityEngine*.dll in " + str(a.unity_engine))
    # Unity's own packages (uGUI, Addressables) are not in that folder: the stubs of their namespaces only.
    text = (REPO / "Test/Native/DocSamples/UnityStubs.cs").read_text(encoding="utf-8")
    packages = out / "UnityPackages.cs"
    packages.write_text("using System;\nusing System.Collections.Generic;\n" + text[text.index("namespace UnityEngine.UI"):],
                        encoding="utf-8")
    standard = sorted(a.netstandard.glob("*.dll"))
    extra = out / "unity" / "UnityPackages.dll"
    compile_cs(extra, [packages, editor], standard + engine)
    compile_all(out / "unity", engine + [extra], standard, plays=False)
    print("XLUA_DOC_SAMPLES_UNITY_PASS: %d C# samples compile against %s" % (len(csharp), engine[0].parent.name))

shutil.copy2(a.plugin, work / a.plugin.name)
# What the package's samples load: their Resources folders in one, as in a player, and the scripts that their scenes name.
for file in sorted((REPO / "Assets/XLua").glob("*/**/*")):
    parts = file.relative_to(REPO / "Assets/XLua").parts
    if parts[0] in ("Examples", "Tutorial") and file.suffix in (".txt", ".bytes"):
        target = work / "Resources" / Path(*(parts[parts.index("Resources") + 1:] if "Resources" in parts else parts[-1:]))
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(file, target)
# The script that the quick start of README.md requires; outside Unity Lua finds it as a file.
(work / "main.lua").write_text(re.search(r"```lua\n(player\.Gold.*?)```", (REPO / "README.md").read_text(encoding="utf-8"),
                                         re.S).group(1), encoding="utf-8")
versions = [d.name for d in sdk.glob("shared/Microsoft.NETCore.App/*")]
version = max(versions, key=lambda v: [int(n) for n in re.findall(r"\d+", v)])  # 10.0 is newer than 8.0
(work / "Assembly-CSharp.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
    "tfm": framework.name, "framework": {"name": "Microsoft.NETCore.App", "version": version}}}))
(work / "plan.txt").write_text("\n".join(plan) + "\n", encoding="utf-8")
env = dict(build_source_generator.dotnet_environment())
for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
    env[key] = str(work) + os.pathsep + env.get(key, "")
code, output = run([dotnet, "exec", app, work / "plan.txt"], "samples.log", env=env, cwd=work)
for line in plan:
    label = line.split("\t")[1]
    section = re.search(r"^@@begin %s$\n(.*?)^@@end %s (\w+)$" % (re.escape(label), re.escape(label)), output, re.M | re.S)
    if not section:
        problems.append("%s: did not finish; the end of the output:\n%s" % (label, output[-3000:]))
        break
    if section.group(2) != "ok":
        problems.append("%s: failed:\n%s" % (label, section.group(1).rstrip()))
        continue
    printed = section.group(1).split("\n")
    position = 0
    for text in expected.get(label, []):
        rest = [i for i, l in enumerate(printed) if i >= position and text in l]
        if not rest:
            problems.append("%s: did not print %r; it printed:\n%s" % (label, text, section.group(1).rstrip()))
            break
        position = rest[0] + 1
if problems or code != 0:
    sys.exit("\n".join(problems) or output[-3000:])
print("XLUA_DOC_SAMPLES_PASS: %d C# samples compiled (%d run), %d Lua samples compiled (%d run), %d shell blocks checked"
      % (len(csharp), sum(l.startswith("cs\t") for l in plan), len(lua),
         sum(l.startswith("lua\t") and not l.endswith("\t-") for l in plan), len(shell)))
