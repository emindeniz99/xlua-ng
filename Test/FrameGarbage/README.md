# The garbage of a frame

A small game with 60 objects, written twice: `normal.lua` as xLua's examples do it, `careful.lua` so that it leaves little.
`World.cs` is the C# around it, and `Program.cs` counts what a frame leaves in C# and in Lua. A measurement, not a test: nothing fails when it
gets worse. The results are in [docs/research/2026-12-24-frame-garbage.md](../../docs/research/2026-12-24-frame-garbage.md).

The parts calls, move, near, events, text, coroutines, timers and bullets are those of MoonSharp's
`src/DevTools/Research/FrameGarbage`, line by line where xLua allows it. The other parts are what only xLua has.

| File | What |
|---|---|
| `normal.lua`, `careful.lua` | The game |
| `idioms.lua` | One line of a script at a time |
| `World.cs` | The C# side of the game; the phone test runs it, too |
| `Program.cs` | The measurements; its head lists the modes |
| `Calls.cs` | What each kind of call of a frame costs, beside plain C#; a program of its own, built with `World.cs` ([results](../../docs/research/2026-12-24-frame-calls.md)) |
| `run.py` | Runs them for one or more builds and libraries in turn |

It needs the tools of a Unity editor, but no licence: see [il2cpp_linux.py](../UnityMatrix/il2cpp_linux.py). `U` is the editor's
`Data`, `WORK` a scratch folder. `--incremental 3` builds with the collector that Unity projects use by default; it needs a folder of its own.

```sh
python3 Test/GameStart/inputs.py $WORK/in        # game.lua, the ballast
python3 Test/UnityMatrix/il2cpp_linux.py --unity-data $U --unity-version 6000.0.85f1 --jobs 4 \
    --plugin build/plugin_lua55/Plugins/x86_64/libxlua.so --output $WORK/whole --main Test/FrameGarbage/Program.cs \
    --main Test/FrameGarbage/World.cs
run="python3 Test/FrameGarbage/run.py --build whole=$WORK/whole --ballast $WORK/in/game.lua --cpu 2"
$run "bytes normal 12000" "bytes careful 12000" idioms       # bytes in C#, bytes in Lua
$run --rounds 9 "speed SetFloat" "speed Call"                 # nanoseconds of the lines with these words
$run --rounds 3 "collect 1 8" "collect 20 32"                # MB of C# heap and of Lua, and what a whole collection takes
$run --rounds 5 "times normal default 10000 20 32 all" "times normal generational 10000 20 32 all"
$run --lib luajit=build/plugin_luajit/Plugins/x86_64/libxlua.so "bytes normal 12000"
```

- C# bytes are counted in blocks of 4 KB, so small numbers need many frames. Lua's bytes are counted with its collector stopped.
- `FRAME_TOP=10` prints the ten longest frames of `times`, and `FRAME_JIT=off` turns LuaJIT's compiler off, as on iOS.
- `run.py` turns off glibc's fast bins. With them, `free` merges some hundred thousand small blocks at once after a collection of
  Lua: 7 to 13 ms that a phone's allocator does not have.
- Build a change into a **new** folder. A copy of an old one crashed at start.
