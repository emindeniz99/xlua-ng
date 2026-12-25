# Adding a Lua library written in C

A Lua library in C or C++ (lua-rapidjson, lpeg, lua-protobuf) has to be compiled into xLua's native library, since iOS loads no other. This page adds lua-rapidjson as an example. A library in pure Lua needs none of this: load it like a script.

xLua's library already has LuaSocket and `mime`: it registers `socket`, `socket.core`, `mime` and `mime.core` in `package.preload` by itself. The minimal preset leaves them out, and so do `-DXLUA_LUASOCKET=OFF` and `-DXLUA_MIME=OFF` ([build/README.md](../../../build/README.md#luasocket-and-mime)). [ECOSYSTEM.md](../../../docs/ECOSYSTEM.md#data-and-serialization) lists libraries for other needs.

## How it is done

There are three steps:

1. Modify the build file and project settings. Compile the extensions you want to integrate into the XLua Plugin directory.
2. Call the C# APIs on xLua so that the extensions can be loaded as needed (when required in the Lua code).
3. (Optional) If you need to use 64-bit integers in your extensions, you can use xLua's 64-bit extension library to work with C#.

### First, add extensions & compile.

Preparations

1. Put the folder `build` of this repository, with xLua's C sources, next to the `Assets` folder of your Unity project.

   Download the lua-rapidjson code and place it anywhere you like. In this tutorial, we place the rapidjson header file in the $UnityProj\build\lua-rapidjson\include directory, and place the extended source code rapidjson.cpp in the $UnityProj\build\lua-rapidjson\source directory (Note: $UnityProj refers to your project directory).

2. Add extensions to CMakeLists.txt

   xLua’s platform Plugins are compiled using CMake. The advantage of this is that the compilations of all platforms are written in a makefile, and most compilation processing logic is cross-platform.

   XLua's CMakeLists.txt provides extension points (all lists) for third-party extensions:
   1. THIRDPART_INC: Third-party extension header search path.
   2. THIRDPART_SRC: Third-party extended source code.
   3. THIRDPART_LIB: The library on which third-party extensions rely.

   The following is added with RapidJSON:

   ```cmake
   #begin lua-rapidjson
   set (RAPIDJSON_SRC lua-rapidjson/source/rapidjson.cpp)
   set_property(
   SOURCE ${RAPIDJSON_SRC}
   APPEND
   PROPERTY COMPILE_DEFINITIONS
   LUA_LIB
   )
   list(APPEND THIRDPART_INC  lua-rapidjson/include)
   set (THIRDPART_SRC ${THIRDPART_SRC} ${RAPIDJSON_SRC})
   #end lua-rapidjson
   ```

3. Compile platforms

   Run the script of each platform, `make_<platform>_<runtime>`: for the default Lua 5.5.1 for example `make_android_lua55.sh`, `make_ios_lua55.sh`, `make_osx_lua55.sh` and `make_win_lua55.bat`. The libraries land in `plugin_lua55/Plugins`, those of another runtime in `plugin_lua54`, `plugin_lua53` or `plugin_luajit`. The Editor needs the library of your own computer too. [build/README.md](../../../build/README.md) has the requirements.

   With the minimal preset, also set the CMake option `XLUA_EXPORTS_EXTRA=luaopen_rapidjson`: its Android and Linux libraries export only the functions that xLua's own C# imports.

   The Android scripts (`make_android_lua53.sh`, `make_android_lua54.sh`, `make_android_lua55.sh`, `make_android_luajit.sh`) need an installed Android NDK r30 (the current LTS): set `ANDROID_NDK` to its directory (`ANDROID_NDK_HOME` and `ANDROID_NDK_ROOT` also work). Each builds armeabi-v7a, arm64-v8a, x86 and x86_64 at API 23, the lowest level xlua-ng supports; `ANDROID_ABIS`, `ANDROID_API_LEVEL` and `XLUA_BUILD_ROOT` override the defaults. Building LuaJIT for the 32-bit ABIs also needs a 32-bit host compiler (`gcc-multilib`).

### Second, C# side integration:

Each C extension library on Lua will provide a function, luaopen_xxx, where xxx is the name of the dynamic library. For example, the function for the Lua-RapidJSON library is luaopen_rapidjson. Such functions are automatically called by the Lua virtual machine when loading the dynamic library. In the mobile platform, we cannot load the dynamic library due to iOS restrictions. They are compiled directly into the process instead.

For this purpose, xLua provides an API to replace this feature, a method of LuaEnv: `public void AddBuildin(string name, LuaCSFunction initer)`.

Parameters:

- `name`: name of the buildin module, a parameter entered during require.
- `initer`: the initialization function. Its prototype is `public delegate int lua_CSFunction(IntPtr L)`. This must be a static function and be modified with the property `MonoPInvokeCallbackAttribute`. This API will check these two conditions.

We use calling luaopen_rapidjson to show how to use it.

Import luaopen_rapidjson with P/Invoke in a class of your own, and write a static function next to it that satisfies the definition of lua_CSFunction. You can write initialization work in it, such as calling luaopen_rapidjson. Here is the complete code (upstream's tutorial extended `partial class XLua.LuaDLL.Lua` instead; that class is in the `XLua.Core` assembly now, and a script in another assembly cannot extend it):

```csharp
using System;
using System.Runtime.InteropServices;
using XLua;
using XLua.LuaDLL;

public static class RapidJson
{
    // The library that holds the function: the xLua plugin, or the player itself where plugins are static.
#if (UNITY_IOS || UNITY_TVOS || UNITY_WEBGL || UNITY_SWITCH) && !UNITY_EDITOR
    const string Library = "__Internal";
#else
    const string Library = "xlua";
#endif

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    static extern int luaopen_rapidjson(IntPtr L);

    [MonoPInvokeCallback(typeof(lua_CSFunction))]
    public static int Load(IntPtr L)
    {
        return luaopen_rapidjson(L);
    }
}
```

Then call AddBuildin:

```csharp
luaenv.AddBuildin("rapidjson", RapidJson.Load);
```

A module in `package.preload` is found before the built-in libraries, so a name that the native library already registers there (`socket`, `socket.core`, `mime`, `mime.core`) cannot be replaced with `AddBuildin`; build without that module, or set `package.preload[name] = nil` first.

After this, it should work properly. Try the extension in the Lua code:

```lua
local rapidjson = require('rapidjson')
local t = rapidjson.decode('{"a":123}')
print(t.a)
t.a = 456
local s = rapidjson.encode(t)
print('json', s)
```

### Third, 64-bit transformation

Include the i64lib.h file in a file that requires a 64-bit transformation.
The header file include these APIs:

```c
// Push an int64/uint64 onto the stack
void lua_pushint64(lua_State* L, int64_t n);
void lua_pushuint64(lua_State* L, uint64_t n);
// Test whether the value at stack position pos is an int64/uint64
int lua_isint64(lua_State* L, int pos);
int lua_isuint64(lua_State* L, int pos);
// Read an int64/uint64 from stack position pos
int64_t lua_toint64(lua_State* L, int pos);
uint64_t lua_touint64(lua_State* L, int pos);
```

Use these APIs where the extension exchanges 64-bit values with Lua.

### Removing an extension

Reverse the integration steps: remove its CMake include paths, sources, and libraries; remove its C# initializer registration and P/Invoke declarations; then rebuild every native plugin used by the project. Remove Lua require calls that depend on the extension.

