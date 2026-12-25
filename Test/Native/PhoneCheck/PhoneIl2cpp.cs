// The parts of the phone test that need no engine, as IL2CPP code on Linux: every
// check, the bench and the small game. With Test/UnityMatrix/il2cpp_linux.py, whose
// output has the lines of the app (Test/README.md, "The phone test, without a phone").
// PHONE_SCRIPTS is Test, the folder.
using System;
using System.IO;

public static class Game
{
    public static void Run()
    {
        int failed = 0;
        var checks = PhoneChecks.All();
        checks.Add(new PhoneCheck("Vector maths", PhoneMaths.Run));
        foreach (var check in checks)
        {
            try
            {
                string detail = check.Run();
                Console.WriteLine("PASS " + check.Name + (detail == null ? "" : " (" + detail + ")"));
            }
            catch (PhoneNotRun e) { Console.WriteLine("NOT RUN " + check.Name + ": " + e.Message); }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine("FAIL " + check.Name + ": " + e);
            }
        }
        string scripts = Environment.GetEnvironmentVariable("PHONE_SCRIPTS");
        using (var bench = new PhoneBench(File.ReadAllText(scripts + "/MobileSmoke/games.lua")))
        {
            while (bench.Step()) { }
            foreach (var line in bench.Results()) Console.WriteLine("BENCH " + line);
            Console.WriteLine("MEMORY " + bench.Memory());
        }
        foreach (string script in new[] { "normal", "careful" })
        {
            using (var frames = new PhoneFrames(script == "normal" ? "as usual" : "with care",
                File.ReadAllText(scripts + "/FrameGarbage/" + script + ".lua"), script == "normal"))
            {
                for (int i = 0; i < 6000; i++) frames.Step(0);
                Console.WriteLine("FRAMES " + frames.Result());
            }
        }
        // The exception gives the program, and so il2cpp_linux.py, another exit code than 0.
        if (failed != 0) throw new Exception("PHONE_IL2CPP_FAIL: " + failed);
        Console.WriteLine("PHONE_IL2CPP_PASS");
    }
}
