// Run by Test/Native/unity_path_check.py: xLua compiled as Unity compiles it, without XLUA_GENERAL.
using System;
using System.Collections.Generic;
using UnityEngine;
using XLua;

namespace UnityPath
{
    [LuaCallCSharp]
    public class Thing : MonoBehaviour
    {
        public int Number = 3;
        public event Action Changed;
        public void Change() { if (Changed != null) Changed(); }
        public int Add(int a, int b) { return a + b; }
        public string Pick(int a) { return "int"; }
        public string Pick(string a) { return "string"; }
        public Type Kind() { return typeof(List<int>); }
    }

    // No configuration: reached through reflection, or the Editor's emitted wrapper.
    public class Plain
    {
        public string Name = "plain";
        public Vector3 Double(Vector3 v) { return v + v; }
    }

    [CSharpCallLua]
    public delegate int Sum(int a, int b);

    [CSharpCallLua]
    public interface ICounter
    {
        int Count { get; set; }
        int Step(int by);
    }

    public static class Program
    {
        const string Script = @"
            local Thing, Plain = CS.UnityPath.Thing, CS.UnityPath.Plain
            -- A Type object from Lua and from C# has the members of System.Type.
            local thing = CS.UnityEngine.GameObject('thing'):AddComponent(typeof(Thing))
            for _, t in ipairs({typeof(Thing), thing:GetType()}) do
                assert(t.Name == 'Thing' and t.FullName == 'UnityPath.Thing' and t.IsClass)
                assert(t:GetMethod('Add').Name == 'Add' and t:GetField('Number').Name == 'Number')
                assert(t:GetDeclaredField('Number').Name == 'Number')
                assert(t.BaseType == typeof(CS.UnityEngine.MonoBehaviour))
                assert(t.Assembly:GetType('UnityPath.Plain') == typeof(Plain))
                assert(tostring(t):find('UnityPath.Thing', 1, true))
            end
            assert(typeof(Thing) == thing:GetType() and typeof(Thing) ~= typeof(Plain))
            assert(thing:Kind().IsGenericType and thing:Kind():GetGenericArguments()[0].Name == 'Int32')
            assert(typeof(Thing):GetType():IsSubclassOf(typeof(CS.System.Type)))
            assert(typeof(CS.System.Int32).Name == 'Int32' and typeof(CS.UnityEngine.Vector3).IsValueType)

            assert(thing.Number == 3 and thing:Add(2, 3) == 5 and thing:Pick(1) == 'int' and thing:Pick('a') == 'string')
            local calls = 0
            local function changed() calls = calls + 1 end
            thing:Changed('+', changed) thing:Change() thing:Changed('-', changed) thing:Change()
            assert(calls == 1)
            local plain = Plain()
            assert(plain.Name == 'plain' and plain:Double(CS.UnityEngine.Vector3(1, 2, 3)).z == 6)
            assert(plain:GetType().Name == 'Plain')
            assert(CS.System.Int64.MaxValue == math.maxinteger)

            function add(a, b) return a + b end
            counter = {Count = 1, Step = function(self, by) self.Count = self.Count + by return self.Count end}
            print('from Lua')";

        static void Use(LuaEnv env)
        {
            env.DoString(Script, "@unity_path");
            Check(env.Global.Get<Sum>("add")(2, 3) == 5, "a delegate");
            ICounter counter = env.Global.Get<ICounter>("counter");
            Check(counter.Step(4) == 5 && counter.Count == 5, "an interface");
            Check(env.DoString("return typeof(CS.UnityPath.Plain)")[0] is Type, "a Type back in C#");
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("wrong result: " + what);
        }

        public static int Main()
        {
            Console.WriteLine("runtime " + Environment.Version + ", a Type object is a " + typeof(Type).GetType()
                + ", System.MonoType " + (Type.GetType("System.MonoType") != null ? "exists" : "does not exist"));
            GameObject.Find("");   // loads UnityEngine, which is always loaded in Unity: xLua searches loaded assemblies
#if UNITY_EDITOR
            // What the engine does when play mode starts.
            foreach (var assembly in new[] { typeof(LuaEnv).Assembly, typeof(Program).Assembly })
                foreach (var type in assembly.GetTypes())
                    foreach (var method in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                        if (method.IsDefined(typeof(RuntimeInitializeOnLoadMethodAttribute), false)) method.Invoke(null, null);
#endif
            for (int i = 0; i < 2; i++)   // the second LuaEnv starts with the first one's caches
            {
                var env = new LuaEnv();
                Use(env);
                env.Tick();
                env.Dispose();
            }
            Console.WriteLine("XLUA_UNITY_PATH_OK");
            return 0;
        }
    }
}
