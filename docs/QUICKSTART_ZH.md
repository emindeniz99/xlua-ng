# 中文快速入门与迁移

> 本页只概括英文文档的内容，以英文文档为准。欢迎母语读者在
> [issue](https://github.com/emindeniz99/xlua-ng/issues) 或 pull request 中指正用词和错误。
> (This page only summarises the English guides. Corrections from native readers are welcome.)

xLua-NG 是 [Tencent/xLua](https://github.com/Tencent/xLua) 的独立社区分支，与腾讯没有隶属关系，
也未获腾讯认可。它保留 `XLua` 命名空间和桥接 API，默认使用 Lua 5.5.1，也可以选用 Lua 5.4.9、
5.3.6 或 LuaJIT 2.1。

**项目仍在开发中，还没有发布任何版本。** 目前需要自己从源码编译，API 也可能变化。

## 支持的 Unity 版本

- macOS：Unity 2021.3 LTS 到 6000.6。
- Windows 和 Linux：2022.3 LTS 到 6000.6。这两个系统上的插件还没有在 Unity 里运行过，
  只通过了 Unity 之外的测试。
- Windows 和 Linux 上的 Unity 2021.3 不能运行源生成器（source generator），因为它的编译器太旧。
  脚本在编辑器里仍可运行，但带有 `[CSharpCallLua]` 配置的 IL2CPP 构建会失败。
- Unity 6.7 LTS 还没有测试过。

各平台的测试情况见 [README](../README.md#supported-versions-and-platforms)。

## 安装

最快的方法是 README 的 [Quick start](../README.md#quick-start)：下载最近一次 CI 编译好的库，生成包文件夹并放进项目的
`Packages`。Unity 6.7 起默认拒绝没有签名的 tarball，所以不要用 “Add package from tarball”。

下面是放进 `Assets` 的方法。以下命令都在本仓库的根目录运行。

1. **编译原生库。** 仓库不包含编译好的库。各平台的脚本和所需工具见
   [build/README.md](../build/README.md)。

   macOS 编辑器：

   ```sh
   XLUA_BUILD_ROOT=../xlua-build build/make_osx_lua55.sh
   XLUA_BUILD_ROOT=../xlua-build build/make_osx_silicon_lua55.sh
   ```

   Linux 编辑器：

   ```sh
   (cd build && ./make_linux_lua55.sh)
   ```

   Windows 编辑器（需要 Visual Studio 的 C++ 工具）：

   ```bat
   build\make_win_lua55.bat
   ```

   macOS 的结果在 `../xlua-build/plugin_lua55`，Linux 和 Windows 的结果在 `build/plugin_lua55`。

2. **复制文件。** 把 `Assets/XLua`（至少 `Core` 和 `Src`）和 `Assets/Plugins` 复制到你的项目的
   `Assets` 文件夹，再把编译得到的 `Plugins` 文件夹覆盖到 `Assets/Plugins`。请保留 `.meta` 文件，
   插件的导入设置在里面。

   ```sh
   cp -R Assets/XLua Assets/Plugins <project>/Assets/
   cp -R build/plugin_lua55/Plugins <project>/Assets/   # macOS: ../xlua-build/plugin_lua55/Plugins
   ```

3. **安装源生成器。** 需要 .NET SDK，版本见 [mise.toml](../mise.toml)（用
   [mise](https://mise.jdx.dev) 时运行 `mise install dotnet`，`PATH` 里已有的 `dotnet` 也可以）：

   ```sh
   python3 Tools/build_source_generator.py --output ../xlua-sourcegen \
       --install <project>/Assets/XLua/Src/Analyzers
   ```

   没有源生成器时，xLua 通过反射访问所有类型，而且在打包后的程序里，大多数 `[CSharpCallLua]`
   委托无法使用。

也可以自己制作 UPM 包，见 [README](../README.md#as-a-upm-package-preview)。

如果你的脚本在自己的 asmdef 里，请在它的引用中加上 `XLua` 和 `XLua.Core`。
没有 asmdef 的脚本不需要改动。

## 第一个脚本

```csharp
using UnityEngine;
using XLua;

[CSharpCallLua]
public delegate double LuaMax(double a, double b);

public class HelloLua : MonoBehaviour
{
    LuaEnv luaEnv;
    LuaMax max;

    void Start()
    {
        luaEnv = new LuaEnv();
        luaEnv.DoString("CS.UnityEngine.Debug.Log('hello from Lua')");

        max = luaEnv.Global.GetInPath<LuaMax>("math.max");
        Debug.Log(max(32, 12));   // 32
    }

    void OnDestroy()
    {
        max = null;   // 释放 LuaEnv 之前，先释放引用 Lua 函数的委托
        luaEnv.Dispose();
    }
}
```

- 整个游戏通常只用一个 `LuaEnv`，不要每次调用都新建。
- Lua 要调用的 C# 类型用 `[LuaCallCSharp]` 标记；用来接收 Lua 函数的委托和接口用
  `[CSharpCallLua]` 标记。不是自己写的类型，用程序集级别的特性：

  ```csharp
  [assembly: XLua.LuaCallCSharp(typeof(UnityEngine.Transform))]
  ```

- 新项目请启用 `XLUA_STRICT_ARGUMENTS`：在 `Assets/csc.rsp`（没有就新建）中加一行
  `-define:XLUA_STRICT_ARGUMENTS`，对编辑器和所有平台都有效。这样漏传或传错参数
  （例如 `p:Hit('x')`）会报错，而不是悄悄传入 0。
  见 [XLUA_STRICT_ARGUMENTS](../Assets/XLua/Doc/XLua_API_EN.md#xlua_strict_arguments)。
- `LuaEnv` 不是沙盒，其中的脚本可以访问 C#。不可信的脚本请用
  [LuaScript](../Assets/XLua/Doc/LuaScript.md)（预览）。

## 从 Tencent/xLua 迁移

先备份项目，或提交到版本控制。

1. **替换全部 xLua 原生插件。** 上游的库通不过版本检查，创建第一个 `LuaEnv` 时就会报错。
2. **安装源生成器**（见上文）。菜单 **XLua > Generate Code** 已经删除，绑定代码在 Unity
   编译脚本时自动生成。
3. **转换配置列表。** `[LuaCallCSharp] static List<Type>` 这类列表不再生效。运行一次
   **XLua > Migrate Configuration to Attributes**，然后删除这些列表。
   见 [Converting configuration lists](../Assets/XLua/Doc/Migrating_Configuration.md)。
4. **删除 Generate Code 的输出：** `Assets/XLua/Gen` 里的 C# 文件和 `link.xml`。
   如果 `Assets/XLua/Gen/Resources` 里有热修复（hotfix）的 id 映射文件，请保留它。
5. **检查 asmdef 引用：** 使用 xLua 的 asmdef 需要引用 `XLua` 和 `XLua.Core`。
6. **运行 XLua > Validate Setup。** 它会报告残留文件、缺少的引用和没有绑定的类型。

从 Tencent/xLua 迁移的项目不会自动启用 `XLUA_STRICT_ARGUMENTS`，漏传的参数仍然是 0。准备好之后再启用，步骤见
[Switching on XLUA_STRICT_ARGUMENTS](MIGRATING.md#switching-on-xlua_strict_arguments)。

常见的行为变化：

- Lua 5.5 拒绝 Lua 5.3 的字节码，需要重新编译。`for` 循环的循环变量是只读的。
- 小数不能再传给 C# 整数参数：`obj:SetLevel(2.75)` 会报错。请用 `math.floor`，
  在 Lua 5.3 及以上版本也可以用 `//`。`3.0` 仍然可以。
- 调用重载方法时选择最匹配的重载，而不是第一个能用的。
- 给结构体或枚举参数传 `nil` 会报错。
- 如果使用 `SignatureLoader`，需要生成新的密钥并重新给脚本签名。
- 最低系统版本：Android 6.0（API 23）、iOS 15.0、macOS 12.0。

完整列表见 [CHANGELOG](../CHANGELOG.md#before-you-move-from-tencentxlua) 和
[MIGRATING.md](MIGRATING.md)。

## 更多文档（英文）

- [教程](../Assets/XLua/Doc/XLua_Tutorial_EN.md)
- [配置](../Assets/XLua/Doc/Configure_EN.md)
- [API 参考](../Assets/XLua/Doc/XLua_API_EN.md)
- [常见问题](../Assets/XLua/Doc/Faq_EN.md)
- [热修复](../Assets/XLua/Doc/Hotfix_EN.md)
- [示例](EXAMPLES.md)
