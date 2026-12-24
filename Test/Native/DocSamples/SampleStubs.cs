// The types of UnityEngine that only the package's samples name (Assets/XLua/Examples), most of them in
// XLuaConfig.cs, for Test/Native/doc_samples.py. The rest is in UnityStubs.cs. This is no engine.
using System;

namespace UnityEngine
{
    public class Renderer : Component { }
    public class SkinnedMeshRenderer : Renderer { }
    public class AnimationClip : Object { }
    public class AnimationCurve { }
    public struct Keyframe { }

    public struct Mathf
    {
        public static float Sin(float f) { return (float)Math.Sin(f); }
    }
}
