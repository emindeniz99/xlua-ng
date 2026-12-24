-- One line of a script each, in a loop. Program.cs prints the bytes of one round, in C# and in Lua.
local util = require 'xlua.util'
local Vec3, PlainVec = CS.Vec3, CS.PlainVec
local thing, player, label = world:Spawn(1), world.Player, world.Label
local pos, list, map = thing.Position, {}, {}
for i = 1, 10 do list[i] = {} map["k" .. i] = i end
local field, bytes3 = {}, { 1, 2, 3 }
local function two() return 1.5, 2.5 end
local function nothing() end
local function add(x) return x + 1 end
local co = coroutine.create(function() while true do coroutine.yield(1.5) end end)
local next_value = coroutine.wrap(function() while true do coroutine.yield(1.5) end end)
local forward = Vec3(0, 0, 1)
local get_x = xlua.genaccessor(0, 8) -- 8 is a float
local names, long = {}, ("n"):rep(40)
for i = 1, 4000 do names[i] = "score " .. (10000 + i) end

idioms = {
	{ "local p = thing.Position", function(n) for i = 1, n do local p = thing.Position end end },
	{ "local x = thing.Position.X", function(n) for i = 1, n do local x = thing.Position.X end end },
	{ "local x = thing.X", function(n) for i = 1, n do local x = thing.X end end },
	{ "local x, y, z = thing:GetPosition()", function(n) for i = 1, n do local x, y, z = thing:GetPosition() end end },
	{ "thing.Position = Vec3(i, 2, 3)", function(n) for i = 1, n do thing.Position = Vec3(i, 2, 3) end end },
	{ "thing.Position = { X = i, Y = 2, Z = 3 }", function(n) for i = 1, n do thing.Position = { X = i, Y = 2, Z = 3 } end end },
	{ "local x = pos.X", function(n) for i = 1, n do local x = pos.X end end },
	{ "local x = get_x(pos), xlua.genaccessor", function(n) for i = 1, n do local x = get_x(pos) end end },
	{ "pos.X = i", function(n) for i = 1, n do pos.X = i end end },
	{ "thing.Position = pos", function(n) for i = 1, n do thing.Position = pos end end },
	{ "thing:SetPosition(i, 2, 3)", function(n) for i = 1, n do thing:SetPosition(i, 2, 3) end end },
	{ "local d = (thing.Position - player.Position).Length", function(n) for i = 1, n do local d = (thing.Position - player.Position).Length end end },
	{ "local d = thing:DistanceTo(player)", function(n) for i = 1, n do local d = thing:DistanceTo(player) end end },
	{ "local p = thing.Plain, a struct without GCOptimize", function(n) for i = 1, n do local p = thing.Plain end end },
	{ "thing.Plain = PlainVec(i, 2, 3)", function(n) for i = 1, n do thing.Plain = PlainVec(i, 2, 3) end end },
	{ "local ok, hit = world:Raycast(pos, forward), the hit like RaycastHit", function(n) for i = 1, n do local ok, hit = world:Raycast(pos, forward) end end },
	{ "local d = hit.Distance, of such a hit", function(n) local ok, hit = world:Raycast(pos, forward) for i = 1, n do local d = hit.Distance end end },
	{ "local p = hit.Point, of such a hit", function(n) local ok, hit = world:Raycast(pos, forward) for i = 1, n do local p = hit.Point end end },
	{ "local p = world.Player, held elsewhere", function(n) for i = 1, n do local p = world.Player end end },
	{ "local p = world:Fresh(), a new object of C#", function(n) for i = 1, n do local p = world:Fresh() end end },
	{ "local s = thing.Name, a string of C#", function(n) for i = 1, n do local s = thing.Name end end },
	{ "label.Text = 'ready'", function(n) for i = 1, n do label.Text = "ready" end end },
	{ "label.Text = 'Score: ' .. i", function(n) for i = 1, n do label.Text = "Score: " .. i end end },
	{ "thing:SetFloat('speed', i)", function(n) for i = 1, n do thing:SetFloat("speed", i) end end },
	{ "label.Text = names[i], 4,000 names in turn", function(n) for i = 1, n do label.Text = names[i % 4000 + 1] end end },
	{ "label.Text = long, 40 bytes", function(n) for i = 1, n do label.Text = long end end },
	{ "thing:SetFloat('speed', i) in a coroutine", function(n) coroutine.wrap(function() for i = 1, n do thing:SetFloat("speed", i) end end)() end },
	{ "thing:SetFloat(id, i)", function(n) for i = 1, n do thing:SetFloat(5, i) end end },
	{ "world:Sum({ 1, 2, 3 }), int[]", function(n) for i = 1, n do world:Sum({ 1, 2, 3 }) end end },
	{ "world:Sum(kept), int[]", function(n) for i = 1, n do world:Sum(bytes3) end end },
	{ "world:TakeTable(kept), LuaTable", function(n) for i = 1, n do world:TakeTable(bytes3) end end },
	{ "world:TakeObject(i), object", function(n) for i = 1, n do world:TakeObject(i) end end },
	{ "world:Each(function(x) end), a delegate", function(n) for i = 1, n do world:Each(function(x) return i end) end end },
	{ "world:Each(kept), a delegate", function(n) for i = 1, n do world:Each(nothing) end end },
	{ "world:Closed('+', kept) world:Closed('-', kept)", function(n) for i = 1, n do world:Closed("+", nothing) world:Closed("-", nothing) end end },
	{ "local m = world.Mood", function(n) for i = 1, n do local m = world.Mood end end },
	{ "world.Mood = CS.Mood.Angry", function(n) for i = 1, n do world.Mood = CS.Mood.Angry end end },
	{ "local m = world:Next(world.Mood)", function(n) for i = 1, n do local m = world:Next(world.Mood) end end },
	{ "if world.Mood == CS.Mood.Calm then end", function(n) for i = 1, n do if world.Mood == CS.Mood.Calm then end end end },
	{ "CS.World.Add(i, 1)", function(n) for i = 1, n do CS.World.Add(i, 1) end end },
	{ "world.OnNumber(i), a delegate of C#", function(n) for i = 1, n do world.OnNumber(i) end end },
	{ "local v = world.Numbers[3], a List", function(n) for i = 1, n do local v = world.Numbers[3] end end },
	{ "local v = world.Floats[3], a List with [LuaCallCSharp]", function(n) for i = 1, n do local v = world.Floats[3] end end },
	{ "world.OnFloat(i), a delegate with [LuaCallCSharp]", function(n) for i = 1, n do world.OnFloat(i) end end },
	{ "local ok, v = world.Costs:TryGetValue('a'), [LuaCallCSharp]", function(n) for i = 1, n do local ok, v = world.Costs:TryGetValue("a") end end },
	{ "for i = 0, floats.Count - 1 do local v = floats[i] end, [LuaCallCSharp]", function(n) local floats = world.Floats for i = 1, n do for k = 0, floats.Count - 1 do local v = floats[k] end end end },
	{ "local v = world.Array[3], an array", function(n) for i = 1, n do local v = world.Array[3] end end },
	{ "local v = world.Points[3], an array of structs", function(n) for i = 1, n do local v = world.Points[3] end end },
	{ "for i = 0, numbers.Count - 1 do local v = numbers[i] end", function(n) local numbers = world.Numbers for i = 1, n do for k = 0, numbers.Count - 1 do local v = numbers[k] end end end },
	{ "local ok, v = world.Prices:TryGetValue('a')", function(n) for i = 1, n do local ok, v = world.Prices:TryGetValue("a") end end },
	{ "world:Pick(i) world:Pick('a'), overloads", function(n) for i = 1, n do world:Pick(i) world:Pick("a") end end },
	{ "world:Many(1, 2, 3), params", function(n) for i = 1, n do world:Many(1, 2, 3) end end },
	{ "local v = world:Maybe(i), int?", function(n) for i = 1, n do local v = world:Maybe(i) end end },
	{ "local c = world:GetComponent(typeof(CS.Thing))", function(n) for i = 1, n do local c = world:GetComponent(typeof(CS.Thing)) end end },
	{ "local t = world.Ticks, a long", function(n) for i = 1, n do local t = world.Ticks end end },
	{ "local s = world:Label2(i), a string of C#", function(n) for i = 1, n do local s = world:Label2(i) end end },
	{ "local s = tostring(thing)", function(n) for i = 1, n do local s = tostring(thing) end end },
	{ "if thing == player then end", function(n) for i = 1, n do if thing == player then end end end },
	{ "local f = thing.DistanceTo f(thing, player)", function(n) for i = 1, n do local f = thing.DistanceTo f(thing, player) end end },
	{ "local f = util.bind(nothing, thing)", function(n) for i = 1, n do local f = util.bind(nothing, thing) end end },
	{ "for i, v in ipairs(list) do end", function(n) for i = 1, n do for k, v in ipairs(list) do end end end },
	{ "for k, v in pairs(map) do end", function(n) for i = 1, n do for k, v in pairs(map) do end end end },
	{ "local t = {}", function(n) for i = 1, n do local t = {} end end },
	{ "local t = { x = i, y = 2 }", function(n) for i = 1, n do local t = { x = i, y = 2 } end end },
	{ "local t = { a = i, b = 2, c = 3, d = 4 }", function(n) for i = 1, n do local t = { a = i, b = 2, c = 3, d = 4 } end end },
	{ "local t = { i, 2, 3 }", function(n) for i = 1, n do local t = { i, 2, 3 } end end },
	{ "local f = function() return i end", function(n) for i = 1, n do local f = function() return i end end end },
	{ "local s = 'Score: ' .. i", function(n) for i = 1, n do local s = "Score: " .. i end end },
	{ "local s = string.format('%d gold', i)", function(n) for i = 1, n do local s = string.format("%d gold", i) end end },
	{ "local ok, v = pcall(add, i)", function(n) for i = 1, n do local ok, v = pcall(add, i) end end },
	{ "local ok, v = coroutine.resume(co, i)", function(n) for i = 1, n do local ok, v = coroutine.resume(co, i) end end },
	{ "local c = coroutine.create(nothing)", function(n) for i = 1, n do local c = coroutine.create(nothing) end end },
	{ "util.cs_generator(nothing)", function(n) for i = 1, n do util.cs_generator(nothing) end end },
	{ "CS.WaitFor(0.5)", function(n) for i = 1, n do CS.WaitFor(0.5) end end },
}

-- LuaJIT has no pairs for C# objects.
if not jit then
	idioms[#idioms + 1] = { "for k, v in pairs(world.Numbers) do end, 10 in a List", function(n) for i = 1, n do for k, v in pairs(world.Numbers) do end end end }
	idioms[#idioms + 1] = { "for k, v in pairs(world.Array) do end, 10 in an array", function(n) for i = 1, n do for k, v in pairs(world.Array) do end end end }
	idioms[#idioms + 1] = { "for k, v in pairs(world.Prices) do end, 2 in a Dictionary", function(n) for i = 1, n do for k, v in pairs(world.Prices) do end end end }
	idioms[#idioms + 1] = { "for k, v in pairs(world.Floats) do end, 10 in a List with [LuaCallCSharp]", function(n) for i = 1, n do for k, v in pairs(world.Floats) do end end end }
end

-- For the lines of C#.
function update(self, dt) end
function name_of() return "enemy 1" end
function make_name(i) return "enemy " .. i end
function position_of() return pos end
function empty_generator() return util.cs_generator(function() while true do coroutine.yield(nil) end end) end
self = { hp = 100, name = "enemy 1", Hp = 100, Name = "enemy 1", Think = function(self, dt, p) return dt end, ThinkX = function(self, dt, x) return x end }
