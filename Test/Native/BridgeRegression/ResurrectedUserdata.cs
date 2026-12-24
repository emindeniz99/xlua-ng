// A userdata that a Lua __gc handler brings back in the cycle that collected
// it. xLua's own __gc had already given the userdata's slot in the object pool
// back, and the userdata kept the slot's number: the next C# object pushed
// took the slot, and the script read and wrote that unrelated object through
// the old userdata. Now the userdata is marked as collected, and every use
// of it is an error.
using XLua;

namespace BridgeRegression
{
    public class Account
    {
        public string owner;
        public int balance;
        public Account(string owner, int balance) { this.owner = owner; this.balance = balance; }
        public int Balance() { return balance; }
    }

    public static class ResurrectedUserdata
    {
        public static void Run()
        {
            var env = new LuaEnv();
            var r = env.DoString(@"
                local Account = CS.BridgeRegression.Account
                do
                    local acct = Account('alice', 100)
                    -- A Lua object whose finalizer still uses the C# object it wraps.
                    local wrapper = setmetatable({ acct = acct }, { __gc = function(w) saved = w.acct end })
                end
                collectgarbage() collectgarbage()
                local bob = Account('bob', 5)  -- used to take the slot that alice's userdata gave up
                local read_ok, read = pcall(function() return saved.owner end)
                local call_ok, call = pcall(function() return saved:Balance() end)
                local write_ok, write = pcall(function() saved.balance = 999999 end)
                return type(saved), rawequal(saved, bob), read_ok, tostring(read), call_ok, tostring(call),
                    write_ok, tostring(write), bob.owner, bob.balance, tostring(saved)");
            Expect.Equal("the __gc handler kept the userdata", r[0], "userdata");
            Expect.Equal("it is not the new object's userdata", r[1], false);
            Expect.Equal("reading a field of the collected object fails", r[2], false);
            Expect.True("the read's error says the object was collected", ((string)r[3]).Contains("collected"), (string)r[3]);
            Expect.Equal("calling a method of the collected object fails", r[4], false);
            Expect.True("the call's error says the object was collected", ((string)r[5]).Contains("collected"), (string)r[5]);
            Expect.Equal("writing a field of the collected object fails", r[6], false);
            Expect.True("the write's error says the object was collected", ((string)r[7]).Contains("collected"), (string)r[7]);
            Expect.Equal("the new object's owner", r[8], "bob");
            Expect.Equal("the new object's balance", System.Convert.ToInt32(r[9]), 5);
            Expect.True("tostring names it", ((string)r[10]).Contains("collected") || ((string)r[10]).Contains("invalid"), (string)r[10]);
            env.Dispose();
        }
    }
}
