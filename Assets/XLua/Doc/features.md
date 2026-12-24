# Features

What xLua can do, in lists. The [README](../../../README.md) says on which Unity versions and platforms, and what differs from Tencent's xLua.

## Overview

- Lua 5.5.1 by default; 5.4.9, 5.3.6 and LuaJIT 2.1 as other builds ([which one](Faq_EN.md#which-lua-version-should-i-use)).
- Calls in both directions through generated code, or through reflection where there is none. A script does not see the difference, but reflection is slower, and in the [minimal preset](Configure_EN.md#presets) it is off.
- A source generator writes that code while Unity compiles, so there is no generation step and no folder to keep up to date.
- Configuration with attributes, on a type or at assembly level for types that are not yours ([Configuration](Configure_EN.md)).
- `link.xml` entries against code stripping, written by the generator.
- No garbage in C# for numbers, booleans, enums and structs with [`GCOptimize`](GC_Optimization.md), through delegates, interfaces, `LuaTable` and `LuaFunction` ([what still leaves some](Performance_Analysis.md#little-garbage-in-each-frame)).
- A type is loaded when a script first uses it.
- References to destroyed `UnityEngine.Object` instances are released by themselves.
- Lua libraries written in C can be [added](Add_Remove_Lua_Lib.md).
- [`LuaScript`](LuaScript.md) (preview): a sandbox with limits for scripts you do not trust.

## C# members that can be patched

- Constructors and finalizers.
- Instance and static methods, including generic methods.
- Operator overloads.
- Instance and static properties.
- Events.

## Loading Lua code

- Load a string, optionally execute it immediately, or return a delegate or `LuaFunction` that accepts script arguments when called.
- Load files in Unity's `Resources` directory directly with `require`.
- Use a custom loader that is invoked by Lua's `require`, receives the `require` argument, reads the Lua code, and returns it.
- Retain Lua's existing loading mechanisms.

## Calling C# from Lua

- Create C# objects.
- Access C# static and instance properties and fields, and call static and instance methods.
- Use inheritance: a child object can call parent methods and access parent properties; a child module can call parent static methods and access parent static properties.
- Use extension methods like ordinary instance methods.
- Use `out` and `ref` parameters: `out` maps to a Lua return value; `ref` maps to a Lua argument and a Lua return value.
- Call overloaded functions: [the best match wins](Faq_EN.md#can-lua-call-overloaded-c-methods). Some, such as `short` next to `int`, Lua cannot tell apart; call those through a method with another name.
- Use C#'s operators: `+`, `-`, `*`, `/`, `%`, `==`, `<`, `<=`, unary `-`, `[]`, and with Lua 5.3 and later the bitwise ones.
- Omit C# parameters that have default values.
- Pass variadic arguments individually; they do not need to be packed into an array.
- Call [generic methods](Faq_EN.md#can-i-call-generic-methods), within what a phone can run.
- Convert numbers or strings to enum values.
- Call C# delegates, add or remove them with `+` and `-`, and pass Lua functions to C# as delegates.
- Add and remove event callbacks.
- Pass 64-bit integers without garbage or loss of precision. Lua 5.3 and later have them built in; `ulong` arrives with the same bits as a `long`, and [`uint64`](XLua_API_EN.md#unsigned-64-bit-is-supported) works on it as unsigned.
- Convert Lua tables automatically to complex C# types. For example, `obj.complexField = {a = 1, b = {c = 1}}` can populate a C# field whose type is a struct or class nested two levels deep.
- Use `typeof` to obtain a C# `Type` object.
- Copy a struct with `xlua.structclone`.
- Pass `decimal` values without GC allocations or precision loss.

## Calling Lua from C#

- Call Lua functions through a delegate or `LuaFunction`.
- Access Lua tables through the generic `LuaTable` `Get`/`Set` APIs, specifying key and value types to avoid GC allocations; through an interface marked `CSharpCallLua`; or by copying values into a struct or class.

## Lua virtual machine

- Read and set Lua virtual machine GC parameters.

## Tools

- [A profiler](Performance_Analysis.md) that sorts Lua functions by total time, average or calls, with file and line, also on a device.
- [Memory snapshots](Performance_Analysis.md#lua-memory) and an Editor window that shows what keeps an object alive.
- [LuaCATS definitions](LuaCATS.md): your Lua editor completes and checks `CS.*`.
- [Hotfixing](Hotfix_EN.md) of C# methods with Lua.
- [Validate Setup](Configure_EN.md#validate-setup), which names faults of the setup.
