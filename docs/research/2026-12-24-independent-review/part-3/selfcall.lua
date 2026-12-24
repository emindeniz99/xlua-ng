-- any C# function f: debug.setupvalue(f, 1, f) makes the trampoline call itself until the C stack ends
local f = mkfn("top")
debug.setupvalue(f, 1, f)
print(pcall(f))
