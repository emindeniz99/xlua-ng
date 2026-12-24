// Plays the samples of the package (Assets/XLua/Examples and Tutorial) on the stubs, as their scenes would: the
// objects a scene has, then Awake, Start, some frames of Update and OnDestroy. The hotfix samples (08 and 14) need
// an injected assembly, so they are only compiled, with doc_samples.py --unity-engine; 13 is an Editor script.
// doc_samples.py checks what the others print.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using XLuaTest;

public static class PackageSamples
{
    static void Call(MonoBehaviour behaviour, string message)
    {
        MethodInfo method = behaviour.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null) return;
        var routine = method.Invoke(behaviour, null) as IEnumerator;
        if (routine != null) behaviour.StartCoroutine(routine);
    }

    static void Play(MonoBehaviour behaviour, float seconds = 0.1f, Action during = null)
    {
        Call(behaviour, "Awake");
        Call(behaviour, "Start");
        for (int i = 0; i < seconds / Time.deltaTime; i++)
        {
            if (i == 1 && during != null) during();
            Call(behaviour, "Update");
            MonoBehaviour.Advance();
        }
        Call(behaviour, "OnDestroy");
        MonoBehaviour.StopAll();
    }

    static void Play<T>() where T : MonoBehaviour { Play(new GameObject("sample").AddComponent<T>()); }

    public static void Helloworld() { Play<XLuaTest.Helloworld>(); }
    public static void InvokeLua() { Play<XLuaTest.InvokeLua>(); }
    public static void NoGc() { Play<XLuaTest.NoGc>(); }
    public static void GenericMethod() { Play<GenericMethodExample>(); }
    public static void SignatureLoader() { Play<SignatureLoaderTest>(); }
    public static void RawObject() { Play<RawObjectTest>(); }
    public static void ReImplementInLua() { Play<XLuaTest.ReImplementInLua>(); }
    public static void LuaLoaders() { Play<LuaLoadersExample>(); }
    public static void CSharpCallLua() { Play<Tutorial.CSCallLua>(); }
    public static void LuaCallCSharp() { Play<LuaCallCs>(); }
    public static void ByString() { Play<Tutorial.ByString>(); }
    public static void ByFile() { Play<Tutorial.ByFile>(); }
    public static void Loader() { Play<Tutorial.CustomLoader>(); }
    public static void Coroutine() { Play(new GameObject("sample").AddComponent<CoroutineTest>(), 6); }

    static LuaBehaviour WithScript(GameObject go, string script, Injection injection)
    {
        var behaviour = go.AddComponent<LuaBehaviour>();
        behaviour.luaScript = Resources.Load<TextAsset>(script);
        behaviour.injections = new[] { injection };
        return behaviour;
    }

    public static void U3DScripting()
    {
        var light = new GameObject("light");
        light.AddComponent<Light>();
        LuaBehaviour behaviour = WithScript(new GameObject("cube"), "LuaTestScript.lua", new Injection { name = "lightObject", value = light });
        Play(behaviour);
        Console.WriteLine("turned " + (behaviour.transform.eulerAngles.y > 0) + ", red " + (light.GetComponent<Light>().color.r >= 0.5f));
    }

    public static void UIEvent()
    {
        var input = new GameObject("InputField");
        input.AddComponent<InputField>().text = "typed";
        var button = new GameObject("Button");
        button.AddComponent<Button>();
        Play(WithScript(button, "ButtonInteraction.lua", new Injection { name = "input", value = input }), 0.1f,
            () => button.GetComponent<Button>().onClick.Invoke());
    }

    static Prefab Box(params string[] children)
    {
        return new Prefab { make = () =>
        {
            var box = new GameObject("box");
            foreach (string child in children)
            {
                var part = new GameObject(child);
                part.AddComponent<Text>();
                part.AddComponent<Button>();
                part.transform.SetParent(box.transform);
            }
            return box;
        } };
    }

    public static void Async()
    {
        Resources.prefabs["AlertBox"] = Box("title", "message", "alertBtn");
        Resources.prefabs["ConfirmBox"] = Box("confirmTitle", "conmessage", "confirmBtn", "cancelBtn");
        Transform canvas = new GameObject("Canvas").transform;
        var buy = new GameObject("Button");
        buy.AddComponent<Button>();
        Func<string, string, Button> find = (box, name) => canvas.Find(box).Find(name).GetComponent<Button>();
        Play(new GameObject("sample").AddComponent<AsyncTest>(), 0.1f, () =>
        {
            buy.GetComponent<Button>().onClick.Invoke();
            Console.WriteLine(canvas.Find("AlertBox").Find("message").GetComponent<Text>().text);
            find("AlertBox", "alertBtn").onClick.Invoke();
            Console.WriteLine(canvas.Find("ConfirmBox").Find("conmessage").GetComponent<Text>().text);
            find("ConfirmBox", "confirmBtn").onClick.Invoke();
            Console.WriteLine(canvas.Find("AlertBox").Find("message").GetComponent<Text>().text);
            find("AlertBox", "alertBtn").onClick.Invoke();
        });
    }
}
