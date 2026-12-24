// The part of UnityEngine that Test/MobileSmoke/Phone/PhoneTest.cs uses besides
// Test/Native/DocSamples/UnityStubs.cs, for Test/Native/phone_check.py. The
// labels that OnGUI draws go to Drawn. This is no engine.
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float yMax { get { return y + height; } }
    }

    namespace Scripting { public static class GarbageCollector { public static bool isIncremental { get { return false; } } } }

    public enum CameraClearFlags { SolidColor = 2 }
    public class Camera : Behaviour
    {
        public CameraClearFlags clearFlags { get; set; }
        public Color backgroundColor { get; set; }
    }

    public static class SleepTimeout { public const int NeverSleep = -1; }
    public static class Screen
    {
        public static int sleepTimeout { get; set; }
        public static int width { get { return 1170; } }
        public static int height { get { return 2532; } }
        public static Rect safeArea { get { return new Rect(0, 102, 1170, 2289); } }
    }

    public enum BatteryStatus { Unknown }
    public static class SystemInfo
    {
        public static string deviceModel { get { return "Stub1,1"; } }
        public static string operatingSystem { get { return System.Environment.OSVersion.ToString(); } }
        public static float batteryLevel { get { return 0.5f; } }
        public static BatteryStatus batteryStatus { get { return BatteryStatus.Unknown; } }
    }

    public static class Mathf
    {
        public static int Max(int a, int b) { return System.Math.Max(a, b); }
        public static int Min(int a, int b) { return System.Math.Min(a, b); }
        public static int RoundToInt(float f) { return (int)System.Math.Round(f); }
    }

    public enum FontStyle { Normal, Bold }
    public enum TextAnchor { UpperLeft, UpperCenter }
    public class GUIStyleState { public Color textColor { get; set; } }
    public class GUIStyle
    {
        public GUIStyle() { normal = new GUIStyleState(); }
        public GUIStyle(GUIStyle other) : this() { fontSize = other.fontSize; wordWrap = other.wordWrap; }
        public GUIStyleState normal { get; set; }
        public int fontSize { get; set; }
        public bool wordWrap { get; set; }
        public FontStyle fontStyle { get; set; }
        public TextAnchor alignment { get; set; }
    }
    public class GUISkin
    {
        public GUIStyle label { get { return new GUIStyle(); } }
        public GUIStyle button { get { return new GUIStyle(); } }
    }
    public static class GUI { public static GUISkin skin { get { return new GUISkin(); } } }
    public class GUILayoutOption { }
    public static class GUIUtility { public static string systemCopyBuffer { get; set; } }

    public static class GUILayout
    {
        public static readonly List<string> Drawn = new List<string>();
        public static bool Pressed;
        public static void BeginArea(Rect rect) { }
        public static void EndArea() { }
        public static void Label(string text, GUIStyle style, params GUILayoutOption[] options) { Drawn.Add(text); }
        public static bool Button(string text, GUIStyle style, params GUILayoutOption[] options) { Drawn.Add(text); return Pressed; }
        public static GUILayoutOption Height(float height) { return new GUILayoutOption(); }
        public static Vector2 BeginScrollView(Vector2 position, params GUILayoutOption[] options) { return position; }
        public static void EndScrollView() { }
    }

    public enum EventType { MouseDown, MouseDrag = 3 }
    public class Event
    {
        public static Event current { get { return new Event(); } }
        public EventType type { get { return EventType.MouseDown; } }
        public Vector2 delta { get { return new Vector2(); } }
    }
}
