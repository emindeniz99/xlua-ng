local it = string.gmatch("a", "a")
for i = 1, 3 do debug.setupvalue(it, i, 7) end
print(pcall(it))
