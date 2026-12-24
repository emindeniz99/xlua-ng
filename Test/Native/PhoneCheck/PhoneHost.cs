// Runs the phone test app on the stubs: its Start coroutine frame by frame with
// OnGUI in between, as Unity does.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class PhoneHost
{
    public static int Main()
    {
        // Decimal commas and the dotless i, as on a phone set to Turkish.
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture
            = new System.Globalization.CultureInfo("tr-TR");
        Directory.CreateDirectory(Application.persistentDataPath);
        PhoneTest.Seconds = 0.4f;
        var app = new GameObject("PhoneTest").AddComponent<PhoneTest>();
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
        var draw = typeof(PhoneTest).GetMethod("OnGUI", any);
        var frames = (IEnumerator)typeof(PhoneTest).GetMethod("Start", any).Invoke(app, null);
        while (frames.MoveNext())
        {
            draw.Invoke(app, null);
            Time.Next();
        }
        GUILayout.Drawn.Clear();
        GUILayout.Pressed = true;
        draw.Invoke(app, null);
        Console.WriteLine("SCREEN " + GUILayout.Drawn[0].Replace('\n', '|'));
        Console.WriteLine("FIRST ROW " + GUILayout.Drawn[3]);
        bool same = GUIUtility.systemCopyBuffer == File.ReadAllText(Path.Combine(Application.persistentDataPath, "xlua-phone-result.txt")).TrimEnd('\n');
        Console.WriteLine("COPY " + (same ? "equals the file" : "DIFFERS from the file"));
        return 0;
    }
}
