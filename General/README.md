# xLua for general C# applications

xLua without Unity, for .NET and Mono programs. What belongs to Unity is left out:
`print` writes to the console, and `require` does not look into `Resources` or
StreamingAssets. The bridge is the same, so the [guides](../docs/README.md) hold
here too.

## Quick start

You need Python 3, Mono with its compiler `mcs`, which builds the DLL, and for a
.NET program the .NET SDK.

1. **The C# side.** In a clone of this repository:

   ```sh
   python3 Tools/build_tools.py --output ../xlua-tools   # writes ../xlua-tools/XLua.Mini.dll
   ```

2. **The native library** for your system and CPU, from the last CI run
   ([step 1 of the quick start](../README.md#1-put-the-package-into-your-project), with the C# of the
   same commit) or [built by you](../README.md#build-the-native-library-yourself). It stands next to the
   program: `libxlua.so` on Linux, `libxlua.dylib` on macOS, `xlua.dll` on Windows.

3. **A program:**

   ```csharp
   using XLua;

   public class XLuaTest
   {
       public static void Main()
       {
           LuaEnv luaenv = new LuaEnv();
           luaenv.DoString("CS.System.Console.WriteLine('hello world')");
           luaenv.Dispose();
       }
   }
   ```

   On Mono, `mcs -r:XLua.Mini.dll Hello.cs`, then `mono Hello.exe`. On .NET, a project file with the two libraries
   beside it, and `dotnet run`:

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <PropertyGroup>
       <OutputType>Exe</OutputType>
       <TargetFramework>net10.0</TargetFramework>
     </PropertyGroup>
     <ItemGroup>
       <Reference Include="XLua.Mini.dll" />
       <None Include="libxlua.so" CopyToOutputDirectory="PreserveNewest" />
     </ItemGroup>
   </Project>
   ```

Both ran on 2026-12-24 on Linux x64 (Mono 6.8, .NET 10).

## Generated code

Without it, xLua reaches C# through reflection, which is slower. The xLua source
generator writes the code while the program compiles; there is no other step.

1. Configure the types with attributes ([Configuration](../Assets/XLua/Doc/Configure_EN.md)). Configuration
   lists are not read; `XLuaGenerate --migrate` converts them once
   ([Converting configuration lists](../Assets/XLua/Doc/Migrating_Configuration.md)).
2. Build the generator: `python3 Tools/build_source_generator.py --output <build folder>` writes
   `<build folder>/bin/XLua.SourceGenerator/XLua.SourceGenerator.dll` (it needs the .NET SDK pinned in `mise.toml`).
3. In a .NET project, add these lines:

   ```xml
   <DefineConstants>$(DefineConstants);XLUA_GENERAL</DefineConstants>   <!-- in the PropertyGroup -->
   <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
   <Analyzer Include="XLua.SourceGenerator.dll" />                      <!-- in the ItemGroup -->
   ```

   For a program that runs on Mono, compile with the .NET SDK's `csc` against Mono's assemblies, as
   `Test/Native/run_managed.py` does. The generator needs Roslyn 4.3.1 or later, which Mono's `mcs` and `csc` are not:

   ```sh
   dotnet <dotnet folder>/sdk/<version>/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib -unsafe \
       -define:XLUA_GENERAL \
       -analyzer:<build folder>/bin/XLua.SourceGenerator/XLua.SourceGenerator.dll \
       -r:../xlua-tools/XLua.Mini.dll \
       -r:<mono>/lib/mono/4.5/mscorlib.dll -r:<mono>/lib/mono/4.5/System.dll \
       -r:<mono>/lib/mono/4.5/System.Core.dll -r:<mono>/lib/mono/4.5/Facades/netstandard.dll \
       -out:App.exe *.cs
   ```

   `-generatedfilesout:<folder>` also writes the generated sources to a folder.
   Warning CS8032 or CS9057 means that the generator did not load; its own
   messages start with `XLSG`.

For minimized wrappers, define `GEN_CODE_MINIMIZE` in the application and
build `XLua.Mini.dll` with it too (`python3 Tools/build_tools.py --define
GEN_CODE_MINIMIZE`); warning `XLSG013` reports a mismatch.
`XLUA_PRESET_MINIMAL` selects the same mode unless `XLUA_NO_GCM` is defined,
so build `XLua.Mini.dll` with the application's preset defines. Instead of
referencing `XLua.Mini.dll`, the application can also compile the xLua sources
that `vs2013/XLua.Mini.csproj` lists (the folder's name is from upstream).

## Hotfixing

The hotfix bridges also come from the source generator: compile each assembly
with `[Hotfix]` types as above, with `HOTFIX_ENABLE` defined, and xLua with
`HOTFIX_ENABLE` too (`python3 Tools/build_tools.py --define HOTFIX_ENABLE`
builds such an `XLua.Mini.dll`, or compile the xLua sources into the
application). Then run `XLuaHotfixInject <assembly> <xLua assembly> <id map>
[search paths...]` on the executable or library; when xLua is compiled into
the application, the assembly and the xLua assembly are the same file.
Follow the [hotfix guide](../Assets/XLua/Doc/Hotfix_EN.md) for configuration and
instrumentation requirements. After injecting several assemblies, each with its
own id map, `XLuaHotfixInject --merge-id-maps <output> <map>...` writes the
`hotfix_id_map` module that `xlua.util.auto_id_map()` loads (see
[Several hotfix assemblies](../Assets/XLua/Doc/Hotfix_EN.md#several-hotfix-assemblies)).
