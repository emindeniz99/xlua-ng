// The part of UnityEngine that xLua's runtime, the tutorial and the samples in the guides use, so that
// Test/Native/doc_samples.py can compile and run them without Unity. Signatures follow Unity 2021.3
// (doc_samples.py --unity-engine compiles the same samples against real UnityEngine assemblies). A member
// does only what a sample needs: this is no engine.
using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public string name { get; set; }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !ReferenceEquals(a, b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public override string ToString() { return name + " (" + GetType() + ")"; }
        public static void Destroy(Object obj) { }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() { return gameObject.GetComponent<T>(); }
        public Component GetComponent(Type type) { return gameObject.GetComponent(type); }
        public Component GetComponent(string type) { return gameObject.GetComponent(type); }
    }

    public class Transform : Component
    {
        public Vector3 position { get; set; }
    }

    public class Behaviour : Component
    {
    }

    public class Animator : Behaviour
    {
    }

    public class ParticleSystem : Component
    {
    }

    public class Coroutine
    {
    }

    public class WaitForSeconds
    {
        public WaitForSeconds(float seconds) { }
    }

    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); }
    }

    public sealed class GameObject : Object
    {
        static readonly Dictionary<string, GameObject> all = new Dictionary<string, GameObject>();
        readonly List<Component> components = new List<Component>();

        public GameObject() : this("New Game Object") { }

        public GameObject(string name)
        {
            this.name = name;
            all[name] = this;
            AddComponent(typeof(Transform));
        }

        public Transform transform { get { return (Transform)components[0]; } }

        public Component AddComponent(Type componentType)
        {
            var component = (Component)Activator.CreateInstance(componentType);
            component.name = name;
            component.gameObject = this;
            components.Add(component);
            return component;
        }

        public T AddComponent<T>() where T : Component { return (T)AddComponent(typeof(T)); }
        public T GetComponent<T>() { return (T)(object)GetComponent(typeof(T)); }
        public Component GetComponent(Type type) { return components.Find(c => type.IsInstanceOfType(c)); }
        public Component GetComponent(string type) { return components.Find(c => c.GetType().Name == type); }
        public static GameObject Find(string name)
        {
            GameObject found;
            return all.TryGetValue(name, out found) ? found : null;
        }
    }

    public class TextAsset : Object
    {
        public byte[] bytes { get { return new byte[0]; } }
        public string text { get { return ""; } }
    }

    public class AssetBundle : Object
    {
        public T LoadAsset<T>(string name) where T : Object { return null; }
    }

    public static class Resources
    {
        public static Object Load(string path) { return null; }
        public static void UnloadAsset(Object asset) { }
        public static T Load<T>(string path) where T : Object { return null; }
    }

    public static class Debug
    {
        public static bool isDebugBuild { get { return true; } }
        public static void Log(object message) { Console.WriteLine(message ?? "Null"); }
        public static void LogWarning(object message) { Console.WriteLine("warning: " + message); }
        public static void LogError(object message) { Console.WriteLine("error: " + message); }
        public static void LogException(Exception exception) { Console.WriteLine("exception: " + exception); }
    }

    public static class Time
    {
        public static float deltaTime { get { return 0.02f; } }
        public static float time { get { return 0f; } }
        public static float timeScale { get; set; }
    }

    public enum RuntimePlatform
    {
        OSXPlayer = 1,
        LinuxPlayer = 13,
    }

    public static class Application
    {
        public static string dataPath { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string streamingAssetsPath { get { return dataPath + "/StreamingAssets"; } }
        public static string persistentDataPath { get { return dataPath + "/persistent"; } }
        public static RuntimePlatform platform { get { return RuntimePlatform.LinuxPlayer; } }
        public static bool isEditor { get { return false; } }
        public static string unityVersion { get { return "2021.3.0f1"; } }
        public static int targetFrameRate { get; set; }
        public static void Quit() { }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static float Distance(Vector3 a, Vector3 b)
        {
            Vector3 d = a - b;
            return (float)Math.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
        }

        public override string ToString() { return "(" + x + ", " + y + ", " + z + ")"; }
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) : this(r, g, b, 1) { }
        public static Color white { get { return new Color(1, 1, 1); } }
        public static Color black { get { return new Color(0, 0, 0); } }
        public static bool operator ==(Color a, Color b) { return a.Equals(b); }
        public static bool operator !=(Color a, Color b) { return !a.Equals(b); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public struct Ray
    {
        public Vector3 origin { get; set; }
        public Vector3 direction { get; set; }
        public Ray(Vector3 origin, Vector3 direction) : this() { this.origin = origin; this.direction = direction; }
    }

    public struct Ray2D
    {
        public Vector2 origin { get; set; }
        public Vector2 direction { get; set; }
        public Ray2D(Vector2 origin, Vector2 direction) : this() { this.origin = origin; this.direction = direction; }
    }

    public struct Bounds
    {
        public Vector3 center { get; set; }
        public Vector3 extents { get; set; }
        public Bounds(Vector3 center, Vector3 size) : this() { this.center = center; }
    }

    public class Light : Behaviour
    {
        public float shadowAngle { get; set; }
    }
}

namespace UnityEngine.Scripting
{
    [AttributeUsage(AttributeTargets.All)]
    public class PreserveAttribute : Attribute
    {
    }
}

namespace UnityEngine.Networking
{
    public class DownloadHandler
    {
        public byte[] data { get { return null; } }
    }

    public class UnityWebRequest : IDisposable
    {
        public enum Result { InProgress, Success }
        public Result result { get { return Result.InProgress; } }
        public string error { get { return "no network"; } }
        public string url { get; set; }
        public long responseCode { get { return 0; } }
        public DownloadHandler downloadHandler { get { return new DownloadHandler(); } }
        public object SendWebRequest() { return null; }
        public static UnityWebRequest Get(string uri) { return new UnityWebRequest { url = uri }; }
        public void Dispose() { }
    }
}

// Packages from here on (com.unity.ugui): not in Unity's own UnityEngine assemblies.
namespace UnityEngine.UI
{
    public class Button : Behaviour
    {
        public class ButtonClickedEvent
        {
            Action listeners;
            public void AddListener(Action call) { listeners += call; }
            public void RemoveAllListeners() { listeners = null; }
            public void Invoke() { if (listeners != null) listeners(); }
        }

        readonly ButtonClickedEvent clicked = new ButtonClickedEvent();
        public ButtonClickedEvent onClick { get { return clicked; } }
    }
}

// com.unity.addressables, which the loader guide uses.
namespace UnityEngine.ResourceManagement.ResourceLocations
{
    public interface IResourceLocation
    {
        string PrimaryKey { get; }
    }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public struct AsyncOperationHandle<TObject>
    {
        public TObject Result { get { return default(TObject); } }
        public TObject WaitForCompletion() { return Result; }
    }
}

namespace UnityEngine.AddressableAssets
{
    using ResourceManagement.AsyncOperations;
    using ResourceManagement.ResourceLocations;

    public static class Addressables
    {
        public static AsyncOperationHandle<IList<IResourceLocation>> LoadResourceLocationsAsync(object key, Type type = null)
        {
            return default(AsyncOperationHandle<IList<IResourceLocation>>);
        }

        public static AsyncOperationHandle<TObject> LoadAssetAsync<TObject>(IResourceLocation location)
        {
            return default(AsyncOperationHandle<TObject>);
        }

        public static void Release<TObject>(AsyncOperationHandle<TObject> handle) { }
    }
}

#if UNITY_EDITOR
// What Src/Binding.cs asks the Editor. Only here: with the attribute the source generator leaves the
// registration to the engine, and only UnityPath.cs starts a play session as the engine does.
namespace UnityEngine
{
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }

    [AttributeUsage(AttributeTargets.Method)]
    public class RuntimeInitializeOnLoadMethodAttribute : Scripting.PreserveAttribute
    {
        public RuntimeInitializeLoadType loadType { get; private set; }
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { this.loadType = loadType; }
    }
}

namespace UnityEditor
{
    public enum BuildTargetGroup { Unknown, Standalone }
    public enum ScriptingImplementation { Mono2x, IL2CPP }

    public static class EditorUserBuildSettings
    {
        public static BuildTargetGroup selectedBuildTargetGroup { get { return BuildTargetGroup.Standalone; } }
    }

    public static class PlayerSettings
    {
        public static ScriptingImplementation GetScriptingBackend(Build.NamedBuildTarget target) { return ScriptingImplementation.IL2CPP; }
    }
}

namespace UnityEditor.Build
{
    public struct NamedBuildTarget
    {
        public static NamedBuildTarget FromBuildTargetGroup(BuildTargetGroup group) { return default(NamedBuildTarget); }
    }
}
#endif
