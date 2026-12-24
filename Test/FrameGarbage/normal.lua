-- A small game as a tutorial writes it. Each part can run alone: frame(dt) calls the ones that are on.
-- The first eight parts are those of MoonSharp's src/DevTools/Research/FrameGarbage, line by line where xLua allows it.
local util = require 'xlua.util'
local Vec3 = CS.Vec3
parts = {}
local enemies, bullets, timers, running, handlers = {}, {}, {}, {}, {}
local score, time, frames = 0, 0, 0

local Enemy = {}
Enemy.__index = Enemy

for i = 1, 60 do
	enemies[i] = setmetatable({ thing = world:Spawn(i), speed = 1 + i / 100, hp = 100 }, Enemy)
end

-- 60 calls from C#, one for the Update of each object.
objects = enemies
function Enemy:empty(dt) end
empty = Enemy.empty

-- Position = Position + velocity * dt
function parts.move(dt)
	for i, e in ipairs(enemies) do
		local p = e.thing.Position
		e.thing.Position = Vec3(p.X + e.speed * dt, p.Y, p.Z)
	end
end

-- Who is near the player?
function parts.near(dt)
	local near = 0
	for i, e in ipairs(enemies) do
		local d = e.thing.Position - world.Player.Position
		if d.Length < 3 then near = near + 1 end
	end
end

-- Three events of C# in a frame, and each goes on through an event bus of Lua, with its data in a table.
function on(name, f)
	handlers[name] = handlers[name] or {}
	table.insert(handlers[name], f)
end
function fire(name, data)
	for _, f in ipairs(handlers[name] or {}) do f(data) end
end
on("hit", function(data) score = score + data.amount end)
function parts.events(dt) world:HitSome(3) end
function start_events()
	world:Hit("+", function(sender, args) fire("hit", { who = sender, amount = args.Amount }) end)
end

-- The score and the clock, written in every frame.
function parts.text(dt)
	world.Label.Text = "Score: " .. score .. "  " .. string.format("%.1f", time)
end

-- Ten coroutines that wait half a second again and again, and one more started each second.
function wait(seconds)
	local t = 0
	while t < seconds do t = t + coroutine.yield() end
end
function start(f)
	table.insert(running, coroutine.create(f))
end
for i = 1, 10 do
	start(function() while true do wait(0.5) score = score + 1 end end)
end
function parts.coroutines(dt)
	if frames % 60 == 0 then start(function() wait(1) score = score + 1 end) end
	for i = #running, 1, -1 do
		coroutine.resume(running[i], dt)
		if coroutine.status(running[i]) == "dead" then table.remove(running, i) end
	end
end

-- "Do this in half a second", ten times a second.
function after(seconds, f)
	table.insert(timers, { at = time + seconds, f = f })
end
function parts.timers(dt)
	if frames % 6 == 0 then
		local n = frames
		after(0.5, function() score = score + n % 2 end)
	end
	for i = #timers, 1, -1 do
		if timers[i].at <= time then
			timers[i].f()
			table.remove(timers, i)
		end
	end
end

-- Twenty bullets a second, each a table that lives one second.
function parts.bullets(dt)
	if frames % 3 == 0 then
		table.insert(bullets, { x = 0, y = 0, vx = 5.5, vy = 1.25, life = 1 })
	end
	for i = #bullets, 1, -1 do
		local b = bullets[i]
		b.x = b.x + b.vx * dt
		b.y = b.y + b.vy * dt
		b.life = b.life - dt
		if b.life <= 0 then table.remove(bullets, i) end
	end
end

-- What only xLua has. C# runs these: 60 LuaBehaviours, 20 tables as an interface, a delegate with ref and out,
-- util.cs_generator as Unity's coroutines.
function make_ai(i)
	return {
		Hp = 100, Name = "enemy " .. i,
		Think = function(self, dt, position) return position.X * dt end,
	}
end

function damage(target, amount) return amount > 1, amount - 1, 0.5 end

-- Names that are the same in each frame: an animator's parameter, a tag.
function parts.names(dt)
	for i, e in ipairs(enemies) do
		if e.thing:CompareTag("enemy") then e.thing:SetFloat("speed", e.speed) end
	end
end

-- Ten rays, each with its hit as a struct in an out parameter.
function parts.outs(dt)
	for i = 1, 10 do
		local ok, hit = world:Raycast(enemies[i].thing.Position, Vec3(0, 0, 1))
		if ok and hit.Distance < 0 then score = score + 1 end
	end
end

-- Something appears ten times a second, listens to an event, and the one before stops listening.
local listener
function parts.panel(dt)
	if frames % 6 == 0 then
		if listener then world:Closed("-", listener) end
		listener = function(who, amount) score = score + amount end
		world:Closed("+", listener)
	end
end

-- Five fades that go on in each frame, five that wait half a second, and one more each second.
function start_generators()
	for i = 1, 5 do
		runner:StartCoroutine(util.cs_generator(function()
			local alpha = 0
			while true do alpha = alpha + 0.01 coroutine.yield(nil) end
		end))
		runner:StartCoroutine(util.cs_generator(function()
			while true do coroutine.yield(CS.WaitFor(0.5)) end
		end))
	end
end
function parts.generator(dt)
	if frames % 60 == 0 then
		runner:StartCoroutine(util.cs_generator(function() coroutine.yield(CS.WaitFor(1)) score = score + 1 end))
	end
end

local on_parts = {}
function use(names)
	for name in names:gmatch("%a+") do
		if name == "events" then start_events() end
		if name == "generator" then start_generators() end
		if parts[name] then table.insert(on_parts, parts[name]) end
	end
end
function frame(dt)
	frames = frames + 1
	time = time + dt
	for i = 1, #on_parts do on_parts[i](dt) end
end
function result() return score end
