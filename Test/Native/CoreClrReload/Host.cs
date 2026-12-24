// The host of Test/Native/coreclr_reload.py: what a CoreCLR editor does on a
// code reload, on plain .NET. It loads XLua.Mini.dll and the payload into a
// collectible AssemblyLoadContext, runs the payload, unloads the context and
// checks that the garbage collector could free it. The native library stays
// loaded across the reloads, as a Unity native plugin does.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

sealed class ReloadContext : AssemblyLoadContext
{
    readonly string folder;
    readonly string plugin;

    public ReloadContext(string folder, string plugin, bool collectible) : base("xlua-reload", collectible)
    {
        this.folder = folder;
        this.plugin = plugin;
    }

    protected override Assembly Load(AssemblyName name)
    {
        string path = Path.Combine(folder, name.Name + ".dll");
        if (!File.Exists(path)) return null;
        // From bytes, as an editor loads script assemblies: Assembly.Location is empty.
        using (var stream = new MemoryStream(File.ReadAllBytes(path)))
        {
            return LoadFromStream(stream);
        }
    }

    protected override IntPtr LoadUnmanagedDll(string name)
    {
        return name == "xlua" ? NativeLibrary.Load(plugin) : IntPtr.Zero;
    }
}

static class Host
{
    static int failures;
    static Type lingering;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference RunOnce(string folder, string plugin, string mode, int round, bool collectible)
    {
        var context = new ReloadContext(folder, plugin, collectible);
        Assembly payload = context.LoadFromAssemblyName(new AssemblyName("CoreClrReloadPayload"));
        var run = payload.GetType("Payload").GetMethod("Run");
        if (mode == "linger")
        {
            // The old code is still in memory when the new code runs: its unload has
            // begun, and something (here the host) keeps it until later.
            lingering = payload.GetType("ReloadThrower");
            mode = "bridge";
        }
        string result = (string)run.Invoke(null, new object[] { mode, round });
        Console.WriteLine("round " + round + " " + mode + ": " + result);
        if (!result.StartsWith("ok")) failures++;
        if (!collectible) return null;
        if (lingering != null && round == 1) return new WeakReference(context);  // loaded, and not even unloading
        context.Unload();
        return new WeakReference(context);
    }

    static int Main(string[] args)
    {
        string folder = args[0], plugin = args[1], mode = args[2];
        int rounds = int.Parse(args[3]);
        // "keep": a context that cannot unload, the control for a failure that is not about unloading.
        bool collectible = !(args.Length > 4 && args[4] == "keep");
        // Keep the native library loaded for the whole process.
        NativeLibrary.Load(plugin);
        for (int round = 1; round <= rounds; round++)
        {
            WeakReference weak = RunOnce(folder, plugin, mode, round, collectible);
            if (weak == null) continue;
            if (mode == "linger")
            {
                if (round < rounds) continue;
                lingering = null;
            }
            // The watchdog thread of LuaScript ends a second after its last state.
            for (int i = 0; i < 60 && weak.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                if (weak.IsAlive) System.Threading.Thread.Sleep(50);
            }
            if (weak.IsAlive)
            {
                failures++;
                Console.WriteLine("XLUA_CORECLR_RELOAD_LEAK round " + round + " " + mode + ": the context was not collected");
            }
            else
            {
                Console.WriteLine("XLUA_CORECLR_RELOAD_COLLECTED round " + round + " " + mode);
            }
        }
        Console.WriteLine(failures == 0 ? "XLUA_CORECLR_RELOAD_PASS " + mode : "XLUA_CORECLR_RELOAD_FAIL " + mode);
        return failures == 0 ? 0 : 1;
    }
}
