// The soak (Test/Soak) as IL2CPP code: il2cpp_linux.py --main Il2cppLinux/Soak.cs --main ../Soak/Soak.cs
// XLUA_SOAK holds its arguments, by default 300000 frames.
using System;

static class Game
{
    public static void Run()
    {
        string arguments = Environment.GetEnvironmentVariable("XLUA_SOAK") ?? "300000 15000";
        if (Soak.Program.Main(arguments.Split(' ')) != 0) throw new Exception("the soak found something that grows");
    }
}
