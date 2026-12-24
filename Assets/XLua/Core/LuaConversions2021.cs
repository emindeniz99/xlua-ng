/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

// The conversions of LuaScript and its host functions for IL2CPP before Unity 2022.1, whose il2cpp cannot translate
// a TypedReference ("Unable to handle instruction refanyval"): the same as Read, HostTypes.Arg and Put and
// DisposeResult elsewhere, with the value in a static field per type and thread in place of the reference.
// XLUA_NO_TYPED_REFERENCE compiles them on any runtime, for Test/Native/run_core.py.
#if (XLUA_LUASCRIPT || XLUA_CORE_ONLY) && (XLUA_NO_TYPED_REFERENCE || (ENABLE_IL2CPP && !UNITY_2022_1_OR_NEWER))
namespace XLua
{
    using System;
    using XLua.LuaDLL;

    // Written and read back at once, with no call into Lua or the host between the two.
    internal static class Converted<T>
    {
        [ThreadStatic]
        internal static T Value;

        internal static T Take()
        {
            T value = Value;
            Value = default(T);  // no string or array stays alive here
            return value;
        }
    }

    public sealed unsafe partial class LuaScript
    {
        internal T Read<T>(ref xlua_value v)
        {
            ReadInto(LuaKind<T>.Code, ref v, typeof(T));
            return Converted<T>.Take();
        }

        void ReadInto(int kind, ref xlua_value v, Type type)
        {
            switch (kind)
            {
                case LuaKinds.Value: Converted<LuaValue>.Value = ResultValue(ref v); return;
                case LuaKinds.Table: Converted<LuaTableRef>.Value = ReadTableResult(ref v); return;
                case LuaKinds.Function: Converted<LuaFunctionRef>.Value = ReadFunctionResult(ref v); return;
                case LuaKinds.Buffer: Converted<LuaBufferRef>.Value = ReadBufferResult(ref v); return;
                case LuaKinds.Coroutine: Converted<LuaCoroutine>.Value = ReadCoroutineResult(ref v); return;
            }
            ReleaseResult(ref v);
            switch (kind)
            {
                case LuaKinds.Long: Converted<long>.Value = ReadLong(ref v); return;
                case LuaKinds.Int: Converted<int>.Value = ReadInt(ref v); return;
                case LuaKinds.Double: Converted<double>.Value = ReadDouble(ref v); return;
                case LuaKinds.Float: Converted<float>.Value = ReadFloat(ref v); return;
                case LuaKinds.Bool: Converted<bool>.Value = ReadBool(ref v); return;
                case LuaKinds.String: Converted<string>.Value = ReadString(ref v); return;
                case LuaKinds.Bytes: Converted<byte[]>.Value = ReadBytes(ref v); return;
                default:
                    throw new NotSupportedException(type + " is not a LuaScript result type (long, int, double, float, bool, string, byte[], LuaValue, LuaTableRef, LuaFunctionRef, LuaBufferRef, LuaCoroutine)");
            }
        }

#if !XLUA_NO_LUASCRIPT_EXTRAS
        static void DisposeRead<T>(T value)
        {
            if (LuaKinds.KeepsHandles(LuaKind<T>.Code) && value != null) ((IDisposable)value).Dispose();
        }

#endif
        internal static partial class HostTypes
        {
            internal static T Arg<T>(ref LuaCall c, int i)
            {
                switch (LuaKind<T>.Code)
                {
                    case LuaKinds.Long: Converted<long>.Value = c.GetLong(i); break;
                    case LuaKinds.Int: Converted<int>.Value = c.GetInt(i); break;
                    case LuaKinds.Double: Converted<double>.Value = c.GetDouble(i); break;
                    case LuaKinds.Float: Converted<float>.Value = c.GetFloat(i); break;
                    case LuaKinds.Bool: Converted<bool>.Value = c.GetBool(i); break;
                    case LuaKinds.String: Converted<string>.Value = c.GetString(i); break;
                    case LuaKinds.Bytes: Converted<byte[]>.Value = c.GetBytes(i); break;
                    case LuaKinds.Value: Converted<LuaValue>.Value = c.Get(i); break;
                    case LuaKinds.Table: Converted<LuaTableRef>.Value = c.GetTable(i); break;
                    case LuaKinds.Function: Converted<LuaFunctionRef>.Value = c.GetFunction(i); break;
                    case LuaKinds.Buffer: Converted<LuaBufferRef>.Value = c.GetBuffer(i); break;
                    default: CheckArg(LuaKind<T>.Code, typeof(T)); break;
                }
                return Converted<T>.Take();
            }

            internal static void Put<T>(ref LuaCall c, T value)
            {
                Converted<T>.Value = value;
                switch (LuaKind<T>.Code)
                {
                    case LuaKinds.Long: c.Return(Converted<long>.Take()); return;
                    case LuaKinds.Int: c.Return((long)Converted<int>.Take()); return;
                    case LuaKinds.Double: c.Return(Converted<double>.Take()); return;
                    case LuaKinds.Float: c.Return((double)Converted<float>.Take()); return;
                    case LuaKinds.Bool: c.Return(Converted<bool>.Take()); return;
                    case LuaKinds.String: c.Return(Converted<string>.Take()); return;
                    case LuaKinds.Bytes:
                        {
                            byte[] b = Converted<byte[]>.Take();
                            if (b == null) c.ReturnNil(); else c.Return(new ReadOnlySpan<byte>(b));
                            return;
                        }
                    case LuaKinds.Value: c.Return(Converted<LuaValue>.Take()); return;
                    case LuaKinds.Table: c.Return(Converted<LuaTableRef>.Take()); return;
                    case LuaKinds.Function: c.Return(Converted<LuaFunctionRef>.Take()); return;
                    case LuaKinds.Buffer: c.Return(Converted<LuaBufferRef>.Take()); return;
                    default: Converted<T>.Take(); CheckResult(LuaKind<T>.Code, typeof(T)); return;
                }
            }
        }
    }
}
#endif
