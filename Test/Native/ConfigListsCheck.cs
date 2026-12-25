// The Editor's check for upstream's configuration lists (Assets/XLua/Src/Editor/SourceGenChecks.cs) outside Unity, for
// config_lists_check.py: what it says after a domain reload and before a build. Unity is the few declarations below.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    public class Object { }
    public static class Application { public static string dataPath { get { return Path.GetFullPath("Assets"); } } }

    public static class Debug
    {
        public static void Log(object message) { Console.WriteLine("LOG: " + message); }
        public static void LogWarning(object message) { Console.WriteLine("WARNING: " + message); }
        public static void LogError(object message) { Console.WriteLine("ERROR: " + message); }
    }
}

namespace UnityEditor
{
    public enum BuildTargetGroup { Standalone }
    public enum ScriptingImplementation { Mono2x, IL2CPP }

    [AttributeUsage(AttributeTargets.Method)] public class InitializeOnLoadMethodAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public class MenuItem : Attribute { public MenuItem(string name, bool validate, int priority) { } }

    public static class EditorApplication
    {
        public static bool isCompiling { get { return false; } }
        public static Action delayCall;
    }

    public static class PlayerSettings
    {
        public static class Android { public static AndroidArchitecture targetArchitectures = AndroidArchitecture.ARM64; }
        public static ScriptingImplementation Backend;
        public static string GetScriptingDefineSymbols(Build.NamedBuildTarget target) { return ""; }
        public static string GetScriptingDefineSymbolsForGroup(BuildTargetGroup group) { return ""; }
        public static ScriptingImplementation GetScriptingBackend(Build.NamedBuildTarget target) { return Backend; }
    }

    public static class BuildPipeline { public static BuildTargetGroup GetBuildTargetGroup(BuildTarget target) { return BuildTargetGroup.Standalone; } }
    public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget = BuildTarget.StandaloneLinux64; }
    public enum BuildTarget { StandaloneOSX = 2, StandaloneWindows = 5, iOS = 9, Android = 13, StandaloneWindows64 = 19, WebGL = 20, WSAPlayer = 21, StandaloneLinux64 = 24 }
    [Flags] public enum AndroidArchitecture : uint { None = 0, ARMv7 = 1, ARM64 = 2, X86 = 4, X86_64 = 8 }

    // The plugins of the project, from its file plugins.txt: "path|targets, or Any|CPU".
    public class PluginImporter
    {
        string targets, cpu;
        public string assetPath;
        public bool isNativePlugin { get { return !assetPath.EndsWith(".Managed.dll"); } }
        public bool GetCompatibleWithAnyPlatform() { return targets.StartsWith("Any"); }
        public bool GetExcludeFromAnyPlatform(BuildTarget target) { return targets.Contains("-" + target); }
        public bool GetCompatibleWithPlatform(BuildTarget target) { return targets.Split(',').Contains(target.ToString()); }
        public string GetPlatformData(BuildTarget target, string key) { return key == "CPU" ? cpu : ""; }
        public static PluginImporter[] GetAllImporters()
        {
            if (!File.Exists("plugins.txt")) return new[] { new PluginImporter { assetPath = "Assets/Plugins/x86_64/libxlua.so", targets = "StandaloneLinux64", cpu = "x86_64" } };
            return File.ReadAllLines("plugins.txt").Select(l => l.Split('|')).Select(p => new PluginImporter { assetPath = p[0], targets = p[1], cpu = p[2] }).ToArray();
        }
    }

    public static class SessionState
    {
        static readonly Dictionary<string, string> values = new Dictionary<string, string>();
        public static string GetString(string key, string other) { return values.ContainsKey(key) ? values[key] : other; }
        public static void SetString(string key, string value) { values[key] = value; }
    }

    public static class TypeCache
    {
        public static IEnumerable<Type> GetTypesWithAttribute(Type attribute)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "Game").SelectMany(a => a.GetTypes()).Where(t => t.IsDefined(attribute, false));
        }
    }

    public static class AssetDatabase
    {
        public static bool Generator = true;
        public static void Refresh() { }
        public static string[] FindAssets(string filter) { return Generator && filter.StartsWith("XLua.SourceGenerator") ? new[] { "guid" } : new string[0]; }
        public static string GUIDToAssetPath(string guid) { return guid; }
        public static UnityEngine.Object LoadMainAssetAtPath(string path) { return new UnityEngine.Object(); }
        // Unity's own type for a file that it has no importer for; this project has one for .lua in Imported/.
        public static Type GetMainAssetTypeAtPath(string path) { return path.Contains("Imported/") ? typeof(UnityEngine.Object) : typeof(DefaultAsset); }
        public static string[] GetLabels(UnityEngine.Object asset) { return new[] { "RoslynAnalyzer" }; }
    }

    public class DefaultAsset : UnityEngine.Object { }
}

namespace UnityEditor.PackageManager
{
    public class PackageInfo
    {
        public string resolvedPath, assetPath;
        public static PackageInfo FindForAssembly(Assembly assembly) { return null; }
        public static PackageInfo FindForAssetPath(string path) { return path.StartsWith("Packages/com.x/") ? new PackageInfo { assetPath = "Packages/com.x", resolvedPath = "Library/PackageCache/com.x@1" } : null; }
    }
}

namespace UnityEditor.Compilation
{
    public class Assembly
    {
        public string name;
        public string[] sourceFiles;
        public Assembly[] assemblyReferences;
        public AssemblyFlags flags;
    }

    public enum AssemblyFlags { None, EditorAssembly }
    public enum AssembliesType { Editor, Player }

    public static class CompilationPipeline
    {
        public static Assembly[] GetAssemblies(AssembliesType type) { return new Assembly[0]; }
        public static string GetAssemblyNameFromScriptPath(string path) { return null; }
        public static Assembly[] GetAssemblies() { return new Assembly[0]; }
        public static string GetAssemblyDefinitionFilePathFromAssemblyName(string name) { return null; }
    }
}

namespace UnityEditor.Build
{
    public struct NamedBuildTarget { public static NamedBuildTarget FromBuildTargetGroup(BuildTargetGroup group) { return new NamedBuildTarget(); } }
    public class BuildFailedException : Exception { public BuildFailedException(string message) : base(message) { } }

    public interface IPreprocessBuildWithReport
    {
        int callbackOrder { get; }
        void OnPreprocessBuild(Reporting.BuildReport report);
    }
}

namespace UnityEditor.Build.Reporting
{
    public struct BuildSummary { public BuildTargetGroup platformGroup { get; set; } }
    public class BuildReport { public BuildSummary summary { get { return new BuildSummary(); } } }
}

namespace UnityEditor.UnityLinker
{
    public class UnityLinkerBuildPipelineData { }
    public interface IUnityLinkerProcessor { string GenerateAdditionalLinkXmlFile(Build.Reporting.BuildReport report, UnityLinkerBuildPipelineData data); }
}

static class ConfigListsCheck
{
    // Game.dll, then what to do: "reload", "il2cpp", "mono" or "validate" (the menu item), and "nogenerator", "target=Android" and "armv7". "remembered": as if the game had no list
    // at an earlier reload; "twice": two reloads, and whether the game is remembered after them.
    static void Main(string[] args)
    {
        string game = Assembly.LoadFrom(args[0]).ManifestModule.ModuleVersionId.ToString();
        if (args.Contains("remembered")) UnityEditor.SessionState.SetString(XLua.SourceGenChecks.WithoutLists, "x," + game);
        UnityEditor.AssetDatabase.Generator = !args.Contains("nogenerator");
        var checks = typeof(XLua.SourceGenChecks);
        if (args.Contains("validate"))
        {
            foreach (var target in args.Where(a => a.StartsWith("target=")))
                UnityEditor.EditorUserBuildSettings.activeBuildTarget = (UnityEditor.BuildTarget)Enum.Parse(typeof(UnityEditor.BuildTarget), target.Substring(7));
            if (args.Contains("armv7")) UnityEditor.PlayerSettings.Android.targetArchitectures |= UnityEditor.AndroidArchitecture.ARMv7;
            CSObjectWrapEditor.SetupValidator.ValidateFromMenu();
        }
        else if (args.Contains("mergexml"))
        {
            // A type that a fragment keeps in part and in every game, and a later one whole where it is used.
            Console.WriteLine("LINKXML: " + XLua.SourceGenChecks.MergeLinkXml(new[]
            {
                "<linker><assembly fullname=\"a\"><type fullname=\"T\"><method name=\"M\"/></type><type fullname=\"W\" preserve=\"all\"/></assembly></linker>",
                "<linker><assembly fullname=\"a\"><type fullname=\"T\" preserve=\"all\" required=\"0\"/><type fullname=\"U\" preserve=\"all\" required=\"0\"/><type fullname=\"W\" preserve=\"all\" required=\"0\"/></assembly></linker>",
            }).Replace("\r", "").Replace("\n", ""));
        }
        else if (args.Contains("linkxml"))
        {
            Console.WriteLine("LINKXML: " + XLua.SourceGenChecks.MergedLinkXml().Replace("\r", "").Replace("\n", ""));
        }
        else if (args.Contains("reload"))
        {
            foreach (var method in checks.GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.IsDefined(typeof(UnityEditor.InitializeOnLoadMethodAttribute), false)))
                method.Invoke(null, null);
            UnityEditor.EditorApplication.delayCall();
            if (args.Contains("twice"))
            {
                UnityEditor.EditorApplication.delayCall();
                Console.WriteLine("REMEMBERED: " + UnityEditor.SessionState.GetString(XLua.SourceGenChecks.WithoutLists, "").Split(',').Contains(game));
            }
        }
        else
        {
            UnityEditor.PlayerSettings.Backend = args.Contains("il2cpp") ? UnityEditor.ScriptingImplementation.IL2CPP : UnityEditor.ScriptingImplementation.Mono2x;
            var step = (UnityEditor.Build.IPreprocessBuildWithReport)Activator.CreateInstance(checks.Assembly.GetType("XLua.SourceGenBuildCheck"));
            try
            {
                step.OnPreprocessBuild(new UnityEditor.Build.Reporting.BuildReport());
            }
            catch (UnityEditor.Build.BuildFailedException e)
            {
                Console.WriteLine("BUILD FAILED: " + e.Message);
            }
        }
        Console.WriteLine("DONE");
    }
}
