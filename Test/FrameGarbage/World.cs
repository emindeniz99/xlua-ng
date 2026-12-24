// The C# around the small game of normal.lua and careful.lua: what a script of a Unity game calls. Program.cs measures it on
// a computer, and the phone test (Test/MobileSmoke/Phone/PhoneFrames.cs) on a phone. No UnityEngine here.
using System;
using System.Collections;
using System.Collections.Generic;
using XLua;

[assembly: CSharpCallLua(typeof(Action), typeof(Action<int>), typeof(Action<string>), typeof(IEnumerator))]

// Collections and delegates that Lua uses: float is configured, int is not.
[assembly: LuaCallCSharp(typeof(List<float>), typeof(Dictionary<string, float>), typeof(Action<float>))]

[CSharpCallLua] public delegate void TickFunction(float dt);
[CSharpCallLua] public delegate double CountFunction();
[CSharpCallLua] public delegate void SelfFunction(LuaTable self, float dt);
[CSharpCallLua] public delegate void HitHandler(object sender, HitArgs args);
[CSharpCallLua] public delegate void HurtHandler(Thing who, int amount);
[CSharpCallLua] public delegate bool DamageFunction(Thing target, ref int amount, out float factor);
[CSharpCallLua] public delegate string NameFunction(int i);
[CSharpCallLua] public delegate Vec3 PositionFunction();
[CSharpCallLua] public delegate IEnumerator GeneratorFunction();

[CSharpCallLua]
public interface IAi
{
    float Hp { get; set; }
    string Name { get; }
    float Think(float dt, Vec3 position);
    float ThinkX(float dt, float x);
}

// Vector3, which xLua configures like this
[GCOptimize, LuaCallCSharp]
public struct Vec3
{
    public float X, Y, Z;
    public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
    public float Length { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
    public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
}

// A struct of the game that nobody gave [GCOptimize]
[LuaCallCSharp]
public struct PlainVec
{
    public float X, Y, Z;
    public PlainVec(float x, float y, float z) { X = x; Y = y; Z = z; }
}

// RaycastHit has these fields and properties: nothing public but the properties, and no setter for the collider.
#if HIT_COPIED
[GCOptimize]
#endif
[LuaCallCSharp]
public struct Hit
{
    Vec3 m_Point, m_Normal;
    uint m_FaceID;
    float m_Distance;
    float m_U, m_V;
    int m_Collider;
    public Vec3 Point { get { return m_Point; } set { m_Point = value; } }
    public Vec3 Normal { get { return m_Normal; } set { m_Normal = value; } }
    public float Distance { get { return m_Distance; } set { m_Distance = value; } }
    public int TriangleIndex { get { return (int)m_FaceID; } }
    public int Collider { get { return m_Collider; } }
    public Hit(Vec3 point, Vec3 normal, float distance, int collider)
    {
        m_Point = point; m_Normal = normal; m_Distance = distance; m_Collider = collider; m_FaceID = 0; m_U = m_V = 0;
    }
}

// Transform
[LuaCallCSharp]
public class Thing
{
    public Vec3 Position { get; set; }
    public PlainVec Plain { get; set; }
    public string Name { get { return "enemy"; } }
    public void Translate(float x, float y, float z) { Vec3 p = Position; Position = new Vec3(p.X + x, p.Y + y, p.Z + z); }
    public float X { get { return Position.X; } }
    public void SetPosition(float x, float y, float z) { Position = new Vec3(x, y, z); }
    public void GetPosition(out float x, out float y, out float z) { Vec3 p = Position; x = p.X; y = p.Y; z = p.Z; }
    public float DistanceTo(Thing other) { return (Position - other.Position).Length; }
    // Animator.SetFloat and StringToHash, GameObject.CompareTag
    public void SetFloat(string name, float value) { m_Float = value; }
    public void SetFloat(int id, float value) { m_Float = value; }
    public static int StringToHash(string name) { return name.Length; }
    public bool CompareTag(string tag) { return tag.Length == 5; }
    float m_Float;
}

[LuaCallCSharp]
public class Label
{
    public string Text { get; set; }
}

[LuaCallCSharp]
public class HitArgs : EventArgs
{
    public int Amount { get; set; }
}

[LuaCallCSharp, GCOptimize]
public enum Mood { Calm, Angry }

// WaitForSeconds
[LuaCallCSharp]
public class WaitFor
{
    public readonly float Seconds;
    public WaitFor(float seconds) { Seconds = seconds; }
}

// MonoBehaviour.StartCoroutine and the engine's list behind it
[LuaCallCSharp]
public class Runner
{
    struct Running { public IEnumerator Routine; public float Wake; }
    readonly List<Running> m_Running = new List<Running>();
    float m_Time;

    public void StartCoroutine(IEnumerator routine) { m_Running.Add(new Running { Routine = routine }); }

    [BlackList]
    public void Update(float dt)
    {
        m_Time += dt;
        for (int i = m_Running.Count - 1; i >= 0; i--)
        {
            Running r = m_Running[i];
            if (r.Wake > m_Time) continue;
            if (!r.Routine.MoveNext()) { m_Running.RemoveAt(i); continue; }
            var wait = r.Routine.Current as WaitFor;
            r.Wake = wait == null ? 0 : m_Time + wait.Seconds;
            m_Running[i] = r;
        }
    }
}

[LuaCallCSharp]
public class World
{
    public Thing Player { get; } = new Thing();
    public Label Label { get; } = new Label();
    public event HitHandler Hit;
    public event HurtHandler Hurt, Closed;
    readonly List<Thing> m_Things = new List<Thing>();
    readonly HitArgs m_Args = new HitArgs();

    public Thing Spawn(int i)
    {
        var thing = new Thing { Position = new Vec3(i, i % 7, 0) };
        m_Things.Add(thing);
        return thing;
    }

    public void HitSome(int n)
    {
        for (int i = 0; i < n; i++)
        {
            m_Args.Amount = i;
            if (Hit != null) Hit(m_Things[i], m_Args);
            if (Hurt != null) Hurt(m_Things[i], i);
        }
    }

    public bool Raycast(Vec3 from, Vec3 direction, out Hit hit)
    {
        hit = new Hit(from, direction, 1, 5);
        return true;
    }

    public bool RaycastFrom(Thing from, float x, float y, float z, out float distance) { distance = 1; return true; }
    public Thing Fresh() { return new Thing(); }
    public int Sum(int[] numbers) { return numbers.Length; }
    public void TakeTable(LuaTable table) { }
    public void TakeObject(object o) { }
    public void Each(Action<int> f) { }

    // What a script uses besides: collections, enums, statics, delegates of C#, overloads, params, nullables, generics.
    public List<int> Numbers { get; } = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public List<float> Floats { get; } = new List<float> { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public Dictionary<string, float> Costs { get; } = new Dictionary<string, float> { { "a", 1 }, { "b", 2 } };
    public Action<float> OnFloat { get; set; } = x => { };
    public List<Thing> Things { get { return m_Things; } }
    public Dictionary<string, int> Prices { get; } = new Dictionary<string, int> { { "a", 1 }, { "b", 2 } };
    public int[] Array { get; } = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    public Vec3[] Points { get; } = new Vec3[10];
    public Mood Mood { get; set; }
    public static int Add(int a, int b) { return a + b; }
    public Action<int> OnNumber { get; set; } = x => { };
    public int Pick(int x) { return x; }
    public string Pick(string x) { return x; }
    public int Many(params int[] x) { return x.Length; }
    public int? Maybe(int? x) { return x; }
    public Mood Next(Mood m) { return m == Mood.Calm ? Mood.Angry : Mood.Calm; }
    public object GetComponent(Type type) { return Player; }
    public long Ticks { get { return 5000000000L; } }
    public string Label2(int i) { return i % 2 == 0 ? "even" : "odd"; }
    [BlackList] public Thing At(int i) { return m_Things[i]; }
}
