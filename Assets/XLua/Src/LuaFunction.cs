/*
 * Tencent is pleased to support the open source community by making xLua available.
 * Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 * Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 * http://opensource.org/licenses/MIT
 * Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

#if USE_UNI_LUA
using LuaAPI = UniLua.Lua;
using RealStatePtr = UniLua.ILuaState;
using LuaCSFunction = UniLua.CSharpFunctionDelegate;
#else
using LuaAPI = XLua.LuaDLL.Bridge;
using RealStatePtr = System.IntPtr;
using LuaCSFunction = XLua.LuaDLL.lua_CSFunction;
#endif

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace XLua
{
    public partial class LuaFunction : LuaBase
    {
        public LuaFunction(int reference, LuaEnv luaenv) : base(reference, luaenv)
        {
        }

        //Action and Func provide convenient allocation-free call APIs. Use a custom delegate for out or ref parameters.
        //This class is partial; add overloads for other Action and Func arities as needed.
        public void Action<T>(T a)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                var translator = luaEnv.translator;
                int errFunc = LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
                int oldTop = errFunc - 1;
                // An argument that cannot be pushed (a disposed LuaTable, a type Lua
                // cannot hold) raises here: take the values below it off the stack.
                try
                {
                    translator.PushByType(L, a);
                }
                catch
                {
                    LuaAPI.lua_settop(L, oldTop);
                    throw;
                }
                EndCall(L, 1, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public TResult Func<T, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TResult>(T a)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                var translator = luaEnv.translator;
                int errFunc = LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
                int oldTop = errFunc - 1;
                try
                {
                    translator.PushByType(L, a);
                }
                catch
                {
                    LuaAPI.lua_settop(L, oldTop);
                    throw;
                }
                return EndCall<TResult>(L, 1, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public void Action<T1, T2>(T1 a1, T2 a2)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                var translator = luaEnv.translator;
                int errFunc = LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
                int oldTop = errFunc - 1;
                try
                {
                    translator.PushByType(L, a1);
                    translator.PushByType(L, a2);
                }
                catch
                {
                    LuaAPI.lua_settop(L, oldTop);
                    throw;
                }
                EndCall(L, 2, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public TResult Func<T1, T2, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TResult>(T1 a1, T2 a2)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                var translator = luaEnv.translator;
                int errFunc = LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
                int oldTop = errFunc - 1;
                try
                {
                    translator.PushByType(L, a1);
                    translator.PushByType(L, a2);
                }
                catch
                {
                    LuaAPI.lua_settop(L, oldTop);
                    throw;
                }
                return EndCall<TResult>(L, 2, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        //deprecated
        public object[] Call(object[] args, Type[] returnTypes)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                int nArgs = 0;
                var L = State;
                var translator = luaEnv.translator;
                if (args != null && args.Length > Utils.UncheckedPushes)
                {
                    Utils.EnsureStack(L, args.Length + 2);
                }

                int errFunc = LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
                int oldTop = errFunc - 1;
                if (args != null)
                {
                    nArgs = args.Length;
                    try
                    {
                        for (int i = 0; i < args.Length; i++)
                        {
                            translator.PushAny(L, args[i]);
                        }
                    }
                    catch
                    {
                        LuaAPI.lua_settop(L, oldTop);
                        throw;
                    }
                }
                int error = LuaAPI.lua_pcall(L, nArgs, -1, errFunc);
                if (error != 0)
                    luaEnv.ThrowExceptionFromError(oldTop);

                if (returnTypes != null)
                    return translator.popValues(L, errFunc, returnTypes);
                else
                    return translator.popValues(L, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        //deprecated: the results come in a new array. A delegate (LuaTable.Get, Cast) or Func has no garbage.
        public object[] Call(params object[] args)
        {
            return Call(args, null);
        }

        // Call with one to four arguments, without the array for them and the boxes
        // of numbers. C# prefers these to params object[], so code gets them when it
        // is compiled again; compiled code goes on calling the methods above. The
        // results are the same new object[], or null for none.
        // A value goes to Lua as it does through object[]: by its type, a reference
        // by the type of the object.
        public object[] Call<T1>(T1 a1)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                RealStatePtr L;
                int errFunc = BeginCall(out L);
                try
                {
                    PushArgument(L, a1);
                }
                catch
                {
                    LuaAPI.lua_settop(L, errFunc - 1);
                    throw;
                }
                return EndCallValues(L, 1, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public object[] Call<T1, T2>(T1 a1, T2 a2)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                RealStatePtr L;
                int errFunc = BeginCall(out L);
                try
                {
                    PushArgument(L, a1);
                    PushArgument(L, a2);
                }
                catch
                {
                    LuaAPI.lua_settop(L, errFunc - 1);
                    throw;
                }
                return EndCallValues(L, 2, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public object[] Call<T1, T2, T3>(T1 a1, T2 a2, T3 a3)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                RealStatePtr L;
                int errFunc = BeginCall(out L);
                try
                {
                    PushArgument(L, a1);
                    PushArgument(L, a2);
                    PushArgument(L, a3);
                }
                catch
                {
                    LuaAPI.lua_settop(L, errFunc - 1);
                    throw;
                }
                return EndCallValues(L, 3, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public object[] Call<T1, T2, T3, T4>(T1 a1, T2 a2, T3 a3, T4 a4)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                RealStatePtr L;
                int errFunc = BeginCall(out L);
                try
                {
                    PushArgument(L, a1);
                    PushArgument(L, a2);
                    PushArgument(L, a3);
                    PushArgument(L, a4);
                }
                catch
                {
                    LuaAPI.lua_settop(L, errFunc - 1);
                    throw;
                }
                return EndCallValues(L, 4, errFunc);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        // An array of references is the list of the arguments, as for params
        // object[] (a string[] converts to object[]); an int[] is one argument. C#
        // chooses these two for every array with one dimension, by its declared type.
        public object[] Call<T>(T[] args)
        {
            object[] list = args as object[];
            return list != null || !Argument<T>.IsValue ? Call(list, null) : Call<Array>(args);
        }

        public object[] Call<T>(T[] args, Type[] returnTypes)
        {
            object[] list = args as object[];
            return list != null || !Argument<T>.IsValue ? Call(list, returnTypes) : Call<Array, Array>(args, returnTypes);
        }

        static class Argument<T>
        {
            internal static readonly bool IsValue = typeof(T).IsValueType;
        }

        void PushArgument<T>(RealStatePtr L, T a)
        {
            if (Argument<T>.IsValue)
            {
                luaEnv.translator.PushByType(L, a);
            }
            else
            {
                luaEnv.translator.PushAny(L, a);
            }
        }

        // What does not depend on the types, so that IL2CPP makes it once.
        int BeginCall(out RealStatePtr L)
        {
            L = State;
            return LuaAPI.pcall_prepare(L, luaEnv.errorFuncRef, luaReference);
        }

        object[] EndCallValues(RealStatePtr L, int nArgs, int errFunc)
        {
            if (LuaAPI.lua_pcall(L, nArgs, -1, errFunc) != 0)
            {
                luaEnv.ThrowExceptionFromError(errFunc - 1);
            }
            return luaEnv.translator.popValues(L, errFunc);
        }

        public T Cast<T>()
        {
            if (!typeof(T).IsSubclassOf(typeof(Delegate)))
            {
                throw new InvalidOperationException(typeof(T).Name + " is not a delegate type");
            }
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                var translator = luaEnv.translator;
                int oldTop = LuaAPI.lua_gettop(L);
                push(L, luaEnv);
                try
                {
                    return (T)translator.GetObject(L, -1, typeof(T));
                }
                finally
                {
                    // Also when the conversion throws, e.g. for a type not in CSharpCallLua.
                    LuaAPI.lua_settop(L, oldTop);
                }
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public void SetEnv(LuaTable env)
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                env.CheckPushable(luaEnv);
                int oldTop = LuaAPI.lua_gettop(L);
                push(L, luaEnv);
                env.push(L, luaEnv);
                LuaAPI.lua_setfenv(L, -2);
                LuaAPI.lua_settop(L, oldTop);
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        public override string ToString()
        {
            return "function :" + luaReference;
        }
    }

}
