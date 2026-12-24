-- Nine small programs in the style of game scripts, plain Lua without C#. They are the programs game_* of MoonSharp's
-- src/DevTools/Research/VmLoops/ops.lua, letter for letter, so that the phone tests of both libraries time the same work:
-- change them in both places or in neither. One operation is one frame, one search or one message.
--
-- Returns {game_entities = function(n) ... end, ...}: n operations, and a result that shows that they ran.
-- With the n of the list below Lua 5.2, 5.5.1 and LuaJIT give the result beside it.
--   game_entities 40: 79           game_vectors 500: 3.52        game_particles 30: 80
--   game_path 2: nil               game_events 300: 1170         game_inventory 30: 8430
--   game_results 500: 7516.7142857143 (%.14g)                    game_behaviour 200: 132
--   game_parse 100: 300
local games = {}

-- Entities with a state machine, written as classes.
local Vec = {} Vec.__index = Vec
function Vec.new(x, y) return setmetatable({x = x, y = y}, Vec) end
function Vec:add(o) return Vec.new(self.x + o.x, self.y + o.y) end
function Vec:scale(k) return Vec.new(self.x * k, self.y * k) end
function Vec:len2() return self.x * self.x + self.y * self.y end

local Entity = {} Entity.__index = Entity
function Entity.new(id)
  return setmetatable({id = id, hp = 100, alive = true, state = "idle", timer = 0, pos = Vec.new(id, 0), vel = Vec.new(1, 0.5), target = nil}, Entity)
end
function Entity:isReady() return self.alive and self.timer <= 0 end
function Entity:damage(n) self.hp = self.hp - n if self.hp <= 0 then self.hp = 100 return true end return false end
function Entity:update(dt)
  if not self.alive then return end
  self.timer = self.timer - dt
  if self.state == "idle" then
    if self:isReady() then self.state = "move" self.timer = 0.5 end
  elseif self.state == "move" then
    self.pos.x = self.pos.x + self.vel.x * dt
    self.pos.y = self.pos.y + self.vel.y * dt
    if self.pos.x > 50 then self.vel.x = -self.vel.x elseif self.pos.x < 0 then self.vel.x = 1 end
    if self:isReady() then self.state = "attack" self.timer = 0.2 end
  else
    if self.target and self.target:damage(3) then self.target = nil end
    if self:isReady() then self.state = "idle" self.timer = 0.1 end
  end
end
games.game_entities = function(n)
  local list = {}
  for i = 1, 20 do list[i] = Entity.new(i) end
  for i = 1, 20 do list[i].target = list[i % 20 + 1] end
  for f = 1, n do
    for i = 1, #list do list[i]:update(0.016) end
  end
  return list[3].hp
end

games.game_vectors = function(n)
  local p, v = Vec.new(0, 0), Vec.new(1, 2)
  for i = 1, n do
    p = p:add(v:scale(0.016))
    if p:len2() > 100 then p = Vec.new(0, 0) end
  end
  return p.x
end

-- Particles in arrays of numbers and flags.
games.game_particles = function(n)
  local x, y, vx, vy, on = {}, {}, {}, {}, {}
  for i = 1, 50 do x[i], y[i], vx[i], vy[i], on[i] = i, 0, 0.1 * i, 1, i % 5 ~= 0 end
  local count = 0
  for f = 1, n do
    for i = 1, 50 do
      if on[i] then
        vy[i] = vy[i] - 9.8 * 0.016
        x[i] = x[i] + vx[i] * 0.016
        y[i] = y[i] + vy[i] * 0.016
        if y[i] < 0 then y[i] = 0 vy[i] = 1 count = count + 1 end
      end
    end
  end
  return count
end

-- Breadth-first search over a grid with walls.
games.game_path = function(n)
  local W, H = 16, 16
  local wall = {}
  for y = 1, H do wall[y] = {} for x = 1, W do wall[y][x] = (x * 7 + y * 3) % 5 == 0 end end
  local dirs = {{1, 0}, {-1, 0}, {0, 1}, {0, -1}}
  local steps
  for r = 1, n do
    local dist, queue, head = {}, {{x = 1, y = 1}}, 1
    dist[1] = 0
    steps = nil
    while head <= #queue do
      local c = queue[head]
      head = head + 1
      local d = dist[(c.y - 1) * W + c.x]
      if c.x == W and c.y == H then steps = d break end
      for _, dir in ipairs(dirs) do
        local nx, ny = c.x + dir[1], c.y + dir[2]
        if nx >= 1 and nx <= W and ny >= 1 and ny <= H and not wall[ny][nx] then
          local k = (ny - 1) * W + nx
          if not dist[k] then
            dist[k] = d + 1
            queue[#queue + 1] = {x = nx, y = ny}
          end
        end
      end
    end
  end
  return steps
end

-- Event dispatch through closures and varargs.
games.game_events = function(n)
  local handlers = {}
  local function on(name, f) local l = handlers[name] if not l then l = {} handlers[name] = l end l[#l + 1] = f end
  local function emit(name, ...) local l = handlers[name] if not l then return end for i = 1, #l do l[i](...) end end
  local gold, log = 0, 0
  on("loot", function(who, amount) gold = gold + amount end)
  on("loot", function(who, amount) if amount > 5 then log = log + 1 end end)
  on("hit", function(who, amount) gold = gold - 1 end)
  for i = 1, n do
    emit("loot", "p1", i % 10)
    emit("hit", "p1", 1)
    emit("miss")
  end
  return gold + log
end

-- Item records: build, filter, sum, describe.
games.game_inventory = function(n)
  local total = 0
  for i = 1, n do
    local items = {}
    for k = 1, 10 do
      items[#items + 1] = {id = k, name = "item" .. k, count = k % 3, price = k * 10, rare = k % 4 == 0, tags = {"a", "b"}}
    end
    local worth, names = 0, {}
    for _, it in ipairs(items) do
      if it.count > 0 and (it.rare or it.price < 50) then
        worth = worth + it.count * it.price
        names[#names + 1] = it.name .. "x" .. it.count
      end
    end
    total = total + worth + #table.concat(names, ",")
  end
  return total
end

-- Functions with several results, and options with defaults.
games.game_results = function(n)
  local function split(v) return math.floor(v), v % 1 end
  local function clamp(v, lo, hi) lo = lo or 0 hi = hi or 1 if v < lo then return lo, true elseif v > hi then return hi, true end return v, false end
  local s = 0
  for i = 1, n do
    local a, b = split(i / 7)
    local c, cut = clamp(b, nil, 0.5)
    if cut then s = s + a else s = s + c end
  end
  return s
end

-- A behaviour tree of closures.
games.game_behaviour = function(n)
  local world = {hungry = false, enemy = nil, hp = 10, t = 0}
  local function sequence(...) local l = {...} return function(w) for i = 1, #l do if not l[i](w) then return false end end return true end end
  local function selector(...) local l = {...} return function(w) for i = 1, #l do if l[i](w) then return true end end return false end end
  local tree = selector(
    sequence(function(w) return w.enemy ~= nil end, function(w) w.enemy = nil w.hp = w.hp - 1 return true end),
    sequence(function(w) return w.hungry end, function(w) w.hungry = false return true end),
    function(w) w.t = w.t + 1 return true end)
  for i = 1, n do
    if i % 7 == 0 then world.enemy = world end
    if i % 5 == 0 then world.hungry = true end
    if world.hp <= 0 then world.hp = 10 end
    tree(world)
  end
  return world.t
end

-- Parse "key=value;" lines with string functions.
games.game_parse = function(n)
  local text = "hp=10;name=bob;speed=2.5"
  local c = 0
  for i = 1, n do
    local t = {}
    for k, v in text:gmatch("(%w+)=([^;]+)") do t[k] = tonumber(v) or v end
    if t.hp == 10 and t.name:sub(1, 1) == "b" then c = c + #t.name:upper() end
  end
  return c
end

return games
