// An interface bridge (a Lua table as a C# interface) for IDisposable and for
// interfaces that inherit it. The emitted class derives from LuaBase, which
// has its own non-virtual Dispose(); the emitted Dispose lacked NewSlot, so
// CoreCLR took it for an override of that method and refused the type
// (TypeLoadException). Mono accepted it.
using System;
using System.Collections.Generic;
using XLua;

[assembly: CSharpCallLua(typeof(IDisposable), typeof(IEnumerator<int>))]

namespace BridgeRegression
{
    public static class DisposableInterfaceBridge
    {
        public static void Run()
        {
            var env = new LuaEnv();
            env.DoString(@"
                disposed = 0
                d = { Dispose = function() disposed = disposed + 1 end }
                local i = 0
                e = { MoveNext = function(self) i = i + 1 self.Current = i return i <= 3 end, Current = 0,
                      Dispose = function() disposed = disposed + 10 end, Reset = function() end }");
            using (env.Global.Get<IDisposable>("d")) { }
            Expect.Equal("IDisposable.Dispose reaches the Lua function", env.Global.Get<int>("disposed"), 1);
            int sum = 0;
            using (var it = env.Global.Get<IEnumerator<int>>("e"))
            {
                while (it.MoveNext()) sum += it.Current;
            }
            Expect.Equal("IEnumerator<int> over a Lua table", sum, 6);
            Expect.Equal("its Dispose reaches the Lua function", env.Global.Get<int>("disposed"), 11);
            env.DoString("d = nil e = nil");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            env.Tick();
            env.Dispose();
        }
    }
}
