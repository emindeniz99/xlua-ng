# What a game pays when it starts

Times and memory of the first steps with xLua-NG, compiled by IL2CPP, on Linux x64 without the engine: registering the
bindings, `new LuaEnv`, 50 C# types with generated code and by reflection, 204 KB of Lua as source and as bytecode, first
calls. Each step runs in a process of its own, because a first call is only once a first call. Not a test: nothing
fails when it gets slower. The results are in
[docs/research/2026-12-24-game-start.md](../../docs/research/2026-12-24-game-start.md).

| File | What |
|---|---|
| `inputs.py` | Writes the 50 types and the Lua, the same Lua as MoonSharp's `src/DevTools/Research/GameStart` |
| `Program.cs` | The steps |
| `run.py` | Runs them for one or more builds in turn, with a copy of the first build to show the noise |

It needs the tools of a Unity editor, but no licence: see [il2cpp_linux.py](../UnityMatrix/il2cpp_linux.py). The first
build takes about two minutes with four jobs. `WORK` is a scratch folder; `libxlua.so` must be built from the same tree.

```sh
python3 Test/GameStart/inputs.py $WORK/in
cat Test/GameStart/Program.cs $WORK/in/Types.cs > $WORK/main.cs
export GAMESTART_DIR=$(realpath $WORK/in) GAMESTART_STEP=dump        # the build runs the program once: this writes the bytecode
python3 Test/UnityMatrix/il2cpp_linux.py --unity-data "$UNITY_DATA" --unity-version 6000.0.85f1 \
    --plugin build/plugin_lua55/Plugins/x86_64/libxlua.so --output $WORK/base --main $WORK/main.cs --jobs 4
python3 Test/GameStart/run.py --work $WORK/in --build base=$WORK/base --rounds 25 --cpu 2
```

To compare a change, build it into another **new** folder and add `--build change=FOLDER`. The machine must be idle.
Instruction counts repeat better than times: `valgrind --tool=callgrind` runs the program too, with the environment that
`run.py` sets.
