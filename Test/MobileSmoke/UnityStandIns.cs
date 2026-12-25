// The parts of Unity's API that SmokeBuild.cs uses, for test_smoke_build.py: settings that only remember.
// The program starts in Main with the names of SmokeBuild's methods, and keeps its settings between them.
using System;
using System.Collections.Generic;

namespace UnityEngine {
 public static class Application { public static string dataPath; public static string unityVersion="stand-in"; }
 public static class Debug { public static void Log(object text) { Console.WriteLine(text); } }
 public class GameObject { public GameObject(string name) {} public T AddComponent<T>() where T : new() { return new T(); } }
}
namespace UnityEditor {
 public enum BuildTarget { iOS, Android, WebGL, StandaloneOSX }
 public enum BuildTargetGroup { Any }
 public enum BuildOptions { None, Development }
 public enum ScriptingImplementation { Mono2x, IL2CPP }
 public enum ManagedStrippingLevel { Minimal, High }
 public enum AndroidArchitecture { ARM64 }
 public enum AndroidSdkVersions { AndroidApiLevel25, AndroidApiLevel26 }
 public enum WebGLCompressionFormat { Disabled }
 public enum Il2CppCompilerConfiguration { Release }
 public enum iOSSdkVersion { DeviceSDK, SimulatorSDK }
 public enum AppleMobileArchitectureSimulator { ARM64 }
 public class BuildPlayerOptions { public string[] scenes; public BuildTarget target; public string locationPathName; public BuildOptions options; }
 public static class AssetDatabase { public static void SaveAssets() {} }
 public static class EditorUserBuildSettings { public static BuildTarget activeBuildTarget; public static bool buildAppBundle,development; }
 public static class BuildPipeline {
  public static BuildTargetGroup GetBuildTargetGroup(BuildTarget target) { return BuildTargetGroup.Any; }
  // What the player's scripts would be compiled with.
  public static Build.Reporting.BuildReport BuildPlayer(BuildPlayerOptions options) {
   Console.WriteLine("PLAYER ["+PlayerSettings.defines+"]");
   return new Build.Reporting.BuildReport();
  }
 }
 public static class PlayerSettings {
  public static string defines;
  public static string companyName,productName;
  public static bool allowUnsafeCode,gcIncremental,stripEngineCode;
  public static class iOS { public static string targetOSVersionString; public static iOSSdkVersion sdkVersion; public static AppleMobileArchitectureSimulator simulatorSdkArchitecture; }
  public static class Android { public static AndroidArchitecture targetArchitectures; public static AndroidSdkVersions minSdkVersion; public static bool splitApplicationBinary; }
  public static class WebGL { public static WebGLCompressionFormat compressionFormat; public static int maximumMemorySize; }
  public static void SetScriptingDefineSymbols(Build.NamedBuildTarget t,string value) { defines=value; }
  public static string GetScriptingDefineSymbols(Build.NamedBuildTarget t) { return defines; }
  public static void SetApplicationIdentifier(Build.NamedBuildTarget t,string id) {}
  public static void SetScriptingBackend(Build.NamedBuildTarget t,ScriptingImplementation backend) {}
  public static void SetManagedStrippingLevel(Build.NamedBuildTarget t,ManagedStrippingLevel level) {}
  public static ManagedStrippingLevel GetManagedStrippingLevel(Build.NamedBuildTarget t) { return ManagedStrippingLevel.Minimal; }
  public static void SetIl2CppCodeGeneration(Build.NamedBuildTarget t,Build.Il2CppCodeGeneration g) {}
  public static Build.Il2CppCodeGeneration GetIl2CppCodeGeneration(Build.NamedBuildTarget t) { return Build.Il2CppCodeGeneration.OptimizeSpeed; }
  public static void SetIl2CppCompilerConfiguration(Build.NamedBuildTarget t,Il2CppCompilerConfiguration c) {}
  public static Il2CppCompilerConfiguration GetIl2CppCompilerConfiguration(Build.NamedBuildTarget t) { return Il2CppCompilerConfiguration.Release; }
  public static void SetAdditionalIl2CppArgs(string args) {}
  public static string GetAdditionalIl2CppArgs() { return ""; }
 }
}
namespace UnityEditor.Build {
 public enum Il2CppCodeGeneration { OptimizeSpeed }
 public struct NamedBuildTarget { public static NamedBuildTarget FromBuildTargetGroup(BuildTargetGroup group) { return new NamedBuildTarget(); } }
}
namespace UnityEditor.Build.Reporting {
 public enum BuildResult { Succeeded }
 public class BuildSummary { public BuildResult result; }
 public class BuildReport { public BuildSummary summary=new BuildSummary(); }
}
namespace UnityEditor.SceneManagement {
 public enum NewSceneSetup { EmptyScene }
 public enum NewSceneMode { Single }
 public static class EditorSceneManager {
  public static object NewScene(NewSceneSetup setup,NewSceneMode mode) { return null; }
  public static void SaveScene(object scene,string path) {}
 }
}
public class XluaSmoke { public static string Run() { return ""; } }
static class Program {
 static void Main(string[] args) {
  UnityEngine.Application.dataPath=args[0];
  UnityEditor.PlayerSettings.defines=args[1];
  for(int i=2;i<args.Length;i++) typeof(SmokeBuild).GetMethod(args[i]).Invoke(null,null);
 }
}
