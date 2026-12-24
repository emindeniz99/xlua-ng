# Shipping Lua as bytecode

A game that ships Lua source compiles it on the phone at every start. Compiled when you build the game, the same Lua
loads about eleven times faster: 204 KB took 0.46 ms in place of 5.2 ms, as IL2CPP code on a PC
([measurement](../../../docs/research/2026-12-24-game-start.md); a phone was not measured). It is worth doing when a
game loads hundreds of kilobytes at its start, and not worth a build step for a few small files.

This page is for the default Lua 5.5.1.

## Compile in the build

Keep the sources outside `Assets`, here in a folder `Lua` next to it. This class compiles one chunk with the same xLua
library that the Editor runs:

```csharp
using XLua;

public static class LuaBytecode
{
    // name is what error messages show, such as "ui/shop.lua". Throws a LuaException on a syntax error.
    public static byte[] Compile(LuaEnv luaenv, byte[] source, string name, bool strip = false)
    {
        luaenv.Global.Set("source", source);
        luaenv.Global.Set("name", "@" + name);
        luaenv.Global.Set("strip", strip);
        luaenv.DoString("bytecode = string.dump(assert(load(source, name, 't')), strip)");
        return luaenv.Global.Get<byte[]>("bytecode");
    }
}
```

Unity calls this one before each player build. Both files go into a folder called `Editor`:

```csharp
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using XLua;

public class CompileLua : IPreprocessBuildWithReport
{
    const string Source = "Lua", Target = "Assets/LuaBytecode/Resources";

    public int callbackOrder { get { return 0; } }

    public void OnPreprocessBuild(BuildReport report)
    {
        if (Directory.Exists(Target)) Directory.Delete(Target, true);   // files whose source is gone
        using (var luaenv = new LuaEnv())
        {
            foreach (string path in Directory.GetFiles(Source, "*.lua", SearchOption.AllDirectories))
            {
                string name = path.Substring(Source.Length + 1).Replace('\\', '/');
                string target = Path.Combine(Target, name + ".bytes");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, LuaBytecode.Compile(luaenv, File.ReadAllBytes(path), name));
            }
        }
        AssetDatabase.Refresh();
    }
}
```

A syntax error in any file stops the build with its file and line. The player needs no loader: `require 'ui.shop'` finds
`Resources/ui/shop.lua.bytes` by itself ([Loading Lua sources](Lua_Loaders.md#resources)). Any other place works too, as long
as your loader returns the bytes unchanged; never read them as text. In the Editor, load the sources, so that a change needs
no build:

```csharp
#if UNITY_EDITOR
luaenv.AddLoader((ref string module) =>
{
    string path = "Lua/" + module.Replace('.', '/') + ".lua";
    return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
});
#endif
```

Add `/Assets/LuaBytecode*` to your `.gitignore`: the files are made again in every build. When you delete or rename a source,
delete that folder too: until the next build, the Editor would still find the old bytecode.

## What to know

- **The Lua version must match.** Bytecode of another Lua version is refused with "version mismatch". The Editor and the
  player use the same version as long as you replace all of xLua's libraries together, and you must compile again after every
  update of xLua. That also holds for bytecode on a server, for as long as older apps download it.
- **One file serves 32-bit and 64-bit phones** with Lua 5.5.1. Both make the same bytes and run each other's
  (`Test/Native/bytecode_sizes.py`, x86 with 32 and 64 bits; an ARM phone was not tried, and has the same sizes and byte
  order). Lua 5.3 differs between them ([Compatible bytecode](compatible_bytecode.md)); LuaJIT and Lua 5.4 were not tried.
- **Lua does not check bytecode.** A damaged or crafted file can crash the game or run any native code. Load only what your
  own build made, and [sign](signature.md) what you download. Never accept it from players: `load(text, name, "t")` takes
  source only ([Security](Security.md)).
- **`strip` makes the files smaller, and errors useless.** Stripped, the 204 KB of source became 161 KB of bytecode instead of
  201 KB and took 69 KB less memory, but an error says `?:?:` in place of the file and line, and `debug.getlocal` finds no names.
  Leave it off unless you need the memory.
- **It is no protection.** Bytecode can be turned back into readable source with common tools.
- **Not every library loads it.** The core preset refuses bytecode by default. The other way round, a library
  built with `XLUA_BYTECODE_ONLY` takes nothing else and saves the compiler's size, but cannot compile in the Editor
  ([build options](../../../build/README.md#bytecode-options)).
