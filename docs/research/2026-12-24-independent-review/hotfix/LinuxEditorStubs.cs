// Minimal stand-ins for the Unity and xLua names that Assets/XLua/Src/Editor/Hotfix.cs uses, so that
// its Unity part can be compiled without an editor. Used by linux_editor_mono_path.sh only.
using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public static class Debug { public static void Log(object o) { } public static void LogError(object o) { } public static void LogWarning(object o) { } }
    public static class Application { public static bool isPlaying; public static string dataPath; }
}
namespace UnityEditor
{
    public class MenuItem : Attribute { public MenuItem(string a, bool b, int c) { } }
    public static class EditorApplication { public static bool isCompiling; }
    public static class AssetDatabase { public static void Refresh() { } }
    namespace Callbacks { public class PostProcessSceneAttribute : Attribute { } }
    namespace Build
    {
        public interface IPostBuildPlayerScriptDLLs { int callbackOrder { get; } void OnPostBuildPlayerScriptDLLs(Reporting.BuildReport report); }
        namespace Reporting { public struct BuildFile { public string path; } public class BuildReport { public BuildFile[] GetFiles() { return null; } } }
    }
}
namespace XLua
{
    public class LuaEnv { }
    public static class Utils { public static List<Type> GetAllTypes() { return null; } }
}
namespace CSObjectWrapEditor
{
    public static class GeneratorConfig { public static string common_path; }
    public static class SetupValidator
    {
        public static IEnumerable<string> CheckHotfixTools(string dir, string source, out bool unusable) { unusable = false; return new string[0]; }
        public static string FindHotfixSource() { return null; }
    }
}
