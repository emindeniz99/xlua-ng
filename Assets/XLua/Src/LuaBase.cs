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

namespace XLua
{
    public abstract class LuaBase : IDisposable
    {
        protected bool disposed;
        protected readonly int luaReference;
        protected readonly LuaEnv luaEnv;

        // For XLua.Binding.BindingApi, which generated bridges in other assemblies call.
        internal LuaEnv Env { get { return luaEnv; } }
        internal int LuaReference { get { return luaReference; } }

#if UNITY_EDITOR || XLUA_GENERAL
        protected int _errorFuncRef { get { return luaEnv.errorFuncRef; } }
        protected RealStatePtr _L { get { return State; } }
        protected ObjectTranslator _translator { get { return luaEnv.translator; } }
#endif

        // The state for every use of this object: calls, reads, writes, pushes to
        // Lua, the bridges (CodeEmit's through _L, generated ones through
        // BindingApi.State). After Dispose it throws ObjectDisposedException: the
        // registry reference was released, and the next luaL_ref may have given
        // it to another function or table, which a use would then call or change
        // (docs/research/crash-inventory.md, item 12; owner decision of 2026-10-28).
        // After LuaEnv.Dispose it throws too (LuaEnv.L). One comparison.
        internal RealStatePtr State
        {
            get
            {
                if (disposed)
                {
                    ThrowDisposed();
                }
                return luaEnv.L;
            }
        }

        // Ends a call that pcall_prepare began at errFunc, after nArgs arguments:
        // lua_pcall, the result as conv says (0 none, ScalarRead) and the stack
        // as it was, in one native call.
        internal long EndCall(RealStatePtr L, int nArgs, int errFunc, int conv, out int valid)
        {
            long value;
            if (LuaAPI.xlua_pcall_value(L, nArgs, errFunc, conv, out value, out valid) != 0)
                luaEnv.ThrowExceptionFromError(errFunc - 1);
            return value;
        }

        // The whole call in one native call: for a function whose arguments and
        // result are numbers or booleans (LuaDLLBridge.cs xlua_call_values).
        internal long CallValues(RealStatePtr L, int convs, long a, long b, long c, out int valid)
        {
            long value;
            if (LuaAPI.xlua_call_values(L, luaEnv.errorFuncRef, luaReference, convs, a, b, c, out value, out valid) != 0)
                luaEnv.ThrowExceptionFromError(LuaAPI.lua_gettop(L) - 2);
            return value;
        }

        internal void EndCall(RealStatePtr L, int nArgs, int errFunc)
        {
            int valid;
            EndCall(L, nArgs, errFunc, 0, out valid);
        }

        // A number or a boolean comes with that native call, a result of another
        // type through ObjectTranslator.Get.
        internal TResult EndCall<TResult>(RealStatePtr L, int nArgs, int errFunc)
        {
            var scalar = LuaTable.ValueOf<TResult>.Scalar;
            if (scalar != null)
            {
                int valid;
                long value = EndCall(L, nArgs, errFunc, scalar.conv, out valid);
                return scalar.Read(value, valid);
            }
            if (LuaAPI.lua_pcall(L, nArgs, 1, errFunc) != 0)
                luaEnv.ThrowExceptionFromError(errFunc - 1);
            try
            {
                TResult ret;
                luaEnv.translator.Get(L, -1, out ret);
                return ret;
            }
            finally
            {
                LuaAPI.lua_settop(L, errFunc - 1);
            }
        }

        // Out of line, so that State stays small enough to inline.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void ThrowDisposed()
        {
            throw new ObjectDisposedException(GetType().Name,
                "this " + GetType().Name + " has been disposed; its Lua reference may belong to another object now");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void ThrowNotPushable()
        {
            if (disposed)
            {
                ThrowDisposed();
            }
            throw new InvalidOperationException("this " + GetType().Name + " belongs to another LuaEnv");
        }

        public LuaBase(int reference, LuaEnv luaenv)
        {
            luaReference = reference;
            luaEnv = luaenv;
        }

        ~LuaBase()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        public virtual void Dispose(bool disposeManagedResources)
        {
            if (!disposed)
            {
                if (luaReference != 0)
                {
                    bool is_delegate = this is DelegateBridgeBase;
                    if (disposeManagedResources)
                    {
#if THREAD_SAFE || HOTFIX_ENABLE
                        lock (luaEnv.luaEnvLock)
                        {
                            if (disposed)
                            {
                                return; // by another thread
                            }
                            // Set under the lock: another thread's call that waits for it
                            // must not use the released reference.
                            disposed = true;
#endif
                            // After LuaEnv.Dispose (another OnDestroy, often when play mode
                            // exits) lua_close has already released the reference.
                            if (luaEnv.translator != null)
                            {
                                luaEnv.translator.ReleaseLuaBase(luaEnv.L, luaReference, is_delegate);
                            }
#if THREAD_SAFE || HOTFIX_ENABLE
                        }
#endif
                    }
                    else //will dispse by LuaEnv.GC
                    {
                        // The finalizer thread only queues the reference; the queue has
                        // its own lock. Taking luaEnvLock here deadlocked when the thread
                        // running Lua waited for finalizers (Tencent/xLua#1127).
                        luaEnv.equeueGCAction(new LuaEnv.GCAction { Reference = luaReference, IsDelegate = is_delegate });
                    }
                }
                disposed = true;
            }
        }

        public override bool Equals(object o)
        {
            if (o != null && this.GetType() == o.GetType())
            {
#if THREAD_SAFE || HOTFIX_ENABLE
                lock (luaEnv.luaEnvLock)
                {
#endif
                    LuaBase rhs = (LuaBase)o;
                    var L = State;
                    if (L != rhs.State)
                        return false;
                    int top = LuaAPI.lua_gettop(L);
                    LuaAPI.lua_getref(L, rhs.luaReference);
                    LuaAPI.lua_getref(L, luaReference);
                    int equal = LuaAPI.lua_rawequal(L, -1, -2);
                    LuaAPI.lua_settop(L, top);
                    return (equal != 0);
#if THREAD_SAFE || HOTFIX_ENABLE
                }
#endif
            }
            else return false;
        }

        public override int GetHashCode()
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            lock (luaEnv.luaEnvLock)
            {
#endif
                var L = State;
                LuaAPI.lua_getref(L, luaReference);
                var pointer = LuaAPI.lua_topointer(L, -1);
                LuaAPI.lua_pop(L, 1);
                // Not ToInt32(): it throws OverflowException for an address above 2^31 in a 64-bit
                // .NET Framework process. Mono and IL2CPP give the same value for both.
                return pointer.GetHashCode();
#if THREAD_SAFE || HOTFIX_ENABLE
            }
#endif
        }

        // Pushes the object onto L, a state of env that the caller already
        // holds (a LuaTable or LuaFunction passed to Lua or stored in a table).
        // The registry reference means another object, or none, in another env
        // (owner decision of 2026-12-23).
        internal virtual void push(RealStatePtr L, LuaEnv env)
        {
            CheckPushable(env);
            LuaAPI.lua_getref(L, luaReference);
        }

        // What push checks, for a caller that puts other values on the stack
        // before it: they would stay there when push throws.
        internal void CheckPushable(LuaEnv env)
        {
            if (disposed || luaEnv != env)
            {
                ThrowNotPushable();
            }
        }
    }
}
