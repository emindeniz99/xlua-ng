// The part of UnityEditor that the build step of Assets/XLua/Doc/Bytecode.md uses.
namespace UnityEditor
{
    public static class AssetDatabase
    {
        public static void Refresh() { }
    }
}

namespace UnityEditor.Build
{
    public interface IPreprocessBuildWithReport
    {
        int callbackOrder { get; }
        void OnPreprocessBuild(Reporting.BuildReport report);
    }
}

namespace UnityEditor.Build.Reporting
{
    public class BuildReport { }
}
