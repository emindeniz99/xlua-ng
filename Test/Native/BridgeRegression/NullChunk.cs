// LuaEnv.DoString and LoadString with a null chunk: an ArgumentNullException,
// and no value left on the Lua stack. The error handler used to be pushed
// before the null check failed; about a hundred caught failures later the
// stack overran and the process ended with a damaged heap.
using System;
using XLua;

namespace BridgeRegression
{
    public static class NullChunk
    {
        public static void Run()
        {
            var env = new LuaEnv();
            int top = XLua.LuaDLL.Lua.lua_gettop(env.L);
            int thrown = 0;
            for (int i = 0; i < 300; i++)
            {
                try { env.DoString((byte[])null, "missing"); } catch (ArgumentNullException) { thrown++; }
                try { env.DoString((string)null, "missing"); } catch (ArgumentNullException) { thrown++; }
                try { env.LoadString((string)null, "missing"); } catch (ArgumentNullException) { thrown++; }
            }
            Expect.Equal("ArgumentNullException each time", thrown, 900);
            Expect.Equal("the Lua stack after 900 null chunks", XLua.LuaDLL.Lua.lua_gettop(env.L), top);
            Expect.Equal("the LuaEnv still works", Convert.ToInt32(env.DoString("return 40 + 2")[0]), 42);
            env.Dispose();
        }
    }
}
