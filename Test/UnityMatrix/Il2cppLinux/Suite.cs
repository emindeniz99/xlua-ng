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
        string tests = Application.streamingAssetsPath;
        foreach (var env in new[] { LuaEnvSingleton.Instance, LuaEnvSingletonForTest.Instance })
        {
            // Without the engine nothing is in Resources, so a searcher after xLua's own one reads the files there.
            env.DoString("table.insert(package.searchers or package.loaders, 5, function(name)"
                + " local f, message = loadfile('" + tests + "/../xLuaTest/CSharpCallLua/Resources/' .. name:gsub('%.', '/') .. '.lua.txt')"
                + " return f or message end)");
            // The suite's own files, which StreamingAssets has in a player on a phone.
            using (var package = env.Global.Get<LuaTable>("package"))
                package.Set("path", tests + "/?.lua;" + package.Get<string>("path"));
        }
        LuaEnvSingleton.Instance.DoString("require 'main'");
    }
}
