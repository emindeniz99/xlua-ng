# The ten most expensive kinds of call in a frame

Date: 2026-12-24. xlua-ng with source-generated code and `XLUA_STRICT_ARGUMENTS`,
Lua 5.5.1, built with IL2CPP for Linux x64 (Unity 6000.0.85f1, High stripping).
No phone: a phone is several times slower, and the order can be another one.

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## Method

- [Test/FrameGarbage/Calls.cs](../../Test/FrameGarbage/Calls.cs) runs each kind
  of call in a loop and takes off the empty loop. It runs the same work as C#,
  too. The numbers of one run move by up to 10 %; a few by more.
- "In a frame" is how often the eight parts of `normal.lua` (60 objects, see
  [2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md)) make the call. It
  was counted by reading them.
- The nine programs of `games.lua` never call C# in their loops, so they do not
  appear here.

## The table [C]

Before is without `xlua_struct_maths`, after is with it. C# bytes are 0 except
for the text.

| Call | In a frame | Before, ns | After, ns | C#, ns | Before, µs a frame | After | Bytes in Lua |
|---|---|---|---|---|---|---|---|
| `p = t.position` | 180 | 179 | 181 | 2.3 | 32.2 | 32.5 | 52 |
| `a - b` | 60 | 424 | 106 | 2.9 | 25.4 | 6.4 | 52 |
| C# calls `f.Call(table, dt)` | 60 | 178 | 175 | 0 | 10.7 | 10.5 | 0 |
| `Vector3(x, y, z)` | 60 | 151 | 115 | 0.7 | 9.1 | 6.9 | 52 |
| `v.magnitude` | 60 | 124 | 66 | 1.3 | 7.4 | 3.9 | 0 |
| `world.Player`, an object | 60 | 123 | 118 | 0 | 7.4 | 7.1 | 0 |
| `t.position = p` | 60 | 122 | 123 | 2.2 | 7.3 | 7.4 | 0 |
| `v.x` | 180 | 36 | 37 | 0 | 6.5 | 6.7 | 0 |
| C# raises an event of Lua | 3 | 258 | 235 | 0 | 0.8 | 0.7 | 0 |
| `label.Text = 'a new text'` | 1 | 582 | 635 | 123 | 0.6 | 0.6 | 95, and 57 in C# |

Together 107 µs before and 83 µs after. A C# time of 0 is less than the loop
can show.

Other calls that games make, not in those parts:

| Call | Before, ns | After, ns |
|---|---|---|
| `q * v` | 703 | 107 |
| `a == b` | 359 | 48 |
| `list[i]` | 356 | 199 |
| `2 * v` | 318 | 125 |
| `v * 2` | 286 | 109 |
| `-v` | 154 | 99 |
| `Vector3.Distance(a, b)` | 155 | 45 |
| `Vector3.Dot(a, b)` | 147 | 43 |

Later the same day each new vector of these operations became 12 to 16 ns
slower (`a - b` 117 in place of 104, the least of six runs with either library in
turn): the result's metatable is looked up each time, since a script can replace
it with `xlua.setmetatable`. The tables have the times before that.

## What was made faster

1. **Vector maths.** `xlua_struct_maths` calculates `+ - * / == -v`, `new`,
   `Dot`, `Cross`, `Distance`, `magnitude`, `sqrMagnitude` and the products of a
   `Quaternion` in `xlua.c`, for `Vector2`, `Vector3`, `Vector4` and
   `Quaternion`. Everything that is not the plain case goes to C# as before.
2. **`list[i]`.** An indexer with one integer key no longer tries the members of
   the type first and reads the object and the key in one native call. It is 44 %
   faster, so not quite halved.

The stripped Linux library grew by 8,192 bytes (488,992 to 497,184), which is
about as exact as its alignment allows.

## Equal to C#, to the last bit

- [Test/Native/StructMaths/Maths.cs](../../Test/Native/StructMaths/Maths.cs)
  compares 44 operations over 100,000 operands each with Unity's own types as
  IL2CPP code, with extreme values, NaN and infinities: no bit differs on Lua
  5.5.1 [C]. Its run on LuaJIT gave the same for the operations [C].
- A fused multiply-add rounds once instead of twice. On ARM64, GCC 13 makes 18 of
  them in `xlua.c` by itself, and Clang 20 makes 25 with `-ffp-contract=fast`,
  also where the pragma `FP_CONTRACT OFF` stands. With `-ffp-contract=off`, which
  `CMakeLists.txt` sets for this file, GCC makes none; Clang makes none by default
  [C]. These objects were compiled and disassembled, not run.
- It is also checked where it runs: at the first use of an operation in a state,
  C# and `xlua.c` calculate 14 samples. If one bit differs, C# keeps the
  operation. This would catch another formula in another version of Unity. Samples
  cannot prove equality; the run above is the stronger evidence.
- The first nine samples were too weak for fused C#: most fused products round to the
  same float. With `-ffp-contract=fast`, which Unity does not set but a project can,
  operations passed them, stayed in `xlua.c` and differed from C# in the last bits.
  In a model that fuses each set of products in turn, 18 of the 19 operations that
  add products let some set pass [C]. Six samples found by a search took the place of
  one: no set passes for any operation. For `Quaternion * Vector3` with its 27
  products all 2^27 sets were tried once [C];
  [struct_maths_samples.py](../../Test/Native/struct_maths_samples.py) repeats
  200,000 of them and all sets of the others.
- The same script compiles Unity's formulas with `-ffp-contract=fast`. GCC 13 fuses in
  all 19 operations, and `xlua.c` refuses all 19, on x64 and on ARM64 under qemu [C].
  Clang with its vectors leaves 6 at `-O2` and 1 at `-O3` unfused on x64. Those give
  the same bits for a million numbers, and rightly stay in `xlua.c` [C].
- **On ARM64 `Maths.cs` gives the same bits** [C]: IL2CPP code of 6000.0.85f1 under
  qemu, and `xlua.c` takes every operation. The next section says why Android's C# is
  not fused.

## Is Unity's C# fused on phones?

Not on Android [C]:

- The il2cpp of 2021.3.45f2, 2022.3.62f3 and 6000.0.85f1 passes no `-ffp-contract`
  and no `-ffast-math` for Android ARM64. Seen with `il2cpp --compile-cpp
  --platform=Android --architecture=ARM64` and a stand-in for the NDK that writes
  down its arguments. So the default of the NDK's Clang holds.
- Clang 9 (NDK r21e) and 12 (r23b) fuse nothing by default, as for Unity 2021.3
  and 2022.3. Clang 18 (r27c, Unity 6000.0) has `on`: it fuses within one expression.
- il2cpp writes `il2cpp_codegen_add(il2cpp_codegen_multiply(a, b), c)`. The
  multiplication is in a function of its own, so `on` finds nothing. Fused
  instructions in `UnityEngine.CoreModule.cpp` of 6000.0 for ARM64, Ubuntu's
  Clang 18: 0 without a flag, 0 with `on`, 0 with `off`, 156 with `fast`. The NDK's
  Clang 18: 0 without a flag, 150 with `fast`.

iOS is open [U]. il2cpp does not build for it on Linux. No assembly of its build
tools but `Bee.Toolchain.GNU.dll` names the setting, so there is probably no flag
either, and `on` would find nothing there too. The phone test says it: its check
`Vector maths` counts the operations that `xlua.c` took, 42 of 42 as IL2CPP code on
x64 and ARM64. With C# compiled with `fast` it was 29 with the first nine samples; with
the 14 of today it was not measured again [C].

## What cannot be halved without new rules

- **`t.position`** is the most expensive call left. About 60 of its 180 ns are the
  new struct in Lua and about 80 the way into C# and back. Less is possible only if
  a script reuses a struct, which is a rule for the user.
- **`f.Call(table, dt)`** takes 175 ns; the same function as a delegate
  (`[CSharpCallLua]`) takes 63. The user can choose that today.
- **`Vector3(x, y, z)`**: what is left is mostly the new struct.
