// The phone test app (Test/MobileSmoke/PHONE.md): runs every PhoneCheck, the
// bench and two small games by itself, shows PASS or FAIL per check in large type, and writes the
// same lines to xlua-phone-result.txt and to the log. SmokeBuild.cs puts it into
// the scene when prepare.py --phone made the project; phone.py reads the file.
//
// Each check is written as RUNNING before it starts. When one ends the process,
// the next start of the app counts it as failed, leaves it out and runs the
// rest; the start after that runs all of them again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class PhoneTest : MonoBehaviour
{
    const string FileName = "xlua-phone-result.txt";

    sealed class Row { public string Text; public Color Color; }

    static readonly Color Green = new Color(0.45f, 0.95f, 0.45f), Red = new Color(1f, 0.4f, 0.35f),
        Yellow = new Color(1f, 0.85f, 0.3f), White = Color.white;

    readonly List<Row> rows = new List<Row>();
    readonly List<string> lines = new List<string>();
    string title = "xLua: running...";
    Color titleColor = Color.white;
    string build = "no build id";
    string stripping = "unknown";
    string collector = "unknown";   // "on" or "off": the incremental collector, as phone.py built it
    bool done;
    Vector2 scroll;
    GUIStyle big, small, button;

    static string ResultPath { get { return Path.Combine(Application.persistentDataPath, FileName); } }

    IEnumerator Start()
    {
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Application.targetFrameRate = 60;
        var view = gameObject.AddComponent<Camera>();   // clears the screen
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = Color.black;

        // "<build id>\n<stripping level>\n<incremental collector on or off>", written by phone.py before the build.
        var asset = Resources.Load<TextAsset>("xlua-phone-build");
        if (asset != null)
        {
            var parts = asset.text.Split('\n');
            build = parts[0].Trim();
            if (parts.Length > 1) stripping = parts[1].Trim();
            if (parts.Length > 2) collector = parts[2].Trim();
        }
        string crashed = PreviousCrash();
        try { File.Delete(ResultPath); } catch (Exception) { }
        Line("XLUA_PHONE_BUILD " + build);
        Line("XLUA_PHONE_DEVICE " + Device());
        // Makes the file of each start another one, also when both fail at once with the same words: phone.py waits for a new file.
        Line("XLUA_PHONE_START " + DateTime.UtcNow.Ticks);

        var checks = PhoneChecks.All();
        checks.Add(new PhoneCheck("Vector maths", PhoneMaths.Run));
        checks.Add(new PhoneCheck("The collector this app is for", Collector));
        int passed = 0, failed = 0, notRun = 0;
        for (int i = 0; i < checks.Count; i++)
        {
            if (checks[i].Name == crashed)
            {
                failed++;
                Show("FAIL " + crashed + ": the app ended during this check the last time (start it again to retry)", Red);
                continue;
            }
            title = "Running " + (i + 1) + " of " + checks.Count + "\n" + checks[i].Name;
            Line("RUNNING " + checks[i].Name);
            yield return null;
            yield return null;   // the title is on the screen before the check starts
            try
            {
                string detail = checks[i].Run();
                passed++;
                Show("PASS " + checks[i].Name + (detail == null ? "" : " (" + detail + ")"), Green);
            }
            catch (PhoneNotRun e)
            {
                notRun++;
                Show("NOT RUN " + checks[i].Name + ": " + OneLine(e.Message), Yellow);
            }
            catch (Exception e)
            {
                failed++;
                Show("FAIL " + checks[i].Name + ": " + OneLine(e.Message), Red);
                Debug.LogException(e);
            }
        }

        string before = PhoneDevice.Thermal();
        PhoneBench bench = null;
        string benchError = null;
        if (crashed == "bench") benchError = "the app ended during it the last time (start it again to retry)";
        else
        {
            Line("RUNNING bench");
            try { bench = new PhoneBench(Resources.Load<TextAsset>("phone-games").text); }
            catch (Exception e) { benchError = e.Message; }
        }
        for (int i = 0; bench != null && benchError == null; i++)
        {
            title = "Measuring " + (i + 1) + " of " + bench.Steps;
            yield return null;
            try { if (!bench.Step()) break; }
            catch (Exception e) { benchError = e.Message; }
        }
        if (benchError == null)
        {
            foreach (var line in bench.Results()) Show("BENCH " + Engine() + ": " + line, White);
            try { Show("MEMORY " + Engine() + ", " + bench.Memory(), White); }
            catch (Exception e) { benchError = "memory: " + e.Message; }
        }
        // Also after an error: what follows is measured without this LuaEnv.
        try { if (bench != null) bench.Dispose(); }
        catch (Exception e) { benchError = benchError ?? "Dispose: " + e.Message; }
        if (benchError != null)
        {
            failed++;
            Show("FAIL bench: " + OneLine(benchError), Red);
        }

        foreach (bool careful in new[] { false, true })
        {
            // As the examples write it for ten seconds, then with little garbage for five.
            string way = careful ? "with care" : "as usual", problem = null;
            PhoneFrames frames = null;
            if (crashed == "frames " + way) problem = "the app ended during it the last time (start it again to retry)";
            else
            {
                Line("RUNNING frames " + way);
                title = "A small game, " + way;
                yield return null;
                try { frames = new PhoneFrames(way, Resources.Load<TextAsset>(careful ? "phone-careful" : "phone-normal").text, !careful); }
                catch (Exception e) { problem = e.Message; }
            }
            float end = Time.realtimeSinceStartup + Seconds * (careful ? 0.5f : 1);
            for (int i = 0; frames != null && problem == null && Time.realtimeSinceStartup < end; i++)
            {
                yield return null;
                // The first frame has the time of loading.
                try { frames.Step(i == 0 ? 0 : Time.unscaledDeltaTime * 1000); }
                catch (Exception e) { problem = e.Message; }
            }
            if (problem == null) Show("FRAMES " + Engine() + ", " + frames.Result(), White);
            try { if (frames != null) frames.Dispose(); }
            catch (Exception e) { problem = problem ?? "Dispose: " + e.Message; }
            if (problem != null)
            {
                failed++;
                Show("FAIL frames " + way + ": " + OneLine(problem), Red);
            }
        }
        Show("Thermal state before " + before + ", after " + PhoneDevice.Thermal() + "; " + PhoneDevice.Power(), White);

        string verdict = (failed > 0 ? "FAIL" : "PASS") + (notRun > 0 ? ", " + notRun + " not run" : "");
        string counts = passed + " passed, " + failed + " failed";
        title = verdict + "\n" + counts + "\n" + Engine() + ", collector " + collector + ", stripping " + stripping + ", " + SystemInfo.deviceModel;
        titleColor = failed > 0 ? Red : notRun > 0 ? Yellow : Green;
        Line("XLUA_PHONE_RESULT " + verdict + ": " + counts + ", " + Engine() + ", collector " + collector + ", stripping " + stripping + ", " + SystemInfo.deviceModel + ", build " + build);
        done = true;
    }

    // How long the game runs as usual; Test/Native/PhoneCheck/PhoneHost.cs shortens it.
    public static float Seconds = 10;

    // "Lua 5.5.1" or "LuaJIT", of "Lua 5.5.1,preset=legacy,...".
    static string Engine()
    {
        string name = NativeInfo().Split(',')[0];
        return name.StartsWith("LuaJIT", StringComparison.Ordinal) ? "LuaJIT" : name;
    }

    static string NativeInfo()
    {
        return System.Runtime.InteropServices.Marshal.PtrToStringAnsi(XLua.LuaDLL.Lua.xlua_build_info());
    }

    // A build that silently has the other collector would make its times say something wrong.
    string Collector()
    {
        string has = UnityEngine.Scripting.GarbageCollector.isIncremental ? "on" : "off";
        if (collector != "unknown" && collector != has) throw new Exception("the incremental collector is " + has + ", and this app is the one with it " + collector);
        return "incremental " + has;
    }

    // The check the last run ended in without a result, or null.
    static string PreviousCrash()
    {
        try
        {
            if (!File.Exists(ResultPath)) return null;
            string running = null;
            foreach (var line in File.ReadAllLines(ResultPath))
            {
                if (line.StartsWith("RUNNING ", StringComparison.Ordinal)) running = line.Substring(8);
                if (line.StartsWith("XLUA_PHONE_RESULT ", StringComparison.Ordinal)) running = null;
            }
            return running;
        }
        catch (Exception) { return null; }
    }

    string Device()
    {
        string pages;
        try { pages = (Environment.SystemPageSize / 1024) + " KB pages"; }
        catch (Exception) { pages = "page size unknown"; }
#if ENABLE_IL2CPP
        const string backend = "IL2CPP";
#else
        const string backend = "Mono";
#endif
        return SystemInfo.deviceModel + " | " + SystemInfo.operatingSystem + " | " + pages + " | Unity " + Application.unityVersion + " "
            + backend + (Debug.isDebugBuild ? " Development" : " release") + " | stripping " + stripping + " | " + NativeInfo();
    }

    static string OneLine(string text)
    {
        text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ');
        return text.Length > 300 ? text.Substring(0, 300) + "..." : text;
    }

    void Show(string text, Color color)
    {
        rows.Add(new Row { Text = text, Color = color });
        Line(text);
    }

    void Line(string text)
    {
        lines.Add(text);
        Debug.Log(text.StartsWith("XLUA_PHONE", StringComparison.Ordinal) ? text : "XLUA_PHONE_LINE " + text);
        try { File.AppendAllText(ResultPath, text + "\n"); }
        catch (Exception e) { Debug.LogError("cannot write " + ResultPath + ": " + e.Message); }
    }

    void OnGUI()
    {
        if (big == null)
        {
            int size = Mathf.Max(18, Mathf.Min(Screen.width, Screen.height) / 24);
            small = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
            big = new GUIStyle(small) { fontSize = size * 2, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
            button = new GUIStyle(GUI.skin.button) { fontSize = size * 3 / 2 };
        }
        // GUI counts from the top, the safe area from the bottom.
        Rect safe = Screen.safeArea;
        GUILayout.BeginArea(new Rect(safe.x + 16, Screen.height - safe.yMax + 16, safe.width - 32, safe.height - 32));
        big.normal.textColor = titleColor;
        GUILayout.Label(title, big);
        if (done && GUILayout.Button("Copy the result", button, GUILayout.Height(button.fontSize * 2)))
            GUIUtility.systemCopyBuffer = string.Join("\n", lines.ToArray());
        if (done) GUILayout.Label("Photograph this screen, or paste the copied text into a message.", small);
        if (Event.current.type == EventType.MouseDrag) scroll.y += Event.current.delta.y;
        scroll = GUILayout.BeginScrollView(scroll);
        // What failed comes first.
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var row in rows)
            {
                if ((row.Color == Red) != (pass == 0)) continue;
                small.normal.textColor = row.Color;
                GUILayout.Label(row.Text, small);
            }
        }
        small.normal.textColor = White;
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}

// What the operating system says about heat and power, which change the bench.
public static class PhoneDevice
{
    static readonly string[] Ios = { "nominal", "fair", "serious", "critical" };
    static readonly string[] Android = { "none", "light", "moderate", "severe", "critical", "emergency", "shutdown" };

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int xluaPhoneThermal();
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int xluaPhoneLowPower();
#endif

    static string Name(string[] names, int value)
    {
        return value >= 0 && value < names.Length ? names[value] : value.ToString();
    }

    public static string Thermal()
    {
#if UNITY_IOS && !UNITY_EDITOR
        return Name(Ios, xluaPhoneThermal());
#elif UNITY_ANDROID && !UNITY_EDITOR
        try { using (var power = PowerManager()) return Name(Android, power.Call<int>("getCurrentThermalStatus")); }
        catch (Exception) { return "unknown (Android 10 and later report it)"; }
#else
        return "unknown";
#endif
    }

    public static string Power()
    {
        string saver = "";
#if UNITY_IOS && !UNITY_EDITOR
        if (xluaPhoneLowPower() != 0) saver = ", LOW POWER MODE ON: the times are too long";
#elif UNITY_ANDROID && !UNITY_EDITOR
        try { using (var power = PowerManager()) if (power.Call<bool>("isPowerSaveMode")) saver = ", BATTERY SAVER ON: the times are too long"; }
        catch (Exception) { }
#endif
        return "battery " + Mathf.RoundToInt(SystemInfo.batteryLevel * 100) + "% " + SystemInfo.batteryStatus + saver;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject PowerManager()
    {
        using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            return activity.Call<AndroidJavaObject>("getSystemService", "power");
    }
#endif
}
