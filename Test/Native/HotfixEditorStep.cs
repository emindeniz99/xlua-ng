// The Editor's hotfix step of a player build (Assets/XLua/Src/Editor/Hotfix.cs) outside Unity, for hotfix_check.py: which
// injector it finds, and that it runs it on the player's assemblies. Unity is the few calls below; the process is started by a
// copy of mono named as the editor, with Data/MonoBleedingEdge next to it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    public class Object { }

    public static class Application
    {
        public static bool isPlaying { get { return false; } }
        public static string dataPath { get { return Path.GetFullPath("Assets"); } }
    }

    public static class Debug
    {
        public static void Log(object message) { Console.WriteLine("LOG: " + message); }
        public static void LogWarning(object message) { Console.WriteLine("WARNING: " + message); }
        public static void LogError(object message) { Console.WriteLine("ERROR: " + message); }
    }
}

namespace UnityEditor
{
    public static class EditorApplication { public static bool isCompiling { get { return false; } } }

    [AttributeUsage(AttributeTargets.Method)]
    public class MenuItem : Attribute { public MenuItem(string name, bool validate, int priority) { } }

    public class DefaultAsset : UnityEngine.Object { }

    public static class AssetDatabase
    {
        public static void Refresh() { }
        // As for a package: a path that is no file on disk.
        public static string[] FindAssets(string filter) { return filter.StartsWith("Hotfix ") ? new[] { "Packages/com.xlua-ng.xlua/Editor/Hotfix.cs" } : new string[0]; }
        public static string GUIDToAssetPath(string guid) { return guid; }
        public static UnityEngine.Object LoadMainAssetAtPath(string path) { return null; }
        public static Type GetMainAssetTypeAtPath(string path) { return null; }
        public static string[] GetLabels(UnityEngine.Object asset) { return new string[0]; }
    }
}

namespace UnityEditor.PackageManager
{
    public class PackageInfo
    {
        public string resolvedPath, assetPath = "Packages/com.xlua-ng.xlua";
        public static PackageInfo FindForAssembly(Assembly assembly) { return new PackageInfo { resolvedPath = Environment.GetEnvironmentVariable("XLUA_TEST_PACKAGE") }; }
        public static PackageInfo FindForAssetPath(string path) { return FindForAssembly(null); }
    }
}

namespace UnityEditor.Compilation
{
    public class Assembly
    {
        public string name;
        public string[] sourceFiles;
        public Assembly[] assemblyReferences;
    }

    public static class CompilationPipeline
    {
        public static Assembly[] GetAssemblies() { return new Assembly[0]; }
        public static string GetAssemblyDefinitionFilePathFromAssemblyName(string name) { return null; }
    }
}

namespace UnityEditor.Callbacks { }

namespace UnityEditor.Build
{
    public interface IPostBuildPlayerScriptDLLs { void OnPostBuildPlayerScriptDLLs(Reporting.BuildReport report); }
}

namespace UnityEditor.Build.Reporting
{
    public struct BuildFile { public string path { get; set; } }

    public class BuildReport
    {
        public string Folder;
        public BuildFile[] GetFiles() { return Directory.GetFiles(Folder).Select(f => new BuildFile { path = f }).ToArray(); }
    }
}

namespace XLua
{
    // TargetPluginCheck.cs looks at Unity's plugins.
    static class TargetPluginCheck { public static List<string> Problems() { return new List<string>(); } }

    // SourceGenChecks.cs looks at Unity's compilation; Validate Setup asks it, the hotfix step does not.
    static class SourceGenChecks { public static Dictionary<Assembly, bool> AssembliesWithoutBindings() { return null; } }
}

static class HotfixEditorStep
{
    // The game's assembly, and the folder with the player's assemblies.
    static void Main(string[] args)
    {
        Assembly.LoadFrom(args[0]);
        Console.WriteLine("TOOLS: " + CSObjectWrapEditor.SetupValidator.FindHotfixTools());
        var step = (UnityEditor.Build.IPostBuildPlayerScriptDLLs)Activator.CreateInstance(
            typeof(HotfixEditorStep).Assembly.GetType("XLua.MyCustomBuildProcessor"));
        step.OnPostBuildPlayerScriptDLLs(new UnityEditor.Build.Reporting.BuildReport { Folder = args[1] });
    }
}
