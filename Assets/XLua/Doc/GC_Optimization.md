# Structs without garbage

A C# struct reaches Lua as an object unless you say otherwise: C# boxes it, which makes garbage in C#, and Lua gets an object that its
collector has to find. With the attribute `[GCOptimize]` Lua holds a copy of the struct's bytes instead, without garbage in C#.

## Which structs can have it

Every struct without a reference inside, at any depth: numbers, `bool`, `char`, `decimal`, enums and structs of these. With a `string`,
an array or a class in a field the struct stays an object, and the compiler says so (warning `XLSG010`, with the name of the field).

xLua has it for these types of Unity: `Vector2`, `Vector3`, `Vector4`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Color`, `Color32`,
`Rect`, `Bounds`, `Ray` and `Ray2D`. The others, such as `RaycastHit`, are for you to add if your scripts use them.

## What to write

- On a struct of yours `[GCOptimize]`, for any other `[assembly: GCOptimize(typeof(UnityEngine.RaycastHit))]`.
- `[LuaCallCSharp]` too, so that Lua reads its fields without reflection. If it has only that one, the compiler suggests `[GCOptimize]`
  (warning `XLSG015`).
- The types whose methods take or return the struct need `[LuaCallCSharp]`, and the delegates and interfaces that carry it
  `[CSharpCallLua]`: only generated code passes it without boxing.

The details, such as properties, tables and the size of the code, are in [GCOptimize](Configure_EN.md#xluagcoptimize) and
[AdditionalProperties](Configure_EN.md#xluaadditionalproperties). What else leaves garbage in a frame is in
[Performance analysis](Performance_Analysis.md#little-garbage-in-each-frame).
