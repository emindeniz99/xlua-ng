# Unity 7's CoreCLR, checked on plain .NET (2026-12-24)

Unity 7's editor and desktop players run on CoreCLR instead of Mono
([Unity's upgrade guide](https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279)).
No Unity 7 editor has run xLua. The points of that guide were read against the
code and, where plain .NET can show them, tested with
`Test/Native/coreclr_reload.py`
([Test/README.md](../../Test/README.md#code-reloads-on-coreclr)) and the managed
suite on .NET 10 (`coverage_cs_dotnet.py`: 565 tests in each of reflection,
`sourcegen` and `sourcegen-minimize`, compiled as C# 14).

What only a Unity 7 editor can show is in
[ROADMAP.md](../../ROADMAP.md#unity-7).

| Point of the guide | Result |
|---|---|
| Code reload unloads a collectible `AssemblyLoadContext` | Fixed: a context that had made a `LuaEnv` could never unload (a strong `GCHandle` per pushed callback), nor one that had used a `LuaScript` time limit (a watchdog thread that never ended). Now every mode of the test unloads and loads again, three rounds in one process |
| Delegates given to native code | Fixed: a Unity build kept no reference to them, which CoreCLR punishes with "A callback was made on a garbage collected delegate" and the end of the process. The runtime now keeps them wherever it is not Mono or IL2CPP. `LuaScript`'s dispatcher and resolver were already in static fields; the native side keeps their pointers across a reload, and the new code sets them again on first use |
| Static fields are not reset on play | Two runs in one context, and an env left in a static field, pass. xLua has no state that needs a reset; the fast-enter-play-mode variant of the editor suite covers the same on Mono |
| `AppDomain.DomainUnload`, `ProcessExit`, `Assembly.Location`, Mono libraries, `BinaryFormatter`, `Thread.Abort` | Not used by the runtime or the Editor code |
| Static constructors on other threads | The first use of xLua in a context on a background thread passes |
| An exception that leaves a managed callback ends the process | Of the 42 native callbacks all but `Panic` (ROADMAP.md) catch everything and hand the error to Lua. An exception from more than 20 kinds of callback was thrown under `pcall` and without: each became a Lua error and a C# exception. C# never raises a Lua error with `longjmp` through managed frames (`csharp_function_wrap`) |
| Reflection.Emit | Works in a collectible context. Fixed: a bridge for an internal interface failed on CoreCLR (access checks that Mono does not make), and the runtime needed one of the .NET SDK's own defines to compile |
| `AppDomain.GetAssemblies` may list assemblies that are unloading | Fixed for type lookup by name: xLua's own load context goes first. The `[CSharpCallLua]` scan and the generated bindings' registration still read the whole list |
| C# 14 (spans change overload binding) | The runtime, the suite and the generated bindings compile as C# 14 and pass; no difference from C# 12 was seen |
| `IntPtr.ToInt32` throws on overflow | Three uses, each for a string length that Lua limits below 2 GB |
