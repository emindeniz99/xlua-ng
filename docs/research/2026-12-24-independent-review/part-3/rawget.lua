-- a class's __index closure reads its upvalue 2 (the static fields) with lua_rawget: any other value there is read as a table
local ci = gen_ci({}, {}, nil, {})
print(debug.setupvalue(ci, 2, 7))
print(pcall(ci, {}, "x"))
