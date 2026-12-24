local seen, out = {}, {}
local dbg = debug
local function walk(v, path, depth)
  local t = type(v)
  if t == 'function' then
    out[#out+1] = path .. ' = function'
    if seen[v] then return end; seen[v] = true
    if dbg and dbg.getupvalue then
      local i = 1
      while true do local n, u = dbg.getupvalue(v, i); if not n then break end
        walk(u, path .. '^' .. (n == '' and tostring(i) or n), depth + 1); i = i + 1 end
    end
  elseif t == 'table' then
    if seen[v] then out[#out+1] = path .. ' = (table seen)'; return end; seen[v] = true
    if depth > 6 then return end
    local keys = {}
    for k in next, v do keys[#keys+1] = k end
    table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
    for _, k in ipairs(keys) do walk(rawget(v, k), path .. '.' .. tostring(k), depth + 1) end
    local ok, mt = pcall(getmetatable, v)
    if ok and type(mt) == 'table' then walk(mt, path .. '<mt>', depth + 1) end
  elseif t == 'userdata' or t == 'thread' then
    out[#out+1] = path .. ' = ' .. t
    local ok, mt = pcall(getmetatable, v)
    if ok and type(mt) == 'table' then walk(mt, path .. '<mt>', depth + 1) end
  else
    out[#out+1] = path .. ' = ' .. t
  end
end
walk(_G, '_G', 0)
walk(getmetatable(''), 'strmt', 0)
if dbg and dbg.getregistry then walk(dbg.getregistry(), 'REG', 0) end
for _, l in ipairs(out) do print(l) end
