#!/usr/bin/env python3
"""inputs.py <folder>: 50 C# types, once plain and once with [LuaCallCSharp], and 200 KB of game-like Lua.

The Lua text is byte for byte the one of MoonSharp's src/DevTools/Research/GameStart/inputs.py, so that the two can be compared."""
import os, random, sys
out = sys.argv[1]; os.makedirs(out, exist_ok=True); r = random.Random(1)
nouns = "Player Enemy Item Quest Door Chest Spell Arrow Tower Wave Shop Offer Badge Skin Pet Mount Guild Chat Friend Match Round Lobby Map Tile Camera Sound Effect Timer Score Rank Reward Event Banner Button Panel Slider Label Icon Input Touch Path Zone Spawner Bullet Shield Potion Craft Recipe Garden Crop".split()
assert len(nouns) == 50

def types(space, mark):
    s = ["namespace %s {" % space]
    for i, n in enumerate(nouns):
        o = nouns[(i + 1) % 50]
        s.append("""%s public class %s {
  public int Id; public float X, Y; string m_Name = "n";
  public string Name { get { return m_Name; } set { m_Name = value; } }
  public int Hp { get; set; }
  public bool IsAlive { get { return Hp > 0; } }
  public static %s Create(int id) { return new %s { Id = id, Hp = 100 }; }
  public void Move(float dx, float dy) { X += dx; Y += dy; }
  public int Damage(int amount) { Hp -= amount; return Hp; }
  public float Attack(%s other) { return other.Damage2(5); }
  public float Attack(%s other, int power) { return other.Damage2(power); }
  public float Damage2(int power) { Hp -= power; return Hp; }
  public string Describe(string prefix) { return prefix + m_Name; }
  public event System.EventHandler Changed; public void RaiseChanged() { if (Changed != null) Changed(this, System.EventArgs.Empty); }
}""" % (mark, n, n, n, o, o))
    s.append("public static class All { public static readonly System.Type[] Types = { %s }; }\n}" % ", ".join("typeof(%s)" % n for n in nouns))
    return "\n".join(s)
open(out + "/Types.cs", "w").write(types("Plain", "") + "\n" + types("Marked", "[XLua.LuaCallCSharp]"))

fields = "hp speed armor name level cost range x y vx vy cooldown owner state target reward stack weight color icon".split()
def expr(d=0):
    k = r.randrange(9)
    if k < 3 or d > 2: return r.choice(["self.%s", "o.%s", "cfg.%s"]) % r.choice(fields)
    if k == 3: return str(r.choice([0, 1, 2, 0.5, 10, 100, 1.25]))
    if k == 4: return "(%s %s %s)" % (expr(d + 1), r.choice("+-*/"), expr(d + 1))
    if k == 5: return "math.%s(%s, %s)" % (r.choice(["max", "min"]), expr(d + 1), expr(d + 1))
    if k == 6: return "self:%s(%s)" % (r.choice(["get", "scale", "find"]), expr(d + 1))
    if k == 7: return '"%s"' % r.choice(["idle", "attack", "walk", "dead", "sold out"])
    return "#self.items"
def stat(d=0):
    k = r.randrange(9); t = "\t" * (d + 2)
    if k < 2: return "%sself.%s = %s\n" % (t, r.choice(fields), expr())
    if k == 2: return "%slocal %s = %s\n" % (t, r.choice(["a", "b", "c", "n"]), expr())
    if k == 3 and d < 2: return "%sif %s > %s then\n%s%selse\n%s%send\n" % (t, expr(), expr(), stat(d + 1), t, stat(d + 1), t)
    if k == 4 and d < 2: return "%sfor i, v in ipairs(self.items) do\n%s%send\n" % (t, stat(d + 1), t)
    if k == 5: return "%sself.items[#self.items + 1] = { id = %d, %s = %s, count = 1 }\n" % (t, r.randrange(999), r.choice(fields), expr())
    if k == 6: return '%slog(("%%s took %%d"):format(self.name, %s))\n' % (t, expr())
    if k == 7: return "%sif self.%s == nil then return %s end\n" % (t, r.choice(fields), expr())
    return "%sself.events:fire(\"%s\", self, %s)\n" % (t, r.choice(["hit", "move", "buy"]), expr())
lua = ["-- Written by inputs.py.\nlocal modules = {}\nlocal function log() end\n"]
n = 0
while sum(map(len, lua)) < 200 * 1024:
    n += 1; name = r.choice(nouns) + str(n)
    m = ["modules.%s = (function()\n\tlocal %s = {}\n\t%s.__index = %s\n\tlocal cfg = {\n" % (name, name, name, name)]
    for k in range(r.randrange(6, 20)):
        m.append("\t\t{ id = %d, name = \"%s %d\", cost = %d, tags = { \"a\", \"b\" }, x = %s, y = %s },\n" % (k, name, k, r.randrange(500), r.random() * 9, r.randrange(40)))
    m.append("\t}\n\t-- Makes one of them.\n\tfunction %s.new(o)\n\t\treturn setmetatable({ hp = 10, items = {}, name = o and o.name }, %s)\n\tend\n" % (name, name))
    for f in range(r.randrange(4, 10)):
        m.append("\tfunction %s:%s%d(o, dt)\n%s\tend\n" % (name, r.choice(["update", "get", "scale", "find", "draw"]), f, "".join(stat() for _ in range(r.randrange(3, 9)))))
    m.append("\treturn %s\nend)()\n" % name); lua.append("".join(m))
lua.append("return modules\n")
open(out + "/game.lua", "w").write("".join(lua))
