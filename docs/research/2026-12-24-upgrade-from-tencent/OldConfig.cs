// Assets/Scripts/Editor/XLuaConfig.cs of an old project: configuration lists, as Tencent's ExampleConfig shows them.
using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEngine; using XLua;
public static class OldConfig
{
    [LuaCallCSharp] public static List<Type> LuaCallCSharp = new List<Type>() {
        typeof(System.Object), typeof(UnityEngine.Object), typeof(Vector2), typeof(Vector3), typeof(Vector4), typeof(Quaternion), typeof(Color),
        typeof(Ray), typeof(Bounds), typeof(Ray2D), typeof(Time), typeof(GameObject), typeof(Component), typeof(Behaviour), typeof(Transform),
        typeof(Resources), typeof(TextAsset), typeof(MonoBehaviour), typeof(ParticleSystem), typeof(Light), typeof(WaitForSeconds),
        typeof(List<int>), typeof(Action<string>), typeof(UnityEngine.Debug) };
    // the game's own types, computed
    [LuaCallCSharp] public static IEnumerable<Type> GameTypes { get {
        return from t in typeof(OldGame.Hero).Assembly.GetTypes() where t.Namespace == "OldGame" && t.IsPublic && !typeof(Delegate).IsAssignableFrom(t) && !t.IsInterface select t; } }
    [CSharpCallLua] public static List<Type> CSharpCallLua = new List<Type>() {
        typeof(Action), typeof(Func<double, double, double>), typeof(Action<string>), typeof(Action<int>), typeof(Action<float>), typeof(Action<double>), typeof(UnityEngine.Events.UnityAction),
        typeof(System.Collections.IEnumerator), typeof(OldGame.IPanel), typeof(OldGame.OnDamage) };
    [GCOptimize] static List<Type> GCOptimize { get { return new List<Type>() { typeof(OldGame.Cell) }; } }
    [Hotfix] public static List<Type> HotfixTypes { get { return new List<Type>() { typeof(OldGame.Shop) }; } }
    [BlackList] public static List<List<string>> BlackList = new List<List<string>>() {
        new List<string>(){"UnityEngine.MonoBehaviour", "runInEditMode"}, new List<string>(){"OldGame.Hero", "EditorOnly"} };
}
