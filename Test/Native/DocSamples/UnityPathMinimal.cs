// Run by Test/Native/unity_path_check.py: the minimal preset, where Lua reaches only bound types.
using System;
using UnityEngine;
using XLua;

// Assets/XLua/Doc/Faq_EN.md, "What does "T has no generated bindings" mean?"
[assembly: LuaCallCSharp(typeof(object), typeof(Type), typeof(System.Reflection.MemberInfo))]

namespace UnityPath
{
    [LuaCallCSharp]
    public class Bound
    {
        public int Number = 3;
    }

    public static class Program
    {
        public static int Main()
        {
            Console.WriteLine("runtime " + Environment.Version + ", a Type object is a " + typeof(Type).GetType());
            var env = new LuaEnv();
            env.DoString(@"
                local bound = CS.UnityPath.Bound()
                assert(bound.Number == 3 and bound:ToString() == 'UnityPath.Bound')
                for _, t in ipairs({typeof(CS.UnityPath.Bound), bound:GetType()}) do
                    assert(t.Name == 'Bound' and t.FullName == 'UnityPath.Bound' and t.IsClass)
                    assert(t:GetField('Number') ~= nil and t:Equals(typeof(CS.UnityPath.Bound)))
                end
                local ok, message = pcall(function() return CS.UnityEngine.Time.time end)
                assert(not ok and message:find('has no generated bindings', 1, true), message)
                print('from Lua')");
            env.Dispose();
            Console.WriteLine("XLUA_UNITY_PATH_OK");
            return 0;
        }
    }
}
