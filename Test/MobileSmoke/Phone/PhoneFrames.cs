// The FRAMES lines: the small game of Test/FrameGarbage (60 objects) takes one
// step in each frame of the app, first as xLua's examples write it (normal.lua),
// then so that it leaves little garbage (careful.lua). Only the eight parts that
// need nothing of xLua's own, so that another Lua can run the same.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using XLua;

public sealed class PhoneFrames : IDisposable
{
    public const string Parts = "calls move near events text coroutines timers bullets";

    public readonly string Way;
    readonly LuaEnv env = new LuaEnv();
    TickFunction frame;
    readonly LuaFunction empty;
    readonly List<LuaTable> objects = new List<LuaTable>();
    readonly List<double> steps = new List<double>(4096), frames = new List<double>(4096);
    readonly int collections;
    double garbage;
    int counted;

    // everyObject: C# also calls each of the 60 objects, as a MonoBehaviour for each does.
    public PhoneFrames(string way, string script, bool everyObject)
    {
        Way = way;
        env.Global.Set("world", new World());
        env.Global.Set("runner", new Runner());
        env.DoString(script, way);
        env.Global.Get<Action<string>>("use")(Parts);
        frame = env.Global.Get<TickFunction>("frame");
        if (everyObject)
        {
            empty = env.Global.Get<LuaFunction>("empty");
            using (var all = env.Global.Get<LuaTable>("objects"))
                for (int i = 1; i <= 60; i++) objects.Add(all.Get<int, LuaTable>(i));
        }
        for (int i = 0; i < 60; i++) Play();   // one second, so that what grows once has grown
        GC.Collect();
        collections = GC.CollectionCount(0);
    }

    void Play()
    {
        const float dt = 1 / 60f;
        for (int i = 0; i < objects.Count; i++) empty.Call(objects[i], dt);
        frame(dt);
        env.Tick();
    }

    // One frame of the app; frameMs is how long the one before took, or 0.
    public void Step(double frameMs)
    {
        int before = GC.CollectionCount(0);
        long used = GC.GetTotalMemory(false);
        long start = Stopwatch.GetTimestamp();
        Play();
        steps.Add((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
        long more = GC.GetTotalMemory(false) - used;
        // A collection in between, or a part of one, takes away what the frame added.
        if (more >= 0 && GC.CollectionCount(0) == before)
        {
            garbage += more;
            counted++;
        }
        if (frameMs > 0) frames.Add(frameMs);
    }

    public string Result()
    {
        return string.Format(CultureInfo.InvariantCulture,
            "{0}: garbage {1:F1} KB in a frame; Lua step median {2:F2} ms, longest {3:F2} ms; frame median {4:F1} ms, longest {5:F1} ms; {6} collections in {7} frames",
            Way, counted == 0 ? 0 : garbage / counted / 1024, Median(steps), Longest(steps), Median(frames), Longest(frames),
            GC.CollectionCount(0) - collections, steps.Count);
    }

    static double Median(List<double> values)
    {
        return values.Count == 0 ? 0 : values.OrderBy(x => x).ElementAt(values.Count / 2);
    }

    static double Longest(List<double> values)
    {
        return values.Count == 0 ? 0 : values.Max();
    }

    public void Dispose()
    {
        frame = null;   // LuaEnv.Dispose refuses while C# holds a Lua function as a delegate
        foreach (var o in objects) o.Dispose();
        env.DoString("world, runner = nil");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        env.Dispose();
    }
}
