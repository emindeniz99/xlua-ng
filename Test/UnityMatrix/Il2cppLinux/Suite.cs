using System.IO;
using UnityEngine;
using XLua;

static class Game
{
#if !XLUA_NO_SIGNATURE_LOADER && !XLUA_PRESET_MINIMAL
    // CaseSignatureLoaderFollowsTheDefine asks for it by name, and no C# of the suite does.
    static readonly System.Type kept = typeof(SignatureLoader);
#endif

    public static void Run()
    {
        // Without the engine nothing is in Resources, so a loader reads the files there.
        string resources = Path.Combine(Application.streamingAssetsPath, "../xLuaTest/CSharpCallLua/Resources");
        LuaEnv.CustomLoader loader = (ref string name) =>
        {
            string file = Path.Combine(resources, name.Replace('.', '/') + ".lua.txt");
            return File.Exists(file) ? File.ReadAllBytes(file) : null;
        };
        foreach (var env in new[] { LuaEnvSingleton.Instance, LuaEnvSingletonForTest.Instance })
        {
            env.AddLoader(loader);
            // The suite's own files, which StreamingAssets has in a player on a phone.
            using (var package = env.Global.Get<LuaTable>("package"))
                package.Set("path", Application.streamingAssetsPath + "/?.lua;" + package.Get<string>("path"));
        }
        LuaEnvSingleton.Instance.DoString("require 'main'");
    }
}
