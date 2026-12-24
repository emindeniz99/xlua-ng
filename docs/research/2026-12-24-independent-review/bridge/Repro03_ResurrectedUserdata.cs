// Repro03: a C# object's userdata that a Lua __gc handler brings back refers to another
// C# object once its pool slot is used again. Plain Lua 5.4/5.5 script, no debug library.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro03.exe $HERE/Repro03_ResurrectedUserdata.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro03.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro03_ResurrectedUserdata.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
//
// Expected: 'saved' stays an invalid object (or stays alice); bob.balance stays 5.
// Observed (Mono 6.8 and .NET 10, emitted and reflection wrappers):
//   saved after gc:   <invalid c# object>
//   saved now reads:  bob 5
//   same userdata as bob?  false
//   bob.balance = 999999
using System;
using XLua;

public class Account
{
    public string owner;
    public int balance;
    public Account(string owner, int balance) { this.owner = owner; this.balance = balance; }
}

public static class Repro03
{
    public static void Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            local Account = CS.Account
            do
                local acct = Account('alice', 100)
                -- a Lua object with a finalizer that still uses the C# object it wraps
                local wrapper = setmetatable({ acct = acct }, { __gc = function(w) saved = w.acct end })
            end
            collectgarbage() collectgarbage()
            print('saved after gc:', saved)
            local bob = Account('bob', 5)   -- takes the pool slot that alice's userdata gave up
            print('saved now reads:', pcall(function() return saved.owner, saved.balance end))
            print('same userdata as bob?', rawequal(saved, bob))
            saved.balance = 999999
            print('bob.balance =', bob.balance)
        ");
        env.Dispose();
    }
}
