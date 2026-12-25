# Soak

A made-up game that runs for hours in minutes, to find memory that is lost a
little in every frame. No other suite does that: a test ends before 100 bytes
per frame show.

```sh
cmake -S build -B /absolute/path/build -DLUA_VERSION=5.5.1 -DXLUA_LUASCRIPT=ON -DCMAKE_BUILD_TYPE=Release
cmake --build /absolute/path/build
python3 Test/Soak/soak.py --plugin /absolute/path/build/libxlua.so --output /absolute/path/output
python3 Test/Soak/soak.py --plugin ... --output ... --runtime dotnet --frames 100000 --every 5000 events values
```

The first command line runs 1,000,000 frames of every part on Mono and on .NET,
about five minutes together; the second only two parts.

| Part | What it does in every frame |
|---|---|
| `objects` | A C# object is made, kept in Lua tables by id and by name, changed (structs too), and removed after 200 frames |
| `coroutines` | Lua coroutines that wait some frames and end, or are dropped while they wait |
| `events` | Lua functions become handlers of an instance event and a static one and C# delegates. Every second object goes with its handler still on it; no delegate is disposed |
| `errors` | Errors of scripts and of C#, caught by `pcall`, by `xpcall` and by C# |
| `values` | `LuaTable` and `LuaFunction` with and without `Dispose`, an interface over a Lua table, collections, bytes, paths, new string keys all the time |
| `reload` | One `LuaEnv` loads a file again, code that is new each time and a module through `require` |
| `envs` | Every 500 frames a `LuaEnv` is made, used and disposed; one that a delegate still holds, which IL2CPP's collector can cause, later |
| `dropped` | Lua makes 50 C# objects, and 5 delegates of new Lua functions, and drops them. The run fails when the env holds 20,000 of them at any time, not only after a full collection |
| `scripts` | `LuaScript`: host functions, handles, coroutines that are disposed while they wait, an instruction limit that ends a loop, loads, and every 200 frames a script that is made and disposed. .NET only: `mcs` does not compile `LuaScript` |

Every `LuaEnv` is ticked once per frame. Every sample is taken after full
collections on both sides, at a frame where each part keeps what it kept at the
sample before. The columns are the managed heap, the memory of the Lua states,
everything the process holds from `malloc` (glibc's `mallinfo2`; 0 elsewhere),
which includes what xLua's C code allocates outside a Lua state and the
runtime's own data, the process's resident memory and the time per frame.

The run ends with `SOAK_FLAT`, or with `SOAK_GROWS` and exit code 1 when the
managed, the Lua or the `malloc` memory grows by 1 byte per frame or more after
the first quarter, and by 128 KB (`malloc` 256 KB) in all: a run of 60,000
frames sees 3 bytes per frame (6 for `malloc`), one of 1,000,000 sees 1. The slope is the median over all pairs of samples. The time
per frame is printed for a reader and fails nothing. .NET runs without tiered
compilation, whose compiler allocates for minutes.

`dropped` needs Lua 5.3 to 5.5: on LuaJIT the delegates of new Lua functions still pile up
([why](../../docs/research/2026-12-25-dropped-objects.md)). On Lua 5.3.6 use
30,000 frames between samples: one of Lua's tables is at times twice as large (128 KB), which a short run can take
for growth. 600,000 frames on Mono are flat.

When something grows: run the parts one by one, then make the smallest program
of the part. The results of 2026-12-24 are in
[docs/research/2026-12-24-soak.md](../../docs/research/2026-12-24-soak.md).
