// Runs the samples that Test/Native/doc_samples.py extracted from the guides. The plan file has one line per
// sample, fields separated by tabs:
//   cs   <label> <type> <method,method...> [file]   one instance of the type, its methods in order, each with the
//                                                   text of the file if there is one
//   lua  <label> <file> <setup> <after>      compiled; with a setup file ("-" is none) also run, between setup
//                                            and after
// Output of each sample stands between "@@begin <label>" and "@@end <label> ok" (or "@@end <label> <error>").
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using XLua;

public static class DocSamplesRunner
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void RunCSharp(string type, string[] methods, object[] arguments)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Type t = Assembly.GetExecutingAssembly().GetType(type, true);
        object instance = t.IsAbstract ? null : Activator.CreateInstance(t);
        foreach (string name in methods)
        {
            object result = t.GetMethod(name, all).Invoke(instance, arguments);
            if (result != null) Console.WriteLine("=> " + result);
            var routine = result as System.Collections.IEnumerator;
            while (routine != null && routine.MoveNext()) { }
            var task = result as System.Threading.Tasks.Task;
            if (task != null) task.Wait(10000);
        }
    }

    static void RunLua(string file, string setup, string after)
    {
        using (var env = new LuaEnv())
        {
            string name = "@" + Path.GetFileNameWithoutExtension(file);
            byte[] code = File.ReadAllBytes(file);
            // Compiled on its own first: the sample must be a whole chunk, not a fragment.
            LuaFunction chunk = env.LoadString<LuaFunction>(code, name);
            if (setup != "-")
            {
                env.DoString(File.ReadAllText(setup), "setup");
                chunk.Call();
                env.DoString(File.ReadAllText(after), "after");
            }
            chunk.Dispose();
        }
    }

    public static int Main(string[] args)
    {
        int failed = 0;
        foreach (string line in File.ReadAllLines(args[0]))
        {
            string[] f = line.Split('\t');
            Console.WriteLine("@@begin " + f[1]);
            string end = "ok";
            try
            {
                if (f[0] == "cs") RunCSharp(f[2], f[3].Split(','), f.Length > 4 ? new object[] { File.ReadAllText(f[4]) } : null);
                else RunLua(f[2], f[3], f[4]);
            }
            catch (Exception e)
            {
                Exception inner = e;
                while ((inner is TargetInvocationException || inner is AggregateException) && inner.InnerException != null)
                {
                    inner = inner.InnerException;
                }
                Console.WriteLine(inner);
                end = "failed";
                failed++;
            }
            Console.WriteLine("@@end " + f[1] + " " + end);
        }
        return failed == 0 ? 0 : 1;
    }
}
