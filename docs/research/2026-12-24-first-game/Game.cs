using System;
using System.Collections.Generic;
using UnityEngine;
using XLua;

[assembly: LuaCallCSharp(typeof(Vector3), typeof(MonoBehaviour), typeof(WaitForSeconds), typeof(List<Enemy>))]
[assembly: CSharpCallLua(typeof(System.Collections.IEnumerator))]

[LuaCallCSharp]
public class Enemy
{
    public string Name;
    public int Hp;
    public Vector3 Position;
}

[LuaCallCSharp, Hotfix]
public class Tower
{
    public float Range = 4;
    public int Damage = 5;
    public event Action<Enemy> Killed;

    public void Shoot(Enemy target)
    {
        target.Hp -= DamageTo(target);
        if (target.Hp <= 0 && Killed != null) Killed(target);
    }

    public int DamageTo(Enemy target) { return Damage; }
}

[CSharpCallLua] public delegate void StartGame();
[CSharpCallLua] public delegate void UpdateGame(float dt);
[CSharpCallLua] public delegate bool Buy(string item, out object priceOrReason);
[CSharpCallLua] public delegate void Reload(string module);

[LuaCallCSharp]
public class Game : MonoBehaviour
{
    public int Gold = 15;
    public Tower Tower = new Tower();
    public List<Enemy> Enemies = new List<Enemy>();
    public string Result;

    LuaEnv luaEnv;
    StartGame start, stop;
    UpdateGame update;
    Buy buy;
    Reload reload;
    float nextShot;
    bool patched;

    void Start()
    {
        luaEnv = new LuaEnv();
        luaEnv.Global.Set("game", this);
        luaEnv.DoString("require 'main'");
        start = luaEnv.Global.Get<StartGame>("start");
        stop = luaEnv.Global.Get<StartGame>("stop");
        update = luaEnv.Global.Get<UpdateGame>("update");
        buy = luaEnv.Global.Get<Buy>("buy");
        reload = luaEnv.Global.Get<Reload>("reload");
        start();
    }

    void Update()
    {
        update(Time.deltaTime);
        nextShot -= Time.deltaTime;
        if (nextShot <= 0)
        {
            nextShot = 0.2f;
            Enemy target = Enemies.Find(e => e.Position.magnitude < Tower.Range);
            if (target != null) Tower.Shoot(target);
            Enemies.RemoveAll(e => e.Hp <= 0);
        }
        luaEnv.Tick();
    }

    public void Spawn(string name, int hp, Vector3 position) { Enemies.Add(new Enemy { Name = name, Hp = hp, Position = position }); }
    public void Leak(Enemy enemy) { Enemies.Remove(enemy); Finish(false); }
    public void Finish(bool won) { if (Result == null) { Result = won ? "won" : "lost"; Debug.Log("game " + Result); } }
    public void Say(string question, Action<string> answer) { answer("sold, " + question); }

    public void OnBuyButton(string item)
    {
        object priceOrReason;
        bool sold = buy(item, out priceOrReason);
        Debug.Log(item + ": " + (sold ? "sold for " : "not sold, ") + priceOrReason);
    }

    public void OnReloadButton() { reload("shop"); }

    // Patches the released game: Tower.DamageTo is [Hotfix].
    public void OnPatch(string lua) { luaEnv.DoString(lua, "@patch.lua"); patched = true; }

    void OnDestroy()
    {
        Release();
        luaEnv.Dispose();
    }

    void Release()
    {
        stop();
        if (patched) luaEnv.DoString("xlua.hotfix(CS.Tower, 'DamageTo', nil)");   // Dispose refuses while a patch is installed
        start = stop = null;
        update = null;
        buy = null;
        reload = null;
    }
}
