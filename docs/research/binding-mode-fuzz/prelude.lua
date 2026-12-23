table.pack = table.pack or function(...) return {n = select("#", ...), ...} end -- LuaJIT
table.unpack = table.unpack or unpack
local Fz = CS.Fz
local mt = math.type or function(x) return x == math.floor(x) and "integer" or "float" end
local function show(v, d)
  local t = type(v)
  if t == "number" then if v ~= v then return "nan" end return mt(v) .. " " .. (mt(v) == "integer" and tostring(v) or string.format("%.17g", v))
  elseif t == "string" then return string.format("%q", v)
  elseif t == "table" then
    if d > 3 then return "{..}" end
    local ks = {} for k, x in next, v do ks[#ks + 1] = "[" .. (type(k) == "userdata" and "ud" or show(k, d + 1)) .. "]=" .. show(x, d + 1) end
    table.sort(ks) return "{" .. table.concat(ks, ",") .. "}"
  elseif t == "userdata" then local ok, r = pcall(Fz.Show, v) return "ud:" .. (ok and r or "?? " .. tostring(r):match("[^\n]*"))
  else return (t == "nil" or t == "boolean") and tostring(v) or t end
end
Show = show
local function err(e) e = tostring(e) e = e:gsub("^t:%d+: ", ""):gsub("\r", "") return (e:match("[^\n]*")) end
function T(label, f, ...)
  Fz.Take()
  local r = table.pack(pcall(f, ...))
  local log = Fz.Take()
  local out = {}
  if r[1] then for i = 2, r.n do out[#out + 1] = show(r[i], 0) end else out[1] = "ERR " .. err(r[2]) end
  print(label .. "\t" .. table.concat(out, " | ") .. "\t" .. log)
end

-- What C#'s binder picks for the same call, printed as "O:label".
function Q(label, o, name, f)
  local ok, a = pcall(function() return table.pack(f()) end)
  if not ok or a.n > 3 then return end
  for i = 1, a.n do local t = type(a[i]) if t == "table" or t == "function" or t == "thread" then return end end
  local ok2, r = pcall(function() local n = a.n a.n = nil return Fz.Dyn(o, name, Fz.Arr(table.unpack(a, 1, n)), n) end)
  if ok2 and r ~= "" then print("O:" .. label .. "\t" .. tostring(r)) elseif not ok2 then print("O:" .. label .. "\tERR " .. tostring(r)) end
end
