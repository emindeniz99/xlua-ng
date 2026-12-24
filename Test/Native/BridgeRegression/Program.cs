// Entry point of Test/Native/bridge_regression.py: runs one case, a class of
// this folder with a static Run(), in a process of its own, because several
// of the bugs these cases keep fixed ended the process.
using System;
using System.Reflection;

namespace BridgeRegression
{
    public static class Expect
    {
        public static int Failures;

        public static void Equal(string what, object actual, object expected)
        {
            if (Equals(actual, expected))
            {
                Console.WriteLine("ok   " + what + " = " + (actual ?? "null"));
            }
            else
            {
                Failures++;
                Console.WriteLine("FAIL " + what + " = " + (actual ?? "null") + ", expected " + (expected ?? "null"));
            }
        }

        public static void True(string what, bool condition, string detail = null)
        {
            if (!condition) Failures++;
            Console.WriteLine((condition ? "ok   " : "FAIL ") + what + (detail == null ? "" : ": " + detail));
        }
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            var type = typeof(Program).Assembly.GetType("BridgeRegression." + args[0], true);
            try
            {
                type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            }
            catch (TargetInvocationException e)
            {
                Expect.Failures++;
                Console.WriteLine("FAIL " + args[0] + " threw " + e.InnerException);
            }
            Console.WriteLine(Expect.Failures == 0 ? "XLUA_BRIDGE_CASE_PASS " + args[0] : "XLUA_BRIDGE_CASE_FAIL " + args[0]);
            return Expect.Failures == 0 ? 0 : 1;
        }
    }
}
