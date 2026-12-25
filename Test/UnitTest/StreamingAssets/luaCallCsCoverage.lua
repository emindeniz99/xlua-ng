-- Tests for code the suite did not run before 2026-10-18 (Test/README.md,
-- "C# coverage"). Test types: Test/UnitTest/xLuaTest/LuaCallCS/CoverageForLuaCallCS.cs.
require("luaunit_compat")

CMyTestCaseLuaCallCSCoverage = TestCase:new()
function CMyTestCaseLuaCallCSCoverage:new(oo)
    local o = oo or {}
    setmetatable(o, self)
    self.__index = self
    return o
end

function CMyTestCaseLuaCallCSCoverage.SetUpTestCase(self) end
function CMyTestCaseLuaCallCSCoverage.TearDownTestCase(self) end
function CMyTestCaseLuaCallCSCoverage.SetUp(self) end
function CMyTestCaseLuaCallCSCoverage.TearDown(self) end

local function expectError(pattern, f, ...)
    local ok, err = pcall(f, ...)
    ASSERT_EQ(ok, false)
    ASSERT_TRUE(string.find(tostring(err), pattern, 1, true) ~= nil)
end

-- Delegates without a bridge, built from DelegateBridge's generic methods.
function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeFuncs(self)
    local Ref = CS.Coverage.Ref
    local s = CS.Coverage.NoBridge.Funcs(
        function() return Ref("f0") end,
        function(a) return Ref("f1" .. a.Name) end,
        function(a, b) return Ref(a.Name .. b.Name) end,
        function(a, b, c) return Ref(a.Name .. b.Name .. c.Name) end,
        function(a, b, c, d) return nil end)
    ASSERT_EQ(s, "f0,f1a,ab,abc,nil")
end

function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeActions(self)
    local seen = {}
    local s = CS.Coverage.NoBridge.Actions(
        function(a) seen[#seen + 1] = a.Name end,
        function(a, b) seen[#seen + 1] = a.Name .. b.Name end,
        function(a, b, c) seen[#seen + 1] = a.Name .. b.Name .. c.Name end,
        function(a, b, c, d) seen[#seen + 1] = a.Name .. b.Name .. c.Name .. d.Name end)
    ASSERT_EQ(s, "done")
    ASSERT_EQ(table.concat(seen, ","), "a,ab,abc,abcd")
end

function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeLuaError(self)
    local s = CS.Coverage.NoBridge.Throws(
        function(a) error("func failed") end,
        function(a) error("action failed") end)
    ASSERT_EQ(s, "func;action")
end

-- A value-type result works outside Unity only; Unity builds need the
-- delegate in CSharpCallLua (getCreatorUsingGeneric).
function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeValueResult(self)
    local f = function(a) return #a.Name end
    if CS.LuaTestCommon.IsXLuaGeneral() then
        ASSERT_EQ(CS.Coverage.NoBridge.ValueResult(f), 3)
    else
        expectError("CSharpCallLua", CS.Coverage.NoBridge.ValueResult, f)
    end
end

function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeValueParam(self)
    expectError("This type must add to CSharpCallLua: Coverage.NoBridgeValueParam",
        CS.Coverage.NoBridge.ValueParam, function(a) return nil end)
end

-- More than four parameters has no generic method either.
function CMyTestCaseLuaCallCSCoverage.CaseNoBridgeFiveParams(self)
    expectError("This type must add to CSharpCallLua: Coverage.NoBridgeFive",
        CS.Coverage.NoBridge.Five, function(a, b, c, d, e) return a end)
end

-- Members in a [DoNotGen] list: lazy reflection members in generated code.
function CMyTestCaseLuaCallCSCoverage.CaseLazyMembers(self)
    local Lazy = CS.Coverage.Lazy
    local o = Lazy()
    for _ = 1, 2 do
        ASSERT_EQ(o.Field, 1)
        ASSERT_EQ(o.Property, 3)
        ASSERT_EQ(Lazy.StaticField, 2)
        ASSERT_EQ(Lazy.StaticProperty, 4)
        ASSERT_EQ(o:Method(1), 2)
        ASSERT_EQ(Lazy.StaticMethod(3), 6)
    end
    o.Field = 5
    o.Property = 6
    Lazy.StaticField = 7
    Lazy.StaticProperty = 8
    ASSERT_EQ(o.Field, 5)
    ASSERT_EQ(o.Property, 6)
    ASSERT_EQ(Lazy.StaticField, 7)
    ASSERT_EQ(Lazy.StaticProperty, 8)
    Lazy.StaticField = 2
    Lazy.StaticProperty = 4
    local n = 0
    local f = function() n = n + 1 end
    o:Changed("+", f)
    Lazy.StaticChanged("+", f)
    ASSERT_EQ(o:Fire(), 2)
    ASSERT_EQ(n, 2)
    o:Changed("-", f)
    Lazy.StaticChanged("-", f)
    ASSERT_EQ(o:Fire(), 0)
    ASSERT_EQ(o:Generated(), 42)
    expectError("invalid", o.Changed, o, "*", f)
end

-- int[] in a [LuaCallCSharp] list (Coverage.ArrayTypeConfig): Generate Code
-- leaves array types out, and arrays keep the common array metatable, with
-- System.Array's members, in every mode.
function CMyTestCaseLuaCallCSCoverage.CaseListedArrayType(self)
    local Arrays = CS.Coverage.ListedArrays
    local a = Arrays.Make(3)
    ASSERT_EQ(a.Length, 3)
    a[0] = 4
    a[2] = 5
    ASSERT_EQ(a[0], 4)
    ASSERT_EQ(a:GetValue(2), 5)
    a[1] = 6
    ASSERT_EQ(Arrays.Sum(a), 15)
    ASSERT_EQ(a:GetLength(0), 3)
    ASSERT_EQ(a.Rank, 1)
    local b = a:Clone()
    b[0] = 0
    ASSERT_EQ(Arrays.Sum(b), 11)
    ASSERT_EQ(Arrays.Sum(a), 15)
    ASSERT_EQ(a:GetType():ToString(), "System.Int32[]")
end

-- Players read only the attribute forms of [BlackList]; the lists and filters of
-- static classes reach generated code only (XLUA_TEST_PLAYER_BLACKLIST runs the
-- players' rules outside Unity).
local function strictArguments()
    return CS.BridgeHardening.Defines.StrictArguments()
end

local function listsRead()
    return not CS.LuaTestCommon.PlayerBlackList()
end

-- [BlackList] on members and [assembly: BlackList] hide members of a type without
-- generated code in every build, players included (their reflection wrappers
-- applied no [BlackList] before).
function CMyTestCaseLuaCallCSCoverage.CaseBlackListAttributes(self)
    local T = CS.Coverage.AttributeListed
    local o = T()
    ASSERT_EQ(o.Visible, 1)
    ASSERT_EQ(o.AttributeHidden, nil)
    ASSERT_EQ(o.AttributeHiddenProperty, nil)
    ASSERT_EQ(o.AttributeHiddenMethod, nil)
    ASSERT_EQ(o.AssemblyHidden, nil)
    ASSERT_EQ(o:AssemblyHiddenMethod("s"), "string")
    local ok, r = pcall(o.AssemblyHiddenMethod, o, 1)
    ASSERT_TRUE(not ok or r == "string")
    local made, obj = pcall(T, 1)
    ASSERT_TRUE(not made or obj.Made ~= "int")
end

-- [BlackList] entries hide the same members in generated and emitted wrappers.
function CMyTestCaseLuaCallCSCoverage.CaseBlackList(self)
    if not listsRead() then return end
    local o = CS.Coverage.BlackListed()
    ASSERT_EQ(o.Visible, 1)
    ASSERT_EQ(o.Hidden, nil)
    ASSERT_EQ(o.HiddenMethod, nil)
    ASSERT_EQ(o:Overload(1), "int")
    -- Only Overload(int) is left, and a string that is not a number reads as 0.
    if strictArguments() then
        ASSERT_TRUE(string.find(select(2, pcall(o.Overload, o, "s")), "(number expected, got string)", 1, true) ~= nil)
    else
        ASSERT_EQ(o:Overload("s"), "int")
    end
end

-- A [BlackList] Func<MemberInfo, bool> filter hides the same members in
-- generated, emitted and reflection wrappers.
local function checkFiltered(T)
    local o = T()
    ASSERT_EQ(o.Visible, 1)
    ASSERT_EQ(o.HiddenField, nil)
    ASSERT_EQ(o.HiddenProperty, nil)
    ASSERT_EQ(o.HiddenMethod, nil)
    ASSERT_EQ(o.HiddenEvent, nil)
    ASSERT_EQ(o.HiddenExtension, nil)
    ASSERT_EQ(T.HiddenStatic, nil)
    ASSERT_EQ(T.HiddenStaticField, nil)
    ASSERT_EQ(o:Pick(1), "int")
    -- Pick(string) is gone; what Pick(int) makes of a string differs by mode.
    local ok, r = pcall(o.Pick, o, "s")
    ASSERT_TRUE(not ok or r ~= "string")
    ASSERT_EQ(T("s").Made, "string")
    -- So is the constructor that takes an int.
    local made, obj = pcall(T, 5)
    ASSERT_TRUE(not made or obj.Made ~= "int")
end

function CMyTestCaseLuaCallCSCoverage.CaseBlackListFilterGenerated(self)
    if not listsRead() then return end
    checkFiltered(CS.Coverage.Filtered)
end

function CMyTestCaseLuaCallCSCoverage.CaseBlackListFilterReflected(self)
    if not listsRead() then return end
    checkFiltered(CS.Coverage.FilteredReflected)
end

-- A [DoNotGen] method keeps the extension methods of its name.
function CMyTestCaseLuaCallCSCoverage.CaseDoNotGenExtension(self)
    local T = CS.Coverage.LazyExtended
    local o = T()
    for _ = 1, 2 do
        ASSERT_EQ(o:Method(1), "own:1")
        ASSERT_EQ(o:Method("x"), "ext:x")
        ASSERT_EQ(T.StaticName(2), "static:2")
        ASSERT_EQ(o:StaticName("y"), "ext:y")
        ASSERT_EQ(o:ExtensionOnly(), "ext")
        ASSERT_EQ(o:Generated(3), "own:3")
        ASSERT_EQ(o:Generated("z"), "ext:z")
    end
end

-- xlua.private_accessible keeps the overloads an extension method shares
-- with a public method.
-- XLUA_RESTRICT_PRIVATE_ACCESS without HOTFIX_ENABLE leaves out xlua.access and
-- xlua.private_accessible, XLUA_NO_LOAD_ASSEMBLY xlua.load_assembly
-- (luaBridgeHardening.lua checks both states).
local function noPrivateAccess()
    return CS.BridgeHardening.Defines.RestrictPrivateAccess() and not CS.BridgeHardening.Defines.HotfixEnabled()
end

function CMyTestCaseLuaCallCSCoverage.CasePrivateAccessibleExtension(self)
    if noPrivateAccess() then return end
    local T = CS.Coverage.PrivateExtended
    local o = T()
    ASSERT_EQ(o:Method(1), "own:1")
    ASSERT_EQ(o:Method("x"), "ext:x")
    xlua.private_accessible(T)
    ASSERT_EQ(o:Secret(), 7)
    ASSERT_EQ(o:Method(1), "own:1")
    ASSERT_EQ(o:Method("x"), "ext:x")
end

function CMyTestCaseLuaCallCSCoverage.CaseGetGenericMethod(self)
    local G = CS.Coverage.Generics
    local echo = xlua.get_generic_method(G, "Echo")
    ASSERT_VALUE_TYPE_GENERIC("Int32:5", echo(CS.System.Int32), 5)
    ASSERT_EQ(echo(CS.System.String)("s"), "String:s")
    ASSERT_VALUE_TYPE_GENERIC("Int64:7", xlua.get_generic_method(G, "Echo", 0)(CS.System.Int64), 7)
    ASSERT_EQ(xlua.get_generic_method(typeof(G), "Wrap")(CS.System.String)(G(), "x"), "g<String>x")
    ASSERT_VALUE_TYPE_GENERIC("Int32,String", xlua.get_generic_method(G, "Pair")(CS.System.Int32, CS.System.String), 1, "x")
    -- Without a generic method of the name: CaseGetGenericMethodMissing.
    expectError("xlua.get_generic_method, can not find c# type", xlua.get_generic_method, nil, "Echo")
    expectError("xlua.get_generic_method, #2 param need a string", xlua.get_generic_method, G, "")
    expectError("param #1 is not a type", echo, 1)
    expectError("xlua.get_generic_method", xlua.get_generic_method, G, "Echo", 5)
end

-- Each use of xlua.tofunction and of a generic method kept a wrapper until the
-- env closed, about 1 KB, also for the same method again and again.
function CMyTestCaseLuaCallCSCoverage.CaseMethodFunctionsAreKeptOnce(self)
    local G, C = CS.Coverage.Generics, CS.Coverage.MethodFunctions
    local echo = xlua.get_generic_method(G, "Echo")
    ASSERT_EQ(xlua.tofunction(typeof(C):GetMethod("Twice"))(4), 8)
    ASSERT_VALUE_TYPE_GENERIC("Int32:5", echo(CS.System.Int32), 5)
    ASSERT_EQ(echo(CS.System.String)("s"), "String:s")
    local before = C.Kept()
    for i = 1, 100 do
        ASSERT_EQ(xlua.tofunction(typeof(C):GetMethod("Twice"))(i), 2 * i)
        ASSERT_VALUE_TYPE_GENERIC("Int32:" .. i, echo(CS.System.Int32), i)
        ASSERT_EQ(echo(CS.System.String)("s"), "String:s")
    end
    ASSERT_EQ(C.Kept(), before)
    ASSERT_EQ(C.AfterACaster(), "s replaced")
end

-- A name without a generic method (a typo, a non-generic method, or in an
-- IL2CPP player one that stripping removed): with XLUA_RESTRICT_PRIVATE_ACCESS
-- (minimal) xlua.get_generic_method raises and names the type and the method,
-- rather than returning nil for a later "attempt to call a nil value"
-- (2026-10-29). Legacy still returns nil, as upstream did. The stripping hint
-- is only in IL2CPP players, which the host is not.
function CMyTestCaseLuaCallCSCoverage.CaseGetGenericMethodMissing(self)
    local G = CS.Coverage.Generics
    for _, name in ipairs({"Echoo", "NotGeneric"}) do
        if CS.BridgeHardening.Defines.RestrictPrivateAccess() then
            local ok, err = pcall(xlua.get_generic_method, G, name)
            ASSERT_EQ(ok, false)
            -- IL2CPP players append the stripping hint, so compare the start.
            local expected = "xlua.get_generic_method: Coverage.Generics has no public generic method '" .. name .. "'."
            local text = tostring(err)
            ASSERT_EQ(string.sub(text, 1, #expected), expected)
            local rest = string.sub(text, #expected + 1)
            ASSERT_TRUE(rest == "" or string.find(rest, "^ In an IL2CPP player, stripping may have removed it") ~= nil)
        else
            ASSERT_EQ(xlua.get_generic_method(G, name), nil)
        end
    end
end

-- The third argument picks one of several generic methods with the name; the
-- order is reflection's, so the case only checks that 0 and 1 differ.
function CMyTestCaseLuaCallCSCoverage.CaseGetGenericMethodIndex(self)
    local G = CS.Coverage.Generics
    local results = {}
    -- String: a reference type, which every IL2CPP player has shared code for.
    for i = 0, 1 do
        results[#results + 1] = xlua.get_generic_method(G, "Twin", i)(CS.System.String)("a", "b")
    end
    table.sort(results)
    ASSERT_EQ(table.concat(results, ","), "one,two")
    ASSERT_EQ(xlua.get_generic_method(G, "Twin", 1.0) ~= nil, true)
end

-- Generic methods whose type parameters all have a class constraint: the
-- reflection wrapper closes them over the constraint, in IL2CPP players too
-- since 2026-10-29 (upstream left generic method definitions out there, which
-- gave "invalid arguments to Coverage.Generics.Constrained"). No C# code calls
-- Generics.Constrained; IL2CPP's shared code for reference types runs it.
function CMyTestCaseLuaCallCSCoverage.CaseConstrainedGenericMethod(self)
    local r = CS.Coverage.Ref("r")
    ASSERT_EQ(CS.Coverage.Generics.Constrained(r), "Ref:r")
    ASSERT_EQ(CS.Coverage.GenGenerics.Constrained(r), "Ref:r")
end

function CMyTestCaseLuaCallCSCoverage.CaseToFunction(self)
    local f = xlua.tofunction(typeof(CS.Coverage.Probe):GetMethod("Twice"))
    ASSERT_EQ(f(21), 42)
    expectError("ToFunction: #1 argument must be a MethodBase", xlua.tofunction, 1)
end

-- Calling a delegate type builds a delegate from a Lua function.
function CMyTestCaseLuaCallCSCoverage.CaseDelegateConstructor(self)
    local d = CS.Coverage.IntFunc(function(x) return x + 1 end)
    ASSERT_EQ(d(1), 2)
    ASSERT_EQ(CS.Coverage.Probe.TypeName(d) ~= "null", true)
end

function CMyTestCaseLuaCallCSCoverage.CaseImportGenericType(self)
    local List = CS.System.Collections.Generic.List(CS.System.Int32)
    local l = List()
    l:Add(3)
    ASSERT_EQ(l.Count, 1)
    ASSERT_EQ(l[0], 3)
    local Dict = CS.System.Collections.Generic.Dictionary(CS.System.String, CS.Coverage.Ref)
    local d = Dict()
    d:Add("k", CS.Coverage.Ref("v"))
    local found, v = d:TryGetValue("k")
    ASSERT_EQ(found, true)
    ASSERT_EQ(v.Name, "v")
    ASSERT_EQ(xlua.import_generic_type("System.Collections.Generic.List<>", CS.System.Int32), typeof(List))
    ASSERT_EQ(xlua.import_generic_type("Coverage.NoSuchType", CS.System.Int32), nil)
    ASSERT_EQ(xlua.import_generic_type("Coverage.Ref", CS.System.Int32), nil)
    expectError("import generic type need at lease 2 arguments", xlua.import_generic_type, "System.Collections.Generic.List")
    expectError("param need a type", xlua.import_generic_type, "System.Collections.Generic.List", 1)
    expectError("No such type: Coverage.NoSuchGeneric", function() return CS.Coverage.NoSuchGeneric(CS.System.Int32) end)
end

-- xlua.typename: the name a type has in Lua, the name table entry of
-- generated bindings (the original name, also after an obfuscator renamed the
-- type) or Type.ToString(); the IntKey hotfix map is keyed by it.
function CMyTestCaseLuaCallCSCoverage.CaseTypeName(self)
    ASSERT_EQ(xlua.typename(CS.Coverage.Ref), "Coverage.Ref")
    ASSERT_EQ(xlua.typename(typeof(CS.Coverage.Ref)), "Coverage.Ref")
    ASSERT_EQ(xlua.typename("Coverage.Ref"), "Coverage.Ref")
    ASSERT_EQ(xlua.typename(CS.Coverage.Lazy), "Coverage.Lazy")
    local List = CS.System.Collections.Generic.List(CS.System.Int32)
    ASSERT_EQ(xlua.typename(List), "System.Collections.Generic.List`1[System.Int32]")
    ASSERT_EQ(xlua.typename(List), typeof(List):ToString())
    expectError("xlua.typename: #1 argument must be a C# type", xlua.typename, {})
    expectError("xlua.typename: #1 argument must be a C# type", xlua.typename, "Coverage.NoSuchType")
    expectError("xlua.typename: #1 argument must be a C# type", xlua.typename, 1)
end

function CMyTestCaseLuaCallCSCoverage.CaseLoadAssembly(self)
    if CS.BridgeHardening.Defines.NoLoadAssembly() then return end
    xlua.load_assembly(CS.Coverage.Probe.AssemblyName())
    ASSERT_EQ(CS.Coverage.Probe.Twice(2), 4)
    expectError("c# exception in xlua.load_assembly", xlua.load_assembly, "Coverage.NoSuchAssembly")
end

-- xlua.release drops the C# object behind a userdata.
function CMyTestCaseLuaCallCSCoverage.CaseRelease(self)
    local o = CS.Coverage.Probe.ReleaseTarget()
    ASSERT_EQ(o.Name, "released")
    xlua.release(o)
    ASSERT_EQ(pcall(function() return o.Name end), false)
    xlua.release(1)
    xlua.release({})
end

-- Enum & and | (Lua 5.3 and later; LuaJIT has no bitwise metamethods).
function CMyTestCaseLuaCallCSCoverage.CaseEnumBitwise(self)
    if not math.type then return end
    local band = load("local a, b = ... return a & b")
    local bor = load("local a, b = ... return a | b")
    local value = CS.Coverage.Probe.EnumValue
    local F = CS.Coverage.Flags
    local ab = bor(F.A, F.B)
    ASSERT_EQ(value(ab), "Flags:A, B")
    ASSERT_EQ(value(band(ab, F.B)), "Flags:B")
    ASSERT_EQ(value(band(ab, F.C)), "Flags:None")
    expectError("invalid argument for Enum BitwiseAnd", band, F.A, CS.Coverage.Other.X)
    expectError("invalid argument for Enum BitwiseOr", bor, F.A, CS.Coverage.Other.X)
    expectError("c# exception in Enum BitwiseAnd", band, F.A, 1)
    local S = CS.Coverage.Signed
    ASSERT_EQ(value(bor(S.Minus, S.One)), "Signed:-1")
    ASSERT_EQ(value(band(S.Minus, S.One)), "Signed:0")
end

-- An enum whose underlying type is ulong, with the top bit set.
function CMyTestCaseLuaCallCSCoverage.CaseEnumBitwiseULong(self)
    if not math.type then return end
    local band = load("local a, b = ... return a & b")
    local bor = load("local a, b = ... return a | b")
    local value = CS.Coverage.Probe.EnumValue
    local B = CS.Coverage.BigFlags
    local both = bor(B.Low, B.High)
    ASSERT_EQ(value(both), "BigFlags:Low, High")
    ASSERT_EQ(value(band(both, B.High)), "BigFlags:High")
end

-- The primitive array fast paths of ArrayIndexer and ArrayNewIndexer.
function CMyTestCaseLuaCallCSCoverage.CasePrimitiveArrays(self)
    local P = CS.Coverage.Probe
    local f = P.Floats()
    ASSERT_EQ(f[0], 1.5)
    f[1] = 4.25
    ASSERT_EQ(f[1], 4.25)
    ASSERT_EQ(f.Length, 2)
    local d = P.Doubles()
    ASSERT_EQ(d[0], 0.25)
    d[1] = 0.75
    ASSERT_EQ(d[1], 0.75)
    local b = P.Bools()
    ASSERT_EQ(b[0], true)
    b[1] = true
    ASSERT_EQ(b[1], true)
    local l = P.Longs()
    ASSERT_EQ(tostring(l[0]), "9223372036854775807")
    l[1] = 5
    ASSERT_EQ(tostring(l[1]), "5")
    local u = P.ULongs()
    ASSERT_EQ(tostring(u[0]), ULONG_TOSTRING("1"))
    u[0] = 6
    ASSERT_EQ(tostring(u[0]), ULONG_TOSTRING("6"))
    local sb = P.SBytes()
    ASSERT_EQ(sb[0], -128)
    sb[1] = -1
    ASSERT_EQ(sb[1], -1)
    local s = P.Shorts()
    ASSERT_EQ(s[0], -32768)
    s[1] = 12
    ASSERT_EQ(s[1], 12)
    local us = P.UShorts()
    ASSERT_EQ(us[1], 65535)
    us[0] = 7
    ASSERT_EQ(us[0], 7)
    local c = P.Chars()
    ASSERT_EQ(c[0], 97)
    c[1] = 98
    ASSERT_EQ(c[1], 98)
    local ui = P.UInts()
    ASSERT_EQ(ui[1], 4294967295)
    ui[0] = 3000000000
    ASSERT_EQ(ui[0], 3000000000)
    local p = P.Pointers()
    ASSERT_EQ(P.PointerValue(p[0]), 1)
    p[1] = P.Pointer(9)
    ASSERT_EQ(P.PointerValue(p[1]), 9)
    local dec = P.Decimals()
    ASSERT_EQ(P.TypeName(dec[0]), "Decimal:1.25")
    dec[1] = 3.5
    ASSERT_EQ(P.TypeName(dec[1]), "Decimal:3.5")
    dec[1] = dec[0]
    ASSERT_EQ(P.TypeName(dec[1]), "Decimal:1.25")
    local str = P.Strings()
    ASSERT_EQ(str[0], "x")
    str[1] = "w"
    ASSERT_EQ(str[1], "w")
    expectError("index out of range", function() return f[2] end)
    expectError("index out of range", function() f[2] = 1 end)
end

-- Arrays of a GCOptimize struct.
function CMyTestCaseLuaCallCSCoverage.CaseStructArrays(self)
    local a = CS.Coverage.Probe.PackedPoints()
    ASSERT_EQ(a[0].X, 1)
    ASSERT_EQ(a[1].Y, 4)
    a[1] = a[0]
    ASSERT_EQ(a[1].X, 1)
    a[0] = {X = 7, Y = 8}
    ASSERT_EQ(a[0].X, 7)
    ASSERT_EQ(a[0].Y, 8)
end

-- A table converted to a packable GCOptimize struct: with generated bindings,
-- a parameter, LuaTable.Cast and Get, and list and dictionary elements all use
-- the generated reader, which also sets the [AdditionalProperties] property Y
-- (owner decision 2026-10-28; Cast and the elements filled public fields by
-- reflection before). Without generated bindings reflection sets only X.
function CMyTestCaseLuaCallCSCoverage.CaseGCOptimizeReaderEverywhere(self)
    local api = CS.Coverage.PropertyPointApi
    local t = {X = 1, Y = 2}
    local expected = api.Generated() and 12 or 10
    ASSERT_EQ(api.Param(t), expected)
    ASSERT_EQ(api.Cast(t), expected)
    ASSERT_EQ(api.Get({v = t}), expected)
    ASSERT_EQ(api.ListElement({t}), expected)
    ASSERT_EQ(api.DictionaryValue({k = t}), expected)
end

-- Lua tables passed for primitive array parameters.
function CMyTestCaseLuaCallCSCoverage.CaseTablesToPrimitiveArrays(self)
    ASSERT_EQ(CS.Coverage.Probe.Join({1.5}, {0.25}, {true}, {7}, {8}, {-1}, {-2}, {3}, {65}, {4}, {"s"}),
        "1.5|0.25|True|7|8|-1|-2|3|A|4|s")
end

-- xlua.access reads and writes private fields and properties.
function CMyTestCaseLuaCallCSCoverage.CaseXLuaAccess(self)
    if noPrivateAccess() then return end
    local A = CS.Coverage.Access
    local o = A()
    ASSERT_EQ(xlua.access(o, "secret"), 1)
    xlua.access(o, "secret", 2)
    ASSERT_EQ(xlua.access(o, "secret"), 2)
    ASSERT_EQ(xlua.access(A, "staticSecret"), "s")
    ASSERT_EQ(xlua.access("Coverage.Access", "staticSecret"), "s")
    xlua.access(o, "Prop", 5)
    ASSERT_EQ(xlua.access(o, "Prop"), 5)
    xlua.access(A, "StaticProp", 6)
    ASSERT_EQ(xlua.access(typeof(A), "StaticProp"), 6)
    xlua.access(A, "StaticProp", 0)
    expectError("xlua.access, no field missing", xlua.access, o, "missing")
    expectError("xlua.access, no field missing", xlua.access, o, "missing", 1)
    expectError("xlua.access, can not find c# type", xlua.access, 1, "secret")
    expectError("xlua.access, can not find c# type", xlua.access, {}, "secret")
    local released = A()
    xlua.release(released)
    expectError("xlua.access, #1 parameter must a type/c# object/string", xlua.access, released, "secret")
end

-- Generic type names in the reflection form (ObjectTranslator.FindType).
function CMyTestCaseLuaCallCSCoverage.CaseImportTypeGenericName(self)
    ASSERT_EQ(xlua.import_type("System.Collections.Generic.Dictionary`2[System.String,Coverage.Ref]"), true)
    ASSERT_EQ(xlua.import_type("System.Collections.Generic.List`1[Coverage.NoSuchType]"), nil)
end

-- A DelegateBridge parameter: the bridge of the Lua function, made once.
function CMyTestCaseLuaCallCSCoverage.CaseDelegateBridgeParameter(self)
    local f = function() end
    ASSERT_EQ(CS.Coverage.Probe.IsBridge(f), true)
    ASSERT_EQ(CS.Coverage.Probe.IsBridge(f), true)
end

-- XLua.Cast.* wrap a number so that C# sees the named type.
function CMyTestCaseLuaCallCSCoverage.CaseXLuaCast(self)
    local X = CS.XLua.Cast
    local name = CS.Coverage.Probe.TypeName
    ASSERT_EQ(name(X.Byte(1)), "Byte:1")
    ASSERT_EQ(name(X.SByte(-1)), "SByte:-1")
    ASSERT_EQ(name(X.Char(65)), "Char:A")
    ASSERT_EQ(name(X.Int16(-2)), "Int16:-2")
    ASSERT_EQ(name(X.UInt16(3)), "UInt16:3")
    ASSERT_EQ(name(X.Int32(4)), "Int32:4")
    ASSERT_EQ(name(X.UInt32(5)), "UInt32:5")
    ASSERT_EQ(name(X.Int64(6)), "Int64:6")
    ASSERT_EQ(name(X.UInt64(7)), "UInt64:7")
    ASSERT_EQ(name(X.Float(1.5)), "Single:1.5")
end

-- Overloads that only the checker of the parameter type tells apart.
function CMyTestCaseLuaCallCSCoverage.CaseCheckers(self)
    local K = CS.Coverage.Checks
    ASSERT_EQ(K.Table({}), "table")
    ASSERT_EQ(K.Table("s"), "string")
    ASSERT_EQ(K.Function(function() end), "function")
    ASSERT_EQ(K.Function("s"), "string")
    ASSERT_EQ(K.Decimal(1.5), "decimal:1.5")
    ASSERT_EQ(K.Decimal(CS.Coverage.Probe.Decimals()[0]), "decimal:1.25")
    ASSERT_EQ(K.Decimal("s"), "string")
    ASSERT_EQ(K.Pointer(CS.Coverage.Probe.Pointer(3)), "pointer:3")
    ASSERT_EQ(K.Pointer("s"), "string")
    ASSERT_EQ(K.ULong(5), "ulong:5")
    ASSERT_EQ(K.ULong("s"), "string")
end

-- Default parameter values of several types.
function CMyTestCaseLuaCallCSCoverage.CaseDefaultValues(self)
    local D = CS.Coverage.Defaults
    ASSERT_EQ(D.All(1), "1|7|1.5|2.5|0|null|x|9|0.25|B")
    ASSERT_EQ(D.All(1, 8), "1|8|1.5|2.5|0|null|x|9|0.25|B")
    ASSERT_EQ(D.All(1, 8, 2.5, 3, CS.Coverage.Point(4, 5), "s"), "1|8|2.5|3|4|s|x|9|0.25|B")
end

-- A Lua table as an interface with an indexer, an event and a params method.
function CMyTestCaseLuaCallCSCoverage.CaseInterfaceIndexerEventParams(self)
    local store = {}
    local events = 0
    local t = {
        get_Item = function(self, i) return store[i] or 0 end,
        set_Item = function(self, i, v) store[i] = v end,
        add_Changed = function(self, d) events = events + 1 end,
        remove_Changed = function(self, d) events = events + 10 end,
        Count = 3,
        Sum = function(self, ...)
            local s = 0
            for _, v in ipairs({...}) do s = s + v end
            return s
        end,
    }
    ASSERT_EQ(CS.Coverage.Probe.Pick(t), "20,3,6")
    ASSERT_EQ(events, 11)
end

-- Lua results converted to narrow integer types; ref decimal, string and struct.
function CMyTestCaseLuaCallCSCoverage.CaseNarrowResultsAndRefs(self)
    local r = CS.Coverage.Probe.Narrow(
        function(d, s, p)
            p.X = 5
            return -7, d, s .. "!", p
        end,
        function() return 255 end,
        function() return 66 end,
        function() return -3 end,
        function() return 65535 end)
    ASSERT_EQ(r, "-7|1.5|in!|5,2|255|B|-3|65535")
end

function CMyTestCaseLuaCallCSCoverage.CaseParamsDelegate(self)
    ASSERT_EQ(CS.Coverage.Probe.Variadic(function(head, ...)
        return select("#", ...) * 10 + #head
    end), 34)
end

-- A handler added to a struct's instance event from Lua stays in the Lua value and
-- runs when the event is raised through it, in every binding mode. The emitted and
-- generated wrappers added it to a copy, so it never ran; reflection kept it.
function CMyTestCaseLuaCallCSCoverage.CaseStructEvent(self)
    for _, T in ipairs({CS.Coverage.EventStruct, CS.Coverage.GenEventStruct}) do
        local s = T()
        local ran = 0
        local function handler() ran = ran + 1 end
        s:Changed("+", handler)
        ASSERT_EQ(s:Fire(), 1)
        ASSERT_EQ(ran, 1)
        s:Changed("+", handler)
        ASSERT_EQ(s:Fire(), 1)
        ASSERT_EQ(ran, 3)
        s:Changed("-", handler)
        s:Changed("-", handler)
        ASSERT_EQ(s:Fire(), 0)
        ASSERT_EQ(ran, 3)
    end
    -- holder.Inner is a copy, as in C#: the handler stays in Lua's copy until it is
    -- assigned back.
    local holder = CS.Coverage.EventStructHolder()
    local inner = holder.Inner
    local ran = 0
    inner:Changed("+", function() ran = ran + 1 end)
    ASSERT_EQ(holder:FireInner(), 0)
    ASSERT_EQ(inner:Fire(), 1)
    holder.Inner = inner
    ASSERT_EQ(holder:FireInner(), 1)
    ASSERT_EQ(ran, 2)
end

-- The C# side of the API; each check throws on a failure.
function CMyTestCaseLuaCallCSCoverage.CaseLuaTableApi(self)
    CS.Coverage.CSharpApi.LuaTableApi()
end

function CMyTestCaseLuaCallCSCoverage.CaseNilToValueTypeKeepsStack(self)
    ASSERT_EQ(CS.Coverage.CSharpApi.NilToValueTypeKeepsStack(),
        (string.gsub("can not assign nil to int: the table has no value for 'missing'HINT;"
            .. "can not assign nil to double: the table has no value for 'inner.missing'HINT", "HINT", ". Check the name and that the Lua code"
            .. " that sets it has run; if it may be missing, use ContainsKey first or read it as object")))
end

function CMyTestCaseLuaCallCSCoverage.CaseFailedCastKeepsStack(self)
    CS.Coverage.CSharpApi.FailedCastKeepsStack()
end

function CMyTestCaseLuaCallCSCoverage.CaseFriendlyTypeNames(self)
    ASSERT_EQ(CS.Coverage.CSharpApi.FriendlyNames(),
        "int;short;byte;bool;long;float;double;decimal;System.Collections.Generic.KeyValuePair<int, string>;Coverage.Point")
end

function CMyTestCaseLuaCallCSCoverage.CaseNarrowValuesFromLua(self)
    CS.Coverage.CSharpApi.NarrowValues()
end

-- LuaTable reads and writes raw where no metamethod runs, through lua_pcall otherwise (2026-10-30).
function CMyTestCaseLuaCallCSCoverage.CaseLuaTableRawPaths(self)
    CS.Coverage.CSharpApi.LuaTableRawPaths()
end

-- LuaTable.Get of a number or a boolean converts and pops the value in its native call; the same values and
-- exceptions as GetInPath, which reads through ObjectTranslator.Get, and ContainsKey (2026-10-31).
function CMyTestCaseLuaCallCSCoverage.CaseLuaTableNumberReads(self)
    CS.Coverage.CSharpApi.LuaTableNumberReads()
end

-- The casters, checkers and get and push functions a translator keeps per type follow later registrations.
function CMyTestCaseLuaCallCSCoverage.CaseTypeOpsFollowRegistrations(self)
    CS.Coverage.CSharpApi.TypeOpsFollowRegistrations()
end

-- Four threads with a LuaEnv each, which share nothing.
function CMyTestCaseLuaCallCSCoverage.CaseEnvPerThread(self)
    ASSERT_EQ(CS.Coverage.CSharpApi.EnvPerThread(4, 3, 700), "")
end

-- Two threads dispose an env each at the same time.
function CMyTestCaseLuaCallCSCoverage.CaseDisposeOnTwoThreads(self)
    ASSERT_EQ(CS.Coverage.CSharpApi.DisposeOnTwoThreads(), "")
end

-- A __gc that passes strings to C# runs while C# passes one to Lua: LuaJIT
-- collects before it copies the bytes of a string it is given.
function CMyTestCaseLuaCallCSCoverage.CaseStringsAndFinalizers(self)
    ASSERT_EQ(CS.Coverage.CSharpApi.StringsAndFinalizers(), "")
end

-- Numbers and booleans cross to native code together: the same values, errors
-- and stack as one by one, from C# and from Lua.
function CMyTestCaseLuaCallCSCoverage.CaseScalarCalls(self)
    CS.Coverage.CSharpApi.ScalarCalls()

    local T = CS.Coverage.ScalarTarget
    local o = T()
    ASSERT_EQ(o:Mix(1, 2.5, true), "1|2.5|True")
    if not strictArguments() then
        ASSERT_EQ(o:Mix(3.0, "0.5", nil), "3|0.5|False")
        ASSERT_EQ(o:Mix(), "0|0|False")
        ASSERT_EQ(o:Mix("7", {}, 0), "7|0|True")
    end
    ASSERT_EQ(o:One(7), "7")
    ASSERT_EQ(o:Four(1, 2, 3, 4), "1|2|3|4")
    ASSERT_EQ(T.Sum(2^40, 0.5, 65), "1099511627776|0.5|65")
    o.Rate = 0.25
    ASSERT_EQ(o.Rate, 0.25)
    if not strictArguments() then
        o.Rate = nil
        ASSERT_EQ(o.Rate, 0.0)
        o.On = 1
        ASSERT_EQ(o.On, true)
    end
    o.Tiny = -5
    ASSERT_EQ(o.Tiny, -5)
    o.Big = 12
    ASSERT_EQ(tostring(o.Big), ULONG_TOSTRING("12"))

    local function raises(text, f, ...)
        local ok, e = pcall(f, ...)
        ASSERT_EQ(ok, false)
        ASSERT_TRUE(string.find(tostring(e), text, 1, true) ~= nil)
    end
    local no = "(number has no integer representation)"
    raises("bad argument #1 to 'Mix' " .. no, function() local r = o:Mix(1.5, 2, true) return r end)
    raises("bad argument #3 to 'Sum' " .. no, function() local r = T.Sum(1, 2, 0/0) return r end)
    raises("number has no integer representation", function() o.Tiny = 0.5 end)
    -- The error of self comes before the one of an argument.
    ASSERT_EQ(pcall(o.Mix, CS.Coverage.Shapes(), 1.5, 2, true), false)
    ASSERT_EQ(pcall(o.Mix, nil, 1, 2, true), false)
    ASSERT_EQ(pcall(o.Mix, 5, 1, 2, true), false)
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaFunctionApi(self)
    CS.Coverage.CSharpApi.LuaFunctionApi()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaBaseEquality(self)
    CS.Coverage.CSharpApi.LuaBaseEquality()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaEnvGcApi(self)
    CS.Coverage.CSharpApi.LuaEnvGcApi()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaEnvAlias(self)
    CS.Coverage.CSharpApi.Alias()
end

function CMyTestCaseLuaCallCSCoverage.CaseNarrowConversions(self)
    CS.Coverage.CSharpApi.NarrowConversions()
end

function CMyTestCaseLuaCallCSCoverage.CaseObjectPool(self)
    CS.Coverage.CSharpApi.ObjectPoolApi()
end

-- LuaEnv(LuaOptions): memory limit, overdraft, error reserve, hash seed (LuaOptionsForLuaCallCS.cs).
function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsBasics(self)
    CS.Coverage.LuaOptionsApi.Basics()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsMemoryLimit(self)
    CS.Coverage.LuaOptionsApi.MemoryLimit()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsOverdraft(self)
    CS.Coverage.LuaOptionsApi.Overdraft()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsErrorReserve(self)
    CS.Coverage.LuaOptionsApi.ErrorReserve()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsHashSeed(self)
    CS.Coverage.LuaOptionsApi.HashSeed()
end

-- LuaOptions.Libraries: the libraries a LuaEnv opens, the reduced debug and package (LuaOptionsForLuaCallCS.cs).
function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsLibraries(self)
    CS.Coverage.LuaOptionsApi.Libraries()
end

-- LuaEnv(LuaOptions): instruction and time limits, Interrupt, the C budget (LuaOptionsForLuaCallCS.cs).
function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsLimitsBasics(self)
    CS.Coverage.LuaOptionsApi.LimitsBasics()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsInstructionLimit(self)
    CS.Coverage.LuaOptionsApi.InstructionLimit()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsTimeLimit(self)
    CS.Coverage.LuaOptionsApi.TimeLimit()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsLimitsWhileClosing(self)
    CS.Coverage.LuaOptionsApi.LimitsWhileClosing()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsInterrupt(self)
    CS.Coverage.LuaOptionsApi.Interrupt()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsInterruptWithoutLimits(self)
    CS.Coverage.LuaOptionsApi.InterruptWithoutLimits()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsCBudget(self)
    CS.Coverage.LuaOptionsApi.CBudget()
end

function CMyTestCaseLuaCallCSCoverage.CaseLuaOptionsStopAfterLastInstruction(self)
    CS.Coverage.LuaOptionsApi.StopAfterLastInstruction()
end

-- LuaEnv calls that fail or come at an unusual time (LifetimeForLuaCallCS.cs).
function CMyTestCaseLuaCallCSCoverage.CaseLifetimeFailedPushes(self)
    CS.Coverage.Lifetime.FailedPushes()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeDisposeInForEach(self)
    CS.Coverage.Lifetime.DisposeInForEach()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeLengthErrorInCoroutine(self)
    CS.Coverage.Lifetime.LengthErrorInCoroutine()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeInterruptedRegistration(self)
    if not debug.sethook then return end -- a player of the minimal preset: debug.traceback only
    CS.Coverage.Lifetime.InterruptedRegistration()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeMemoryLimitOutsideCalls(self)
    CS.Coverage.Lifetime.MemoryLimitOutsideCalls()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeStoppedGet(self)
    CS.Coverage.Lifetime.StoppedGet()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeCyclicTables(self)
    CS.Coverage.Lifetime.CyclicTables()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeNestedTables(self)
    CS.Coverage.Lifetime.NestedTables()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeRecursionThroughCoroutines(self)
    CS.Coverage.Lifetime.RecursionThroughCoroutines()
end

function CMyTestCaseLuaCallCSCoverage.CaseLifetimeSharedEnv(self)
    CS.Coverage.Lifetime.SharedEnv()
end

-- Overloads whose defaulted calls are ambiguous in C# (Unity 6000.6's
-- PhysicsScene2D.GetRayIntersection); generated wrappers write the defaults out.
function CMyTestCaseLuaCallCSCoverage.CaseAmbiguousDefaultsMethod(self)
    local o = CS.Coverage.AmbiguousDefaults("n")
    local p = CS.Coverage.Point(1, 2)
    local r = o:Ray(p, 2.5)
    ASSERT_TRUE(r == "hit:-5" or r == "hit:-5:Temp")
    r = o:Ray(p, 2.5, 9)
    ASSERT_TRUE(r == "hit:9" or r == "hit:9:Temp")
    ASSERT_EQ(o:Ray(p, 2.5, 9, CS.Coverage.Allocation.Persistent), "hit:9:Persistent")
end

function CMyTestCaseLuaCallCSCoverage.CaseAmbiguousDefaultsConstructor(self)
    local k = CS.Coverage.AmbiguousDefaults("n").Kind
    ASSERT_TRUE(k == "ctor:n:1" or k == "ctor:n:1:Temp")
    k = CS.Coverage.AmbiguousDefaults("n", 3).Kind
    ASSERT_TRUE(k == "ctor:n:3" or k == "ctor:n:3:Temp")
    ASSERT_EQ(CS.Coverage.AmbiguousDefaults("n", 3, CS.Coverage.Allocation.None).Kind, "ctor:n:3:None")
end

function CMyTestCaseLuaCallCSCoverage.CaseAmbiguousDefaultsConstants(self)
    local expected = "1|3|-2|-300|65000|4000000000|-9223372036854775808|18446744073709551615|1.5|inf|2.5|120|true|q\"\\\n\u{e9}|null|null|0,0|7|Persistent|Minus"
    local r = CS.Coverage.AmbiguousDefaults.Mixed(1)
    ASSERT_TRUE(r == expected or r == expected .. "|extra=false")
    r = CS.Coverage.AmbiguousDefaults.Mixed(1, 4)
    local expected4 = expected:gsub("^1|3|", "1|4|")
    ASSERT_TRUE(r == expected4 or r == expected4 .. "|extra=false")
end

-- Interface bridges (Coverage.IBridgeShape): emitted in the reflection suite
-- (CodeEmit.EmitInterfaceImpl), generated in the generated-code suites.
-- Members of inherited interfaces, params, indexers (get_Item and set_Item),
-- events (add_<name> and remove_<name>), out and ref values.
local function bridgeShape(name, w, h)
    local store, changed, ticked = {}, {}, {}
    local shape = { Id = 42, Name = name, ReadOnly = 5, w = w, h = h }
    function shape:Area() return self.w * self.h end
    function shape:Describe(prefix) return prefix .. self.Name end
    function shape:Scale(x) return x * 2 end
    function shape:Join(separator, ...) return "[" .. table.concat({...}, separator) .. "]" end
    function shape:Wrap(r) return CS.Coverage.Ref(r.Name .. "!") end
    function shape:Move(p, dx)
        p.X = p.X + dx
        return p
    end
    function shape:Fail() error("shape failed") end
    function shape:get_Item(k)
        if type(k) == "number" then return store[k] or 0 end
        return "key:" .. k
    end
    function shape:set_Item(i, v) store[i] = v end
    local function remove(list, d)
        for i = #list, 1, -1 do
            if list[i] == d then table.remove(list, i) end
        end
    end
    function shape:add_Changed(d) changed[#changed + 1] = d end
    function shape:remove_Changed(d) remove(changed, d) end
    function shape:add_Ticked(d) ticked[#ticked + 1] = d end
    function shape:remove_Ticked(d) remove(ticked, d) end
    function shape:Reset()
        for _, d in ipairs(changed) do d("reset", #changed + #ticked) end
        for _, d in ipairs(ticked) do d() end
    end
    function shape:Split(v, acc) return math.floor(v / 2), acc + v end
    function shape:TryGet(key)
        if key == "a" then return true, "A" end
        return false, nil
    end
    function shape:Swap(a, b) return 2, b, a end
    function shape:Fill() return { X = 3, Y = 4 } end
    return shape
end

function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeMembers(self)
    local s = bridgeShape("sq", 3, 4)
    s.Next = bridgeShape("next", 2, 5)
    ASSERT_EQ(CS.Coverage.Bridges.Members(s),
        "12,d:sq,s:sq,42,2199023255558,[a-b-c],[],r!,4:2,renamed,5,next:10,30,key:k,error")
    ASSERT_EQ(s.Name, "renamed")
    ASSERT_EQ(s.WriteOnly, 7)
end

function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeOutRef(self)
    ASSERT_EQ(CS.Coverage.Bridges.OutRef(bridgeShape("o", 1, 1)), "4:14,True:A,False:null,2:yx,3:4")
end

function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeEvents(self)
    ASSERT_EQ(CS.Coverage.Bridges.Events(bridgeShape("e", 1, 1)), "reset=2,tick,tick")
end

-- A table without the function an interface member calls (Area nil, Reset a
-- number, get_Item and add_Ticked nil): "no such function <name>" from every
-- bridge; emitted ones raised "attempt to call a nil value" before 2026-10-19.
function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeMissingFunction(self)
    local s = bridgeShape("m", 1, 1)
    s.Area = nil
    s.Reset = 5
    s.get_Item = nil
    s.add_Ticked = nil
    ASSERT_EQ(CS.Coverage.Bridges.Missing(s),
        "no such function Area,no such function Reset,no such function get_Item,no such function add_Ticked")
end

-- An interface with a generic method cannot be bridged (Coverage.IBridgeGeneric):
-- the emitted bridge names the method instead of failing to load. "" when
-- the build emits no bridges.
function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeGenericMethod(self)
    local r = CS.Coverage.Bridges.Generic({ Plain = function() return 1 end })
    if r ~= "" then
        ASSERT_EQ(r, "InvalidCastException: Coverage.IBridgeGeneric cannot be bridged to Lua: "
            .. "'Echo' is a generic method, which an interface bridge cannot implement")
    end
end

-- One env's delegate and interface bridges called from four threads at once
-- (THREAD_SAFE or HOTFIX_ENABLE; one after another without them): the
-- bridges lock the env. The emitted ones (reflection suite) took no lock
-- before 2026-10-19. Coverage.Bridges.Threads.
function CMyTestCaseLuaCallCSCoverage.CaseBridgesOnThreads(self)
    local kinds = CS.Upstream.EmitCache.Expected() == 1 and "emitted,emitted;" or "generated,generated;"
    ASSERT_EQ(CS.Coverage.Bridges.Threads(4, 3000), kinds)
end

-- Four envs on four threads call C# with an object argument while a fifth
-- thread creates and disposes envs (THREAD_SAFE or HOTFIX_ENABLE; one after
-- another without them): each call finds its own env's translator, which
-- ObjectTranslatorPool.Find reads without a lock since 2026-10-28.
-- Coverage.Bridges.PoolThreads.
function CMyTestCaseLuaCallCSCoverage.CaseTranslatorLookupOnThreads(self)
    ASSERT_EQ(CS.Coverage.Bridges.PoolThreads(4, 20000), "")
end

-- Ordinary methods named like accessors, an indexer renamed with
-- [IndexerName] (Lua gets its accessor's name) and a plain property called
-- Item (Coverage.IBridgeNames).
function CMyTestCaseLuaCallCSCoverage.CaseInterfaceBridgeNames(self)
    local t = { raw = 0, Item = 1 }
    function t:get_Raw() return self.raw end
    function t:set_Raw(v) self.raw = v end
    function t:add_One(v) return v + 1 end
    function t:remove_One(v) return v - 1 end
    function t:get_At(i) return "at" .. i end
    function t:get_Item() error("get_Item called for the property Item") end
    ASSERT_EQ(CS.Coverage.Bridges.Names(t), "4,2,0,at3,6")
    ASSERT_EQ(t.Item, 6)
end

-- Types configured only by lists of several types (Coverage.MultiTypeConfig),
-- which the source generator build reads as [assembly: X(typeof(A), typeof(B))].
function CMyTestCaseLuaCallCSCoverage.CaseMultiTypeLists(self)
    local B = CS.Coverage.MultiListedB
    local a = CS.Coverage.MultiListedA(21)
    ASSERT_EQ(a:Twice(), 42)
    ASSERT_EQ(B.Join("x", 3), "x3")
    ASSERT_EQ(B.Call(function(n) return n + 1 end, 4), 5)
    ASSERT_EQ(B.Ask({ Answer = function(self, n) return n * 3 end }, 5), 15)
    local v = B.MakeVec(1.5, 2.5)
    ASSERT_EQ(v.x, 1.5)
    ASSERT_EQ(v.y, 2.5)
    ASSERT_EQ(B.SumVec(v), 4)
    ASSERT_EQ(B.SumVec({ x = 1, y = 2 }), 3)
    local p = B.Swap({ a = 3, b = 4 })
    ASSERT_EQ(p.a, 4)
    ASSERT_EQ(p.b, 3)
    ASSERT_EQ(CS.Coverage.MultiReflected.Name(), "reflected")
    ASSERT_EQ(CS.Coverage.MultiReflectedToo().Field, 3)
end

-- Configuration only in [assembly: CSharpCallLua], [assembly: LuaCallCSharp]
-- and [assembly: BlackList] (Coverage.IAssemblyConfigured and the types after
-- it), with no list: the emitted interface bridge, the extension method and
-- the black-listed member of a reflected type follow those forms in every
-- binding mode.
function CMyTestCaseLuaCallCSCoverage.CaseAssemblyLevelConfig(self)
    local E = CS.Coverage.AssemblyConfiguredExtensions
    ASSERT_EQ(E.Ask({ Answer = function(self, n) return n * 4 end }, 5), 20)
    local t = CS.Coverage.AssemblyConfiguredTarget()
    ASSERT_EQ(t:Plus(2), 3)
    ASSERT_EQ(t.Hidden, nil)
end

-- Binding-mode parity (2026-10-28). Coverage.Parity has [LuaCallCSharp]
-- (generated wrappers in the source generator's passes, emitted ones in the
-- reflection pass); Coverage.ParityReflected is the same class without
-- configuration (reflection wrappers in the source generator's passes,
-- emitted ones in the reflection pass). Each case runs the same calls on
-- both, the configured one first, and checks the results and error texts,
-- which are the same in every binding mode. The ParityReflected half needs
-- reflection (needs_reflection.lua).
local parityTypes = {"Parity", "ParityReflected"}

-- What the error of an event without a handler ends with.
local function addRemove(call)
    return " Add a handler with " .. call .. "('+', handler) and remove it with " .. call .. "('-', handler)"
end

local function errorOf(f, ...)
    local ok, err = pcall(f, ...)
    ASSERT_EQ(ok, false)
    return tostring(err)
end

local function expectErrorText(text, f, ...)
    local err = errorOf(f, ...)
    ASSERT_TRUE(string.find(err, text, 1, true) ~= nil)
end

-- [BlackList] on an operator (and an entry with its parameter types) leaves it
-- out, also in generated code; a binary operator checks its operands in every
-- mode, so a number is not passed as null.
function CMyTestCaseLuaCallCSCoverage.CaseParityOperators(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local a, b = T(6), T(3)
        ASSERT_EQ((a + b).Value, 9)
        ASSERT_EQ((-a).Value, -6)
        ASSERT_EQ((a * b).Value, 18)
        expectErrorText("attempt to perform arithmetic", function() return a - b end)
        expectErrorText("invalid arguments to right hand of * operator, need Coverage." .. name .. "! got number", function() return a * 2 end)
        expectErrorText("invalid arguments to right hand of + operator, need Coverage." .. name .. "!", function() return a + 1 end)
        expectErrorText("invalid arguments to left hand of + operator, need Coverage." .. name .. "! got number", function() return 1 + a end)
        expectErrorText("need Coverage." .. name .. "! got boolean", function() return a + true end)
        ASSERT_EQ(a < b, false)
        ASSERT_EQ(a > b, true)
    end
end

-- [BlackList] and [Obsolete] on an indexer or one of its accessors, an
-- indexer with a private setter, a string-keyed indexer (get_Item and
-- set_Item) and an indexer with two keys, which Lua's t[k] cannot call.
function CMyTestCaseLuaCallCSCoverage.CaseParityIndexers(self)
    for _, name in ipairs(parityTypes) do
        local listed = CS.Coverage[name .. "ListedIndexer"]()
        ASSERT_EQ(listed[1], nil)
        expectErrorText("cannot set 1, no such field", function() listed[1] = 2 end)
        local getter = CS.Coverage[name .. "ListedGetter"]()
        ASSERT_EQ(getter[1], nil)
        getter[1] = 5
        ASSERT_EQ(getter.Last, 5)
        local private = CS.Coverage[name .. "PrivateSetIndexer"]()
        ASSERT_EQ(private[1], 2)
        expectErrorText("cannot set 1, no such field", function() private[1] = 5 end)
        ASSERT_EQ(private.Last, 0)
        local strings = CS.Coverage[name .. "ListedStringIndexer"]()
        ASSERT_EQ(strings.get_Item, nil)
        ASSERT_EQ(strings.set_Item, nil)
        ASSERT_EQ(strings.Other, 1)
        -- Parity has this[int, int] and this[double]: o[1] reaches the second only.
        local o = CS.Coverage[name](4)
        expectErrorText("c# exception:System.InvalidOperationException: boom 1", function() return o[1] end)
        expectErrorText("c# exception:System.InvalidOperationException: boom 1.5", function() return o[1.5] end)
    end
end

-- A readonly field has a getter only, in every mode.
function CMyTestCaseLuaCallCSCoverage.CaseParityReadonlyField(self)
    for _, name in ipairs(parityTypes) do
        local o = CS.Coverage[name](4)
        ASSERT_EQ(o.ReadOnlyField, 7)
        expectErrorText("cannot set ReadOnlyField, no such field", function() o.ReadOnlyField = 1 end)
        ASSERT_EQ(o.ReadOnlyField, 7)
        ASSERT_EQ(CS.Coverage[name .. "Struct"](3).R, 6)
        expectErrorText("cannot set R, no such field", function() local s = CS.Coverage[name .. "Struct"](3) s.R = 1 end)
    end
end

-- The error texts of the reflection wrappers are those of generated code.
function CMyTestCaseLuaCallCSCoverage.CaseParityErrorTexts(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local o = T(4)
        ASSERT_EQ(errorOf(T, "x"), "invalid arguments to Coverage." .. name .. " constructor! got (string)")
        ASSERT_EQ(errorOf(o.Over, o), "invalid arguments to Coverage." .. name .. ".Over! got ()")
        ASSERT_EQ(errorOf(T.StaticOverload, {}), "invalid arguments to Coverage." .. name .. ".StaticOverload! got (table)")
        -- No object as self: a Lua table is not made into a new object (the
        -- emitted wrappers did), and reflection raises what generated code raises.
        expectErrorText("c# exception:System.NullReferenceException", o.Add, {}, 1, 2)
        expectErrorText("c# exception:System.NullReferenceException", o.Add, nil, 1, 2)
        expectErrorText("c# exception:System.InvalidCastException", o.Add, CS.Coverage.Ref("r"), 1, 2)
        -- A C# exception in a field setter or a method.
        expectErrorText("c# exception:XLua.LuaException:", function() o.Value = 1.5 end)
        expectErrorText("c# exception:XLua.LuaException:", o.Add, o, 1.5, 2)
    end
end

-- Typical beginner mistakes in C#: the error says what to do.
function CMyTestCaseLuaCallCSCoverage.CaseBeginnerErrorsInCSharp(self)
    CS.Coverage.CSharpApi.BeginnerErrors()
end

-- Typical beginner mistakes: a type that does not exist, a type without a bridge, a hotfix that was not injected.
function CMyTestCaseLuaCallCSCoverage.CaseBeginnerErrorHints(self)
    -- A type that does not exist: a constructor or static call, an assignment, a type argument.
    expectErrorText("No such type: Coverage.Parityy. Check the namespace, the spelling and upper and lower case.", function() CS.Coverage.Parityy(1) end)
    expectErrorText("No such type: Coverage.Parityy. Check the namespace, the spelling and upper and lower case.", function() CS.Coverage.Parityy.X = 1 end)
    expectErrorText("type argument #1 of System.Collections.Generic.List is no C# type", function()
        CS.System.Collections.Generic.List(CS.Coverage.Parityy)
    end)
    -- A patch of a method that was not injected (XLUA_RESTRICT_PRIVATE_ACCESS leaves xlua.access out).
    if xlua.access then
        expectErrorText("xlua.access, no field __Hotfix0_Missing in Coverage.Ref: the method does not exist, or it was not injected",
            xlua.access, CS.Coverage.Ref, "__Hotfix0_Missing", print)
    end
    -- A delegate type without a bridge: how to add one.
    expectErrorText("Mark it [CSharpCallLua], or add [assembly: XLua.CSharpCallLua(typeof(Coverage.NoBridgeFive))], so that the source generator",
        CS.Coverage.NoBridge.Five, function() end)
end

-- Typical beginner mistakes: the error says what to do.
function CMyTestCaseLuaCallCSCoverage.CaseBeginnerErrorTexts(self)
    local function never(f, ...)
        local err = errorOf(f, ...)
        ASSERT_TRUE(string.find(err, "call an instance method with ':'", 1, true) == nil)
        return err
    end
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local o = T(4)
        -- '.' instead of ':': a method with one overload, then one with several.
        expectErrorText("c# exception:System.NullReferenceException", o.Add, 1, 2)
        expectErrorText(" (argument 1 is a number, not a C# object: call an instance method with ':', obj:Method(...), not with '.')", o.Add, 1, 2)
        expectErrorText("argument 1 is missing: call an instance method with ':'", o.Fire)
        ASSERT_EQ(errorOf(o.Over), "invalid arguments to Coverage." .. name .. ".Over! got ()"
            .. " (argument 1 is missing: call an instance method with ':', obj:Method(...), not with '.')")
        -- Not when the object is there.
        never(o.Add, o, 1.5, 2)
        never(o.Add, CS.Coverage.Ref("r"), 1, 2)
        never(o.Over, o)
        -- ':' instead of '.'.
        ASSERT_EQ(errorOf(function() T:StaticOverload({}) end), "invalid arguments to Coverage." .. name .. ".StaticOverload! got (the class Coverage."
            .. name .. ", table): call a static method with '.', T.Method(...), not with ':'")
        -- The arguments, a C# object by its class.
        ASSERT_EQ(errorOf(T.StaticOverload, CS.Coverage.Ref("r"), nil, true, print, "s", 1),
            "invalid arguments to Coverage." .. name .. ".StaticOverload! got (Coverage.Ref, nil, boolean, function, string, number)")
        -- An event without '+' or '-'.
        ASSERT_EQ(errorOf(o.Changed, o, print), "#3 need System.Action!" .. addRemove("obj:Changed"))
    end
end

-- An event's handler is checked before anything else: nil or a number raised
-- a Lua error through the reflection wrapper's C# frames, or named the bridge
-- of another function.
function CMyTestCaseLuaCallCSCoverage.CaseParityEvents(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local o = T(4)
        local n = 0
        local f = function() n = n + 1 end
        o:Changed("+", f)
        T.StaticChanged("+", f)
        ASSERT_EQ(o:Fire(), 2)
        o:Changed("-", f)
        T.StaticChanged("-", f)
        ASSERT_EQ(o:Fire(), 0)
        ASSERT_EQ(n, 2)
        ASSERT_EQ(errorOf(o.Changed, o, "+"), "#3 need System.Action!" .. addRemove("obj:Changed"))
        ASSERT_EQ(errorOf(o.Changed, o, "+", nil), "#3 need System.Action!" .. addRemove("obj:Changed"))
        ASSERT_EQ(errorOf(o.Changed, o, "+", 5), "#3 need System.Action!" .. addRemove("obj:Changed"))
        ASSERT_EQ(errorOf(o.Changed, o, "*", f), "invalid arguments to Coverage." .. name .. ".Changed!")
        ASSERT_EQ(errorOf(T.StaticChanged, "+", {}), "#2 need System.Action!" .. addRemove("T.StaticChanged"))
        ASSERT_EQ(errorOf(T.StaticChanged, "x", f), "invalid arguments to Coverage." .. name .. ".StaticChanged!")
        ASSERT_EQ(o:Fire(), 0)
        -- A C# exception after those errors is caught as usual.
        expectErrorText("boom 1.5", function() return o[1.5] end)
    end
end

-- The same calls on both types give the same results and errors (with the
-- type name and addresses taken out), in every binding mode.
function CMyTestCaseLuaCallCSCoverage.CaseParitySameResults(self)
    local function norm(v)
        local s = tostring(v)
        s = s:gsub("ParityReflected", "Parity"):gsub("\n.*", ""):gsub("0x%x+", "ADDR"):gsub(": %-?%d+$", ": HASH")
        return s
    end
    local function pack(...)
        return {n = select("#", ...), ...}
    end
    local function run(name)
        local T = CS.Coverage[name]
        local o = T(4)
        local results = {}
        local function rec(name, f)
            local r = pack(pcall(f))
            local parts = {}
            for j = 1, r.n do parts[#parts + 1] = norm(r[j]) end
            results[#results + 1] = name .. " " .. table.concat(parts, " ")
        end
        rec("ctor", function() return T().Value, T(1, 2) end)
        rec("Value", function() o.Value = "s" return o.Value end)
        rec("StaticField", function() T.StaticField = 3 local v = T.StaticField T.StaticField = 10 return v end)
        rec("PrivateSetProp", function() return o.PrivateSetProp end)
        rec("PrivateSetProp=", function() o.PrivateSetProp = 1 end)
        rec("PrivateGetProp", function() return o.PrivateGetProp end)
        rec("WriteOnlyProp", function() o.WriteOnlyProp = 6 return o.WriteOnlyProp, o.Value end)
        rec("ReadOnlyProp=", function() o.ReadOnlyProp = 1 end)
        rec("Add", function() return o:Add(1, 2), o:Add("a", 2), o:Add(1), o:Add(1, 2, 3) end)
        rec("Statics", function() return T.StaticAdd(1, 2), o.StaticAdd, T.Add end)
        rec("Missing", function() return o.Missing, T.Missing end)
        rec("Missing=", function() o.Missing = 1 end)
        rec("T.Missing=", function() T.Missing = 1 end)
        rec("Sum", function() return o:Sum(), o:Sum(1, 2, 3) end)
        rec("Def", function() return o:Def(1), o:Def(1, 2) end)
        rec("Def3", function() return o:Def(1, 2, 3) end)
        rec("OutRef", function() return o:OutRef(3, 4) end)
        rec("Over", function() return o:Over(1), o:Over(1.5), o:Over("s"), o:Over(nil), o:Over({}), o:Over(o) end)
        rec("Nul", function() return o:Nul(1), o:Nul(nil), o:Nul(), o:Nul("x") end)
        rec("Day", function() return o:Day(CS.System.DayOfWeek.Friday), o:Day(1) end)
        rec("Arr", function() local a = o:Arr() return a.Length, a[0], a[2] end)
        rec("Self", function() return o:Self() == o, o:Nothing() end)
        rec("Callback", function() local n = 0 o.Callback = function() n = n + 1 end o.Callback() o.Callback = nil return n end)
        rec("Transform", function() o.Transform = function(x) return x * 3 end return o:RunTransform(2) end)
        rec("StaticPrivateSet=", function() T.StaticPrivateSet = 3 end)
        rec("Any", function() o.Any = 3 return o.Any, o:Describe(o.Any), o:Describe(1.5), o:Describe("s"), o:Describe(true) end)
        rec("Money", function() return T.Money, T.BigConst end)
        rec("Overload2", function() return o:Overload2(1), o:Overload2(1, 2), o:Overload2("s") end)
        rec("Object", function() return o:ToString(), o:GetType():ToString(), o:Equals(o), o == o end)
        local S = CS.Coverage[name .. "Struct"]
        rec("Struct", function() local s = S(3) s.X = 5 s:Bump() s.Prop = s.Prop + 1 return s.X, S().X, S.Make(4).X, S.Read(S(6)), S.Read({X = 7}) end)
        -- A struct parameter given nil, a number or nothing raises in every mode
        -- (2026-10-28; generated code threw NullReferenceException, the others
        -- passed the zero value).
        rec("StructNil", function() return S.Read(nil) end)
        rec("StructNumber", function() return S.Read(5) end)
        rec("StructNone", function() return S.Read() end)
        rec("StructOverloads", function() return o:Pick(nil), o:Pick(S(1)), o:Opt(1), o:NulStruct(nil), o:NulStruct() end)
        rec("StructOptNil", function() return o:Opt(1, nil) end)
        rec("StructField", function() o.Inner = nil end)
        -- [Obsolete] members are left out in every mode (2026-10-28).
        rec("Obsolete", function() return o.OldAdd, T.OldStatic, o:Over(true), o.OldField, T.OldConst, o.OldProp, o.OldEvent end)
        rec("ObsoleteCtor", function() return T("x") end)
        local D = CS.Coverage[name .. "Derived"]
        rec("Derived", function() local d = D() return d:Virt(), d:Hidden(), d.BaseField, d.DerivedField, d:BaseOnly() end)
        return results
    end
    -- A missing argument for a Nullable<T> parameter is null, as nil is (it read as 0 in
    -- generated and emitted wrappers).
    if not strictArguments() then
        ASSERT_EQ(CS.Coverage.Parity(1):Nul(), "null")
        ASSERT_EQ(CS.Coverage.ParityReflected(1):Nul(), "null")
    end
    local configured = run("Parity")
    local reflected = run("ParityReflected")
    ASSERT_EQ(#configured, #reflected)
    for i = 1, #configured do
        ASSERT_EQ(reflected[i], configured[i])
    end
end

-- Members in both [DoNotGen] and [BlackList] are left out, as in the emitted
-- wrappers; a lazy method keeps only the overloads [BlackList] leaves in.
function CMyTestCaseLuaCallCSCoverage.CaseLazyBlackListed(self)
    local T = CS.Coverage.LazyListed
    local o = T()
    for _ = 1, 2 do
        ASSERT_EQ(o.Both, nil)
        ASSERT_EQ(o:Mixed(1), "int")
        if strictArguments() then
            expectErrorText("(number expected, got string)", function() o:Mixed("s") end)
        else
            ASSERT_EQ(o:Mixed("s"), "int")
        end
        ASSERT_EQ(o.BothField, nil)
        expectErrorText("cannot set BothField, no such field", function() o.BothField = 1 end)
        ASSERT_EQ(o.BothProperty, nil)
        expectErrorText("cannot set BothProperty, no such field", function() o.BothProperty = 1 end)
        ASSERT_EQ(o.GetterListed, nil)
        o.GetterListed = 9
        ASSERT_EQ(o:Last(), 9)
        ASSERT_EQ(o.BothEvent, nil)
        ASSERT_EQ(T.BothStatic, nil)
        ASSERT_EQ(o:Kept(), 6)
    end
end

-- [Obsolete] operators and indexers of a configured type are left out of
-- generated code as of emitted wrappers, and since 2026-10-28 (owner decision)
-- of reflection wrappers too (the minimal preset's first pass, FORCE_REFLECTION),
-- which bound them before.
function CMyTestCaseLuaCallCSCoverage.CaseObsoleteOperator(self)
    local T = CS.Coverage.ObsoleteOperator
    ASSERT_EQ((T(6) + T(3)).Value, 9)
    expectErrorText("attempt to perform arithmetic", function() return T(6) / T(3) end)
    ASSERT_EQ(T(6)[1], nil)
end

-- [Obsolete] members are left out in every binding mode (owner decision of
-- 2026-10-28; reflection wrappers bound them before): methods, an overload next
-- to kept ones, fields, a constant, a property, an event, a constructor, an
-- operator and an indexer.
function CMyTestCaseLuaCallCSCoverage.CaseParityObsolete(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local o = T(4)
        ASSERT_EQ(o.OldAdd, nil)
        ASSERT_EQ(T.OldStatic, nil)
        ASSERT_EQ(o:Over(true), "object")
        ASSERT_EQ(o.OldField, nil)
        expectErrorText("cannot set OldField, no such field", function() o.OldField = 1 end)
        ASSERT_EQ(T.OldStaticField, nil)
        ASSERT_EQ(T.OldConst, nil)
        ASSERT_EQ(o.OldProp, nil)
        expectErrorText("cannot set OldProp, no such field", function() o.OldProp = 1 end)
        ASSERT_EQ(o.Value, 4)
        ASSERT_EQ(o.OldEvent, nil)
        ASSERT_EQ(errorOf(T, "x"), "invalid arguments to Coverage." .. name .. " constructor! got (string)")
        expectErrorText("attempt to perform arithmetic", function() return T(6) / T(3) end)
    end
    local R = CS.Coverage.ObsoleteOperatorReflected
    ASSERT_EQ((R(6) + R(3)).Value, 9)
    expectErrorText("attempt to perform arithmetic", function() return R(6) / R(3) end)
    ASSERT_EQ(R(6)[1], nil)
end

local function firstLine(s)
    return (tostring(s):match("^[^\r\n]*"))
end

-- A struct parameter, field or property given nil, a number, a string, a
-- boolean or nothing raises "c# exception:System.InvalidCastException: T
-- expected, got nil" in every binding mode (owner decision of 2026-10-28):
-- generated code threw NullReferenceException, emitted and reflection wrappers
-- passed the struct's zero value. A Nullable<T> parameter still takes nil, an
-- omitted optional parameter its default, and nil picks a class overload over
-- a struct one.
function CMyTestCaseLuaCallCSCoverage.CaseParityStructArgs(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local S = CS.Coverage[name .. "Struct"]
        local expected = "c# exception:System.InvalidCastException: Coverage." .. name .. "Struct expected, got "
        local o = T(4)
        ASSERT_EQ(firstLine(errorOf(S.Read, nil)), expected .. "nil")
        ASSERT_EQ(firstLine(errorOf(S.Read, 5)), expected .. "number")
        ASSERT_EQ(firstLine(errorOf(S.Read, "s")), expected .. "string")
        ASSERT_EQ(firstLine(errorOf(S.Read, true)), expected .. "boolean")
        ASSERT_EQ(firstLine(errorOf(S.Read)), expected .. "no value")
        ASSERT_EQ(S.Read(S(6)), 6)
        ASSERT_EQ(S.Read({X = 7}), 7)
        -- Overloads: nil is no struct, so the class overload takes it.
        ASSERT_EQ(o:Pick(nil), "class")
        ASSERT_EQ(o:Pick(o), "class")
        ASSERT_EQ(o:Pick(S(1)), "struct")
        ASSERT_EQ(errorOf(o.Pick, o, 5), "invalid arguments to Coverage." .. name .. ".Pick! got (number)")
        -- An optional struct parameter: omitted, its default; nil is no struct.
        ASSERT_EQ(o:Opt(1), "1:0")
        ASSERT_EQ(o:Opt(1, S(3)), "1:3")
        ASSERT_EQ(errorOf(o.Opt, o, 1, nil), "invalid arguments to Coverage." .. name .. ".Opt! got (number, nil)")
        -- Nullable<T> takes nil and nothing.
        ASSERT_EQ(o:NulStruct(nil), "null")
        if not strictArguments() then ASSERT_EQ(o:NulStruct(), "null") end
        ASSERT_EQ(o:NulStruct(S(2)), "has 2")
        -- A number for a Nullable<T> argument raises (Q62, CaseParityNullableStructArgs).
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, 5)), expected .. "number")
        -- A field of a struct type.
        o.Inner = S(3)
        ASSERT_EQ(o.Inner.X, 3)
        expectErrorText("System.InvalidCastException: Coverage." .. name .. "Struct expected, got nil", function() o.Inner = nil end)
        expectErrorText("System.InvalidCastException: Coverage." .. name .. "Struct expected, got number", function() o.Inner = 5 end)
        ASSERT_EQ(o.Inner.X, 3)
    end
    -- GCOptimize structs: a packed one and one read field by field.
    local B = CS.Coverage.MultiListedB
    ASSERT_EQ(firstLine(errorOf(B.SumVec, nil)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got nil")
    ASSERT_EQ(firstLine(errorOf(B.SumVec, 1)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got number")
    ASSERT_EQ(firstLine(errorOf(B.Swap, nil)), "c# exception:System.InvalidCastException: Coverage.MultiListedPair expected, got nil")
    ASSERT_EQ(B.SumVec({ x = 1, y = 2 }), 3)
end

-- An enum parameter or field given nil, nothing, a boolean or a table raises
-- "c# exception:System.InvalidCastException: E expected, got nil" in every
-- binding mode, as a struct does (owner decision Q34 of 2026-10-28). A
-- mistyped value name (CS.E.Mistyped) is nil. Before, generated code threw
-- NullReferenceException or "invalid value for enum E", and emitted and
-- reflection wrappers passed 0 or threw "invalid value for enum E". A number
-- and a value name still convert, a Nullable<E> still takes nil, and an
-- omitted optional parameter still gets its default.
function CMyTestCaseLuaCallCSCoverage.CaseParityEnumArgs(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local K = CS.Coverage[name .. "Kind"]
        local text = "System.InvalidCastException: Coverage." .. name .. "Kind expected, got "
        local o = T(4)
        ASSERT_EQ(firstLine(errorOf(o.Kind, o, nil)), "c# exception:" .. text .. "nil")
        ASSERT_EQ(firstLine(errorOf(o.Kind, o)), "c# exception:" .. text .. "no value")
        ASSERT_EQ(firstLine(errorOf(o.Kind, o, true)), "c# exception:" .. text .. "boolean")
        ASSERT_EQ(firstLine(errorOf(o.Kind, o, {})), "c# exception:" .. text .. "table")
        ASSERT_EQ(firstLine(errorOf(o.Kind, o, K.Mistyped)), "c# exception:" .. text .. "nil")
        -- A C# object of another class (owner decision Q36).
        ASSERT_EQ(firstLine(errorOf(o.Kind, o, o)), "c# exception:" .. text .. "Coverage." .. name)
        ASSERT_EQ(o:Kind(K.B), "B")
        ASSERT_EQ(o:Kind(1), "A")
        ASSERT_EQ(o:Kind("B"), "B")
        ASSERT_EQ(o:OptKind(1), "1:B")
        ASSERT_EQ(o:OptKind(1, K.A), "1:A")
        ASSERT_EQ(o:NulKind(nil), "null")
        if not strictArguments() then ASSERT_EQ(o:NulKind(), "null") end
        ASSERT_EQ(o:NulKind(K.B), "has B")
        o.KindField = K.B
        ASSERT_EQ(o:Kind(o.KindField), "B")
        expectErrorText(text .. "nil", function() o.KindField = nil end)
        ASSERT_EQ(o:Kind(o.KindField), "B")
        -- An enum that no list configures.
        ASSERT_EQ(firstLine(errorOf(o.Day, o, nil)), "c# exception:System.InvalidCastException: System.DayOfWeek expected, got nil")
    end
end

-- A struct or enum that C# reads back from Lua where Lua has no value (a
-- delegate or LuaFunction.Func that returns nil or nothing) is default(T) in
-- every binding mode, as an int result gives 0 (owner decision Q35 of
-- 2026-10-28). Before, emitted bridges gave the zero value, generated code
-- and LuaFunction.Func threw NullReferenceException, or InvalidCastException
-- for the GCOptimize types MultiListedVec (packed) and MultiListedPair (read
-- field by field). LuaTable.Get<T> of a missing key raises "can not assign
-- nil to T" for every value type, int included, in every mode, before any
-- conversion; that is unchanged. An enum result where Lua has no value keeps
-- raising "invalid value for enum E" (InvalidCastException), which every mode
-- did already. Arguments still raise (CaseParityStructArgs, CaseParityEnumArgs).
function CMyTestCaseLuaCallCSCoverage.CaseParityStructResults(self)
    local R = CS.Coverage.ParityResults
    -- int, the four structs, two enums and ParityStruct? raise; ContainsKey and Get<object> are the alternatives (Q55).
    ASSERT_EQ(R.Get({}, "none"), "InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,missing,null")
    -- A number: the structs raise (Q56), ParityStruct? too (Q59; it was null), and the enums convert.
    ASSERT_EQ(R.Get({none = 7}, "none"), "7,InvalidCastException,InvalidCastException,InvalidCastException,InvalidCastException,7,7,InvalidCastException,contains,value")
    local function nothing() end
    local function none() return nil end
    ASSERT_EQ(R.Func(nothing), "0,0,0,0,InvalidCastException,0")
    ASSERT_EQ(R.Func(none), "0,0,0,0,InvalidCastException,0")
    ASSERT_EQ(R.Call(nothing, nothing, nothing, nothing, nothing), "0,0,0,0,InvalidCastException")
    ASSERT_EQ(R.Call(none, none, none, none, none), "0,0,0,0,InvalidCastException")
    -- R.Reflected makes the unconfigured struct in C#, so the case needs no reflection.
    ASSERT_EQ(R.Call(function() return CS.Coverage.ParityStruct(3) end, function() return R.Reflected(4) end,
        function() return { x = 5, y = 1 } end, function() return { a = 6, b = 1 } end, function() return CS.Coverage.ParityKind.B end),
        "3,4,5,6,2")
end

-- A struct C# reads back from Lua given a value of another kind raises
-- "c# exception:System.InvalidCastException: S expected, got <kind>" in every
-- binding mode (owner decision Q56 of 2026-10-28): delegate and interface
-- results, LuaFunction.Func and LuaTable.Get, through ObjectTranslator.Get<T>.
-- Before, only the generated readers of GCOptimize structs raised; the other
-- paths gave default(S), and a C# object of another class threw the cast's
-- InvalidCastException. Nil and nothing still give default(S) (Q35). A
-- Nullable<S> read back the same ways raises the same (owner decision Q59 of
-- 2026-10-28; it gave null), and nil or nothing give null.
function CMyTestCaseLuaCallCSCoverage.CaseParityStructResultKinds(self)
    local R = CS.Coverage.ParityResults
    local names = {"Coverage.ParityStruct", "Coverage.ParityReflectedStruct", "Coverage.MultiListedVec", "Coverage.MultiListedPair"}
    local function expected(got, extra)
        local t = {}
        for i, n in ipairs(names) do t[i] = "InvalidCastException: " .. n .. " expected, got " .. got end
        if extra then t[#t + 1] = "InvalidCastException: Coverage.ParityStruct expected, got " .. got end
        return table.concat(t, " | ")
    end
    local values = {
        {5, "number"}, {"x", "string"}, {true, "boolean"}, {print, "function"},
        {CS.Coverage.Parity(4), "Coverage.Parity"},
    }
    for _, case in ipairs(values) do
        local v, got = case[1], case[2]
        local f = function() return v end
        local m = function(self) return v end
        ASSERT_EQ(R.FuncKinds(f), expected(got))
        ASSERT_EQ(R.CallKinds(f, f, f, f), expected(got))
        ASSERT_EQ(R.InterfaceKinds({S = m, R = m, V = m, P = m, Prop = v}), expected(got, true))
        ASSERT_EQ(R.GetKinds({k = v}, "k"), expected(got))
        -- Nullable<S> raises the same (owner decision Q59 of 2026-10-28); it gave null.
        ASSERT_EQ(R.NulFuncKinds(f), expected(got))
        ASSERT_EQ(R.NulCallKinds(f, f, f, f), expected(got))
        ASSERT_EQ(R.NulInterfaceKinds({NS = m, NR = m, NV = m, NP = m, NProp = v}), expected(got, true))
        ASSERT_EQ(R.NulGetKinds({k = v}, "k"), expected(got))
    end
    local function nothing() end
    local function none(self) return nil end
    ASSERT_EQ(R.FuncKinds(nothing), "0 | 0 | 0 | 0")
    ASSERT_EQ(R.CallKinds(nothing, nothing, nothing, nothing), "0 | 0 | 0 | 0")
    ASSERT_EQ(R.InterfaceKinds({S = none, R = none, V = none, P = none}), "0 | 0 | 0 | 0 | 0")
    -- Nullable<S>: nil and nothing give null.
    ASSERT_EQ(R.NulFuncKinds(nothing), "null | null | null | null")
    ASSERT_EQ(R.NulFuncKinds(none), "null | null | null | null")
    ASSERT_EQ(R.NulCallKinds(nothing, nothing, nothing, nothing), "null | null | null | null")
    ASSERT_EQ(R.NulCallKinds(none, none, none, none), "null | null | null | null")
    ASSERT_EQ(R.NulInterfaceKinds({NS = none, NR = none, NV = none, NP = none}), "null | null | null | null | null")
    local s = CS.Coverage.ParityStruct(3)
    local r = R.Reflected(4)
    ASSERT_EQ(R.CallKinds(function() return s end, function() return r end, function() return { x = 5, y = 1 } end,
        function() return { a = 6, b = 1 } end), "3 | 4 | 5 | 6")
    ASSERT_EQ(R.InterfaceKinds({S = function() return s end, R = function() return r end, V = function() return { x = 5 } end,
        P = function() return { a = 6 } end, Prop = s}), "3 | 4 | 5 | 6 | 3")
    ASSERT_EQ(R.GetKinds({k = s}, "k"), "3 | InvalidCastException: Coverage.ParityReflectedStruct expected, got Coverage.ParityStruct"
        .. " | InvalidCastException: Coverage.MultiListedVec expected, got Coverage.ParityStruct"
        .. " | InvalidCastException: Coverage.MultiListedPair expected, got Coverage.ParityStruct")
    -- Nullable<S> of a struct or a table that converts.
    ASSERT_EQ(R.NulFuncKinds(function() return s end), "3 | InvalidCastException: Coverage.ParityReflectedStruct expected, got Coverage.ParityStruct"
        .. " | InvalidCastException: Coverage.MultiListedVec expected, got Coverage.ParityStruct"
        .. " | InvalidCastException: Coverage.MultiListedPair expected, got Coverage.ParityStruct")
    ASSERT_EQ(R.NulCallKinds(function() return s end, function() return r end, function() return { x = 5, y = 1 } end,
        function() return { a = 6, b = 1 } end), "3 | 4 | 5 | 6")
    ASSERT_EQ(R.NulInterfaceKinds({NS = function() return s end, NR = function() return r end, NV = function() return { x = 5 } end,
        NP = function() return { a = 6 } end, NProp = s}), "3 | 4 | 5 | 6 | 3")
    ASSERT_EQ(R.NulGetKinds({k = r}, "k"), "InvalidCastException: Coverage.ParityStruct expected, got Coverage.ParityReflectedStruct"
        .. " | 4 | InvalidCastException: Coverage.MultiListedVec expected, got Coverage.ParityReflectedStruct"
        .. " | InvalidCastException: Coverage.MultiListedPair expected, got Coverage.ParityReflectedStruct")
end

-- A C# object of another class passed for a struct parameter or field raises
-- "c# exception:System.InvalidCastException: S expected, got C" in every
-- binding mode (owner decision Q36 of 2026-10-28). Before, generated and
-- emitted code threw the runtime's InvalidCastException from the cast or
-- unbox, reflection ArgumentException from MethodBase.Invoke, and the
-- generated readers of GCOptimize types "invalid userdata for S".
function CMyTestCaseLuaCallCSCoverage.CaseParityStructOtherObject(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local S = CS.Coverage[name .. "Struct"]
        local o = T(4)
        local text = "System.InvalidCastException: Coverage." .. name .. "Struct expected, got Coverage." .. name
        ASSERT_EQ(firstLine(errorOf(S.Read, o)), "c# exception:" .. text)
        expectErrorText(text, function() o.Inner = o end)
        ASSERT_EQ(S.Read(S(6)), 6)
    end
    local B = CS.Coverage.MultiListedB
    local a = CS.Coverage.MultiListedA(1)
    ASSERT_EQ(firstLine(errorOf(B.SumVec, a)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got Coverage.MultiListedA")
    ASSERT_EQ(firstLine(errorOf(B.Swap, a)), "c# exception:System.InvalidCastException: Coverage.MultiListedPair expected, got Coverage.MultiListedA")
end

-- The elements of a params array of structs are struct arguments: a nil
-- element raises "c# exception:System.InvalidCastException: S expected, got
-- nil" in every binding mode, as a struct argument given nil does (owner
-- decision Q60 of 2026-10-28, Q22). Before, generated and emitted wrappers
-- read the elements through ObjectTranslator.GetParams<T> as values C# reads
-- back and passed default(S) for nil; reflection wrappers raised. Nullable<S>
-- elements still take nil (and raise for a number, Q62). Enum elements follow
-- the enum argument rule (Q34, accepted as Q63).
function CMyTestCaseLuaCallCSCoverage.CaseParityStructParams(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local S = CS.Coverage[name .. "Struct"]
        local K = CS.Coverage[name .. "Kind"]
        local o = T(4)
        local text = "c# exception:System.InvalidCastException: Coverage." .. name .. "Struct expected, got "
        ASSERT_EQ(o:ParamsStructs(), "0:")
        ASSERT_EQ(o:ParamsStructs(S(1), S(2)), "2:1,2")
        ASSERT_EQ(o:ParamsStructs(S(1), {X = 3}), "2:1,3")
        ASSERT_EQ(firstLine(errorOf(o.ParamsStructs, o, nil)), text .. "nil")
        ASSERT_EQ(firstLine(errorOf(o.ParamsStructs, o, S(1), nil)), text .. "nil")
        ASSERT_EQ(firstLine(errorOf(o.ParamsStructs, o, S(1), nil, S(2))), text .. "nil")
        ASSERT_EQ(firstLine(errorOf(o.ParamsStructs, o, S(1), 5)), text .. "number")
        ASSERT_EQ(firstLine(errorOf(o.ParamsStructs, o, S(1), o)), text .. "Coverage." .. name)
        -- Nullable<S> elements take nil.
        ASSERT_EQ(o:ParamsNulStructs(S(1), nil, S(2)), "3:1,null,2")
        ASSERT_EQ(o:ParamsNulStructs(nil), "1:null")
        ASSERT_EQ(firstLine(errorOf(o.ParamsNulStructs, o, S(1), 5)), text .. "number")
        -- Enum elements.
        local ktext = "c# exception:System.InvalidCastException: Coverage." .. name .. "Kind expected, got "
        ASSERT_EQ(o:ParamsKinds(K.A, 2, "B"), "3:A,B,B")
        ASSERT_EQ(firstLine(errorOf(o.ParamsKinds, o, K.A, nil)), ktext .. "nil")
        ASSERT_EQ(firstLine(errorOf(o.ParamsKinds, o, true)), ktext .. "boolean")
        ASSERT_EQ(firstLine(errorOf(o.ParamsKinds, o, K.B, o)), ktext .. "Coverage." .. name)
    end
    -- GCOptimize structs: a packed one and one read field by field.
    local B = CS.Coverage.MultiListedB
    ASSERT_EQ(B.SumVecs({ x = 1, y = 2 }, { x = 3, y = 4 }), 10)
    ASSERT_EQ(B.SumVecs(B.MakeVec(1, 2)), 3)
    ASSERT_EQ(firstLine(errorOf(B.SumVecs, { x = 1, y = 2 }, nil)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got nil")
    ASSERT_EQ(firstLine(errorOf(B.SumVecs, nil)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got nil")
    ASSERT_EQ(B.SumPairs({ a = 1, b = 2 }, { a = 3, b = 4 }), 46)
    ASSERT_EQ(firstLine(errorOf(B.SumPairs, { a = 1, b = 2 }, nil)), "c# exception:System.InvalidCastException: Coverage.MultiListedPair expected, got nil")
end

-- An element of a struct array is a struct argument: nil raises "S expected,
-- got nil" in every binding mode (owner decision of 2026-12-22), written with
-- arr[i] = nil or as a hole in a Lua table converted to S[], for a parameter
-- and for LuaTable.Get. Before, the zero struct was stored without an error,
-- except by the generated readers of GCOptimize structs. The other element
-- types and List<S> are unchanged.
function CMyTestCaseLuaCallCSCoverage.CaseParityStructArrays(self)
    -- text gives an array's elements: `before`, then `after` with `one` at 0.
    local function check(sname, arr, text, one, before, after)
        local expected = "System.InvalidCastException: " .. sname .. " expected, got "
        -- The generated setters report the message without the exception's class.
        local function refused(v, got)
            expectErrorText(sname .. " expected, got " .. got, function() arr[0] = v end)
            ASSERT_EQ(text(arr), before)
        end
        ASSERT_EQ(text(arr), before)
        refused(nil, "nil")
        refused(5, "number")
        refused(CS.Coverage.MultiListedA(1), "Coverage.MultiListedA")
        arr[0] = one
        ASSERT_EQ(text(arr), after)
        -- A table with a hole. Its length is 4 on every Lua version.
        local hole = {nil, one, one, one}
        ASSERT_EQ(#hole, 4)
        ASSERT_EQ(firstLine(errorOf(text, hole)), "c# exception:" .. expected .. "nil")
        ASSERT_EQ(firstLine(errorOf(text, {one, 5})), "c# exception:" .. expected .. "number")
        ASSERT_EQ(text({}), "")
    end
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local S = CS.Coverage[name .. "Struct"]
        check("Coverage." .. name .. "Struct", T.Structs(), T.StructsText, S(3), "1,2", "3,2")
        ASSERT_EQ(T.StructsText({S(4), {X = 5}}), "4,5")
        -- The zero struct, written on purpose.
        local arr = T.Structs()
        arr[1] = S()
        ASSERT_EQ(T.StructsText(arr), "1,0")
        arr[0] = {X = 6}
        ASSERT_EQ(T.StructsText(arr), "6,0")
        -- Nullable<S> elements take nil.
        local nul = T.NulStructs()
        ASSERT_EQ(nul[0].X, 1)
        nul[0] = nil
        ASSERT_EQ(nul[0], nil)
        nul[0] = S(7)
        ASSERT_EQ(nul[0].X, 7)
        -- A value of another kind raises, as for a Nullable<S> argument (Q62),
        -- and leaves the element as it was. It stored null without an error.
        -- A C# object of another class ended the Mono process.
        for _, wrong in ipairs({5, "x", true, print, CS.Coverage.MultiListedA(1)}) do
            local got = type(wrong) == "userdata" and "Coverage.MultiListedA" or type(wrong)
            local text = "Coverage." .. name .. "Struct expected, got " .. got
            expectErrorText(text, function() nul[0] = wrong end)
            ASSERT_EQ(nul[0].X, 7)
            ASSERT_EQ(firstLine(errorOf(T.NulStructsText, {S(1), wrong})),
                "c# exception:System.InvalidCastException: " .. text)
        end
        nul[0] = {X = 8}
        ASSERT_EQ(nul[0].X, 8)
        ASSERT_EQ(T.NulStructsText({nil, S(1), {X = 2}, S(3)}), "null,1,2,3")
        -- An array with two dimensions raises as before (it has no arr[i]), and
        -- System.Array's own method, whose parameter is an object, takes nil.
        local grid = CS.System.Array.CreateInstance(typeof(S), 2, 2)
        errorOf(function() grid[0] = S(1) end)
        errorOf(function() grid[0] = nil end)
        grid:SetValue(S(8), 1, 1)
        ASSERT_EQ(grid:GetValue(1, 1).X, 8)
        grid:SetValue(nil, 1, 1)
        ASSERT_EQ(grid:GetValue(1, 1).X, 0)
    end
    local B = CS.Coverage.MultiListedB
    check("Coverage.MultiListedVec", B.Vecs(), B.VecsText, { x = 5, y = 6 }, "12,34", "56,34")
    check("Coverage.MultiListedPair", B.Pairs(), B.PairsText, { a = 5, b = 6 }, "12,34", "56,34")
    -- Values C# reads back: the same, and a List still leaves the element out.
    local s = CS.Coverage.ParityStruct(3)
    local function got(kind)
        local t = {}
        for i, n in ipairs({"ParityStruct", "ParityReflectedStruct", "MultiListedVec", "MultiListedPair"}) do
            t[i] = "InvalidCastException: Coverage." .. n .. " expected, got " .. kind
        end
        return table.concat(t, " | ")
    end
    ASSERT_EQ(CS.Coverage.ParityResults.GetArrays({k = {nil, s, s, s}}, "k"), got("nil") .. " | 3,3,3")
    ASSERT_EQ(CS.Coverage.ParityResults.GetArrays({k = {5}}, "k"), got("number") .. " | ")
    -- Element types that are no strict struct are unchanged: int, bool and
    -- IntPtr take nil as 0, false and zero, classes as null, enums raise.
    local function array(t) return CS.System.Array.CreateInstance(typeof(t), 1) end
    local a = array(CS.System.Int32)
    a[0] = 5
    a[0] = nil
    ASSERT_EQ(a[0], 0)
    a = array(CS.System.Boolean)
    a[0] = true
    a[0] = nil
    ASSERT_EQ(a[0], false)
    a = array(CS.System.IntPtr)
    a[0] = nil
    ASSERT_EQ(a[0], CS.System.IntPtr.Zero)
    a = array(CS.Coverage.Parity)
    a[0] = CS.Coverage.Parity(4)
    a[0] = nil
    ASSERT_EQ(a[0], nil)
    -- A C# object of another class in an array of any Nullable<T> raises. It
    -- ended the Mono process (an assertion in Array.SetValueImpl).
    for _, n in ipairs({"Int32", "Boolean", "Decimal", "IntPtr", "DateTime", "DayOfWeek"}) do
        a = CS.System.Array.CreateInstance(CS.System.Type.GetType("System.Nullable`1[System." .. n .. "]"), 1)
        expectErrorText("System." .. n .. " expected, got Coverage.Parity", function() a[0] = CS.Coverage.Parity(4) end)
        ASSERT_EQ(a[0], nil)
    end
    for _, E in ipairs({CS.Coverage.ParityKind, CS.Coverage.ParityReflectedKind}) do
        a = array(E)
        a[0] = E.B
        expectErrorText("Kind", function() a[0] = nil end)
        ASSERT_EQ(a[0], E.B)
    end
end

-- A Nullable<S> parameter or field of a struct type S given a value that is
-- no S (a number, a string, a boolean, a function, a C# object of another
-- class) raises "c# exception:System.InvalidCastException: S expected, got
-- <kind>" in every binding mode, as an S parameter does (owner decision Q62
-- of 2026-10-28, the argument side of Q59). Before, every mode passed null.
-- Nil and nothing still pass null, and an S or a table converts.
function CMyTestCaseLuaCallCSCoverage.CaseParityNullableStructArgs(self)
    for _, name in ipairs(parityTypes) do
        local T = CS.Coverage[name]
        local S = CS.Coverage[name .. "Struct"]
        local o = T(4)
        local text = "System.InvalidCastException: Coverage." .. name .. "Struct expected, got "
        ASSERT_EQ(o:NulStruct(nil), "null")
        if not strictArguments() then ASSERT_EQ(o:NulStruct(), "null") end
        ASSERT_EQ(o:NulStruct(S(2)), "has 2")
        ASSERT_EQ(o:NulStruct({X = 3}), "has 3")
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, 5)), "c# exception:" .. text .. "number")
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, "s")), "c# exception:" .. text .. "string")
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, true)), "c# exception:" .. text .. "boolean")
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, print)), "c# exception:" .. text .. "function")
        ASSERT_EQ(firstLine(errorOf(o.NulStruct, o, o)), "c# exception:" .. text .. "Coverage." .. name)
        -- A Nullable<S> field.
        o.NulInner = S(3)
        ASSERT_EQ(o:NulInnerText(), "has 3")
        o.NulInner = nil
        ASSERT_EQ(o:NulInnerText(), "null")
        o.NulInner = S(5)
        expectErrorText(text .. "number", function() o.NulInner = 7 end)
        expectErrorText(text .. "Coverage." .. name, function() o.NulInner = o end)
        if xlua.access then  -- by reflection in every mode
            expectErrorText(text .. "Coverage." .. name, function() xlua.access(o, "NulInner", o) end)
        end
        ASSERT_EQ(o:NulInnerText(), "has 5")
    end
    -- GCOptimize structs: a packed one and one read field by field.
    local B = CS.Coverage.MultiListedB
    local a = CS.Coverage.MultiListedA(1)
    ASSERT_EQ(B.NulVec(nil), "null")
    if not strictArguments() then ASSERT_EQ(B.NulVec(), "null") end
    ASSERT_EQ(B.NulVec({ x = 1, y = 2 }), "3")
    ASSERT_EQ(B.NulVec(B.MakeVec(2, 3)), "5")
    ASSERT_EQ(firstLine(errorOf(B.NulVec, 5)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got number")
    ASSERT_EQ(firstLine(errorOf(B.NulVec, a)), "c# exception:System.InvalidCastException: Coverage.MultiListedVec expected, got Coverage.MultiListedA")
    ASSERT_EQ(B.NulPair(nil), "null")
    ASSERT_EQ(B.NulPair({ a = 1, b = 2 }), "12")
    ASSERT_EQ(firstLine(errorOf(B.NulPair, "s")), "c# exception:System.InvalidCastException: Coverage.MultiListedPair expected, got string")
    ASSERT_EQ(firstLine(errorOf(B.NulPair, a)), "c# exception:System.InvalidCastException: Coverage.MultiListedPair expected, got Coverage.MultiListedA")
end

-- The object path of 2026-10-29 (Coverage.ObjectPath): an object pushed again,
-- by any route, is the same userdata; a boxed struct is a new one each time.
function CMyTestCaseLuaCallCSCoverage.CaseObjectPathIdentity(self)
    local P = CS.Coverage.ObjectPath
    local k = P.Get()
    ASSERT_TRUE(rawequal(k, P.Get()))
    ASSERT_TRUE(rawequal(k, P.GetAsObject()))
    ASSERT_TRUE(rawequal(k, P.Same(k)))
    ASSERT_TRUE(rawequal(k, P.Echo(k)))
    ASSERT_EQ(P.NameOf(k), "kept")
    local m = P.Make("m")
    ASSERT_TRUE(not rawequal(m, k))
    ASSERT_TRUE(rawequal(m, P.Same(m)))
    ASSERT_EQ(P.NameOf(P.Same(m)), "m")
    -- An enum without bindings goes through Push's enum cache.
    local e = P.BoxedEnum()
    ASSERT_TRUE(rawequal(e, P.BoxedEnum()))
    ASSERT_TRUE(rawequal(e, P.Echo(e)))
    ASSERT_TRUE(P.IsOne(e))
    ASSERT_EQ(P.KindOf(e), "Coverage.ObjectPathKind")
    local p = P.BoxedPoint()
    ASSERT_TRUE(not rawequal(p, P.BoxedPoint()))
    ASSERT_EQ(P.KindOf(p), "Coverage.Point")
end

-- Class arguments: nil, and a C# object of another class, which generated
-- code and reflection refuse; the emitted wrappers of the first suite pass
-- read it as null.
function CMyTestCaseLuaCallCSCoverage.CaseObjectPathClassArguments(self)
    local P = CS.Coverage.ObjectPath
    ASSERT_EQ(P.NameOf(nil), "null")
    ASSERT_EQ(P.Same(nil), nil)
    local ok, r = pcall(P.NameOf, P.BoxedPoint())
    ASSERT_TRUE(not ok or r == "null")
    ok, r = pcall(P.Same, P.BoxedEnum())
    ASSERT_TRUE(not ok or r == nil)
end

-- object results and arguments: boxed values come back as Lua values.
function CMyTestCaseLuaCallCSCoverage.CaseObjectPathBoxedValues(self)
    local P = CS.Coverage.ObjectPath
    ASSERT_EQ(P.BoxedInt(), 7)
    ASSERT_EQ(tostring(P.BoxedLong()), "1099511627776")
    ASSERT_EQ(P.BoxedDouble(), 0.5)
    ASSERT_EQ(P.BoxedFloat(), 1.5)
    ASSERT_EQ(P.BoxedBool(), true)
    ASSERT_EQ(P.BoxedByte(), 200)
    ASSERT_EQ(P.BoxedChar(), 65)
    ASSERT_EQ(P.BoxedString(), "s")
    ASSERT_EQ(P.Echo(42), 42)
    ASSERT_EQ(P.Echo(2.5), 2.5)
    ASSERT_EQ(P.Echo(false), false)
    ASSERT_EQ(P.Echo("str"), "str")
    ASSERT_EQ(P.Echo(nil), nil)
    -- A Lua integer is a long (a double on LuaJIT), so no number's type here.
    ASSERT_EQ(P.KindOf("str"), "System.String")
    ASSERT_EQ(P.KindOf(true), "System.Boolean")
    ASSERT_EQ(P.KindOf(nil), "null")
end

-- Objects whose userdata Lua collected are pushed again as new userdata, and
-- the pool's reverse maps forget the collected ones (collectObject).
function CMyTestCaseLuaCallCSCoverage.CaseObjectPathCollected(self)
    local P = CS.Coverage.ObjectPath
    local k = P.Get()
    local e = P.BoxedEnum()
    local m = P.Make("gone")
    k, e, m = nil, nil, nil
    collectgarbage()
    collectgarbage()
    ASSERT_EQ(P.NameOf(P.Get()), "kept")
    ASSERT_TRUE(rawequal(P.Get(), P.Get()))
    ASSERT_TRUE(P.IsOne(P.BoxedEnum()))
    ASSERT_TRUE(rawequal(P.BoxedEnum(), P.BoxedEnum()))
end

-- A method that calls Lua back can be called again before it returns: the outer
-- call keeps its own ref and out results.
function CMyTestCaseLuaCallCSCoverage.CaseReflectedNestedCall(self)
    local o = CS.Coverage.ReflectedCalls()
    local innerRet, innerRef, innerOut
    local ret, ref, out = o:Nested("outer", "x", function()
        innerRet, innerRef, innerOut = o:Nested("in", "y", nil)
    end)
    ASSERT_EQ(innerRet, 2)
    ASSERT_EQ(innerRef, "iny")
    ASSERT_EQ(innerOut, "in-after")
    ASSERT_EQ(ret, 5)
    ASSERT_EQ(ref, "outerx")
    ASSERT_EQ(out, "outer-after")
end

-- An object of another class in a params T?[] raises; Mono's Array.SetValue
-- ended the process.
function CMyTestCaseLuaCallCSCoverage.CaseReflectedNullableParams(self)
    local C = CS.Coverage.ReflectedCalls
    ASSERT_EQ(C.NullableInts(1, nil, 3), "1,null,3")
    ASSERT_EQ(pcall(C.NullableInts, 1, C()), false)
    ASSERT_EQ(C.NullableInts(4), "4")
end

-- A Nullable enum parameter with a default value; the type failed to import.
function CMyTestCaseLuaCallCSCoverage.CaseReflectedNullableEnumDefault(self)
    local C = CS.Coverage.ReflectedNullableEnumDefault
    if CS.LuaTestCommon.Il2CppHidesNullableEnumDefaults() then
        local ok, message = pcall(C.Kind)
        ASSERT_EQ(ok, false)
        ASSERT_TRUE(message:find("invalid arguments", 1, true) ~= nil)
    else
        ASSERT_EQ(C.Kind(), "Two")
    end
    ASSERT_EQ(C.Kind(nil), "null")
    ASSERT_EQ(C.Kind(CS.Coverage.ReflectedCallKind.One), "One")
end

-- nil written through an indexer is null, as in C#; a value type refuses it.
function CMyTestCaseLuaCallCSCoverage.CaseReflectedIndexerNil(self)
    local C = CS.Coverage.ReflectedCalls
    local strings = C.Strings()
    strings[0] = nil
    ASSERT_TRUE(C.IsNull(strings, 0))
    ASSERT_EQ(strings[1], "b")
    local ints = C.Ints()
    pcall(function() ints[1] = 7 end)
    ASSERT_EQ(ints[1], 7)
    -- A value that does not convert raises and leaves the element alone.
    local tables = C.Tables()
    tables[0] = {n = 1}
    ASSERT_EQ(pcall(function() tables[0] = true end), false)
    ASSERT_EQ(tables[0].n, 1)
    tables[0] = nil
    ASSERT_EQ(tables[0], nil)
end

-- A null path raises; GetInPath and SetInPath gave it to C, which ended the process.
function CMyTestCaseLuaCallCSCoverage.CaseNullPath(self)
    local C = CS.Coverage.ReflectedCalls
    for _, f in ipairs({C.GetNullPath, C.SetNullPath}) do
        local ok, e = pcall(f, {})
        ASSERT_EQ(ok, false)
        ASSERT_TRUE(string.find(e, "ArgumentNullException", 1, true) ~= nil)
    end
end

-- A C# object of another class for a class, interface, array, delegate, table
-- or T? parameter raises in every binding mode; reflection wrappers passed null
-- or 0. nil and values of the type pass.
function CMyTestCaseLuaCallCSCoverage.CaseWrongObjectArguments(self)
    local W = CS.Coverage.WrongArguments
    local others = {W.Enemy(), CS.Coverage.PackedPoint(1, 2)}
    for _, f in ipairs({"OfClass", "OfInterface", "OfArray", "OfList", "OfAction", "OfTable", "OfInt", "OfBool"}) do
        ASSERT_EQ(W[f](nil), "null")
        for i, other in ipairs(others) do
            local ok, e = pcall(W[f], other)
            ASSERT_EQ(f .. i .. tostring(ok), f .. i .. "false")
            ASSERT_TRUE(string.find(e, "InvalidCastException", 1, true) ~= nil)
        end
    end
    ASSERT_EQ(W.OfClass(W.Player()), "p")
    ASSERT_EQ(W.OfInterface(W.Player()), "shape")
    ASSERT_EQ(W.OfArray({W.Player()}), "1")
    ASSERT_EQ(W.OfList({1, 2}), "2")
    ASSERT_EQ(W.OfAction(function() end), "action")
    ASSERT_EQ(W.OfTable({}), "table")
    ASSERT_EQ(W.OfInt(3), "3")
    ASSERT_EQ(W.OfBool(false), "False")
    local w = W()
    ASSERT_EQ(pcall(function() w.Friend = W.Enemy() end), false)
    w.Friend = W.Player()
    ASSERT_EQ(w.Friend.Name, "p")
end

-- A LuaTable or LuaFunction given to another LuaEnv raises: its reference meant
-- nil or any other object there.
function CMyTestCaseLuaCallCSCoverage.CaseOtherEnv(self)
    local t, f = "this LuaTable belongs to another LuaEnv", "this LuaFunction belongs to another LuaEnv"
    ASSERT_EQ(CS.Coverage.WrongArguments.OtherEnv({}, function() end),
        table.concat({t, f, t, t, t, t, t, t, "ok"}, ";"))
end

-- ref T?: nil and values go in and come back as results. A struct argument is
-- changed in place, as for ref T, but not when the result is null, and an enum
-- value, which every use shares, never.
function CMyTestCaseLuaCallCSCoverage.CaseRefNullable(self)
    local W = CS.Coverage.WrongArguments
    local function check(had, value, expectedHad, expected)
        ASSERT_EQ(had, expectedHad)
        ASSERT_EQ(value, expected)
    end
    local had, v = W.SwapInt(nil)
    check(had, v, false, 1)
    had, v = W.SwapInt(5)
    check(had, v, true, nil)
    local K = CS.Coverage.ReflectedCallKind
    had, v = W.SwapKind(nil)
    check(had, v, false, K.Two)
    had, v = W.SwapKind(K.One)
    check(had, v, true, nil)
    v = W.NextKind(K.One)
    ASSERT_EQ(v, K.Two)
    ASSERT_EQ(tostring(K.One), "One: 1")
    for swap, T in pairs({[W.SwapPoint] = CS.Coverage.Point, [W.SwapPacked] = CS.Coverage.PackedPoint}) do
        had, v = swap(nil)
        ASSERT_EQ(had, false)
        ASSERT_EQ(v.X, 3)
        local p = T(1, 2)
        had, v = swap(p)
        check(had, v, true, nil)
        ASSERT_EQ(p.Y, 2)
    end
    local p = CS.Coverage.Point(1, 2)
    v = W.MovePoint(p)
    ASSERT_EQ(v.X, 5)
    ASSERT_EQ(p.X, 5)
end

-- xlua.release of an enum value, whose userdata every use of it shares.
function CMyTestCaseLuaCallCSCoverage.CaseReleaseEnum(self)
    local K = CS.Coverage.ReflectedCallKind
    xlua.release(K.One)
    ASSERT_EQ(tostring(K.One), "One: 1")
    ASSERT_EQ(CS.Coverage.ReflectedNullableEnumDefault.Kind(K.One), "One")
    local e = CS.Coverage.WrongArguments.Enemy()
    xlua.release(e)
    ASSERT_EQ(pcall(e.GetHashCode, e), false)
end

-- [Optional] without a default value: the type's default, and Missing.Value for
-- object, as a C# call passes. Emitted wrappers could not bind such a type.
function CMyTestCaseLuaCallCSCoverage.CaseOptionalWithoutDefault(self)
    local W = CS.Coverage.WrongArguments
    ASSERT_EQ(W.Optionals("a"), "a:0,False,0,None,null,0,missing")
    ASSERT_EQ(W.Optionals("a", 1, true, CS.Coverage.Point(2, 3), CS.Coverage.ReflectedCallKind.Two, 4, 5, "o"), "a:1,True,2,Two,4,5,o")
    ASSERT_EQ(W.OptionalObjects(), "null,null")
    ASSERT_EQ(W.OptionalObjects("s", W.Player()), "s,p")
end

-- A bridge or LuaFunction call whose argument cannot be pushed leaves nothing
-- on the Lua stack.
function CMyTestCaseLuaCallCSCoverage.CaseFailedPushLeavesStack(self)
    ASSERT_EQ(CS.Coverage.FailedPush.Check({}, {}, function() return 1 end), "")
end

-- LuaFunction.Call(args, returnTypes): results after the last type are left
-- out, as a delegate leaves them out. It was an IndexOutOfRangeException.
function CMyTestCaseLuaCallCSCoverage.CaseCallReturnTypes(self)
    ASSERT_EQ(CS.Coverage.CallReturnTypes.Check(function() return 1, "two", 3 end),
        "Int32 1;Int32 1,String two;Int32 1,String two,Int32 3;;;Int32 1")
end

-- A custom loader that adds a loader: the search goes on with the new one. It
-- was "Collection was modified".
function CMyTestCaseLuaCallCSCoverage.CaseLoaderAddsLoader(self)
    ASSERT_EQ(CS.Coverage.LoaderAddsLoader.Run(), "found")
end

-- A table converted to a list or an array: __len gives the number of elements,
-- and one that no list or array can have raises. A list looped forever.
function CMyTestCaseLuaCallCSCoverage.CaseTableLengths(self)
    local T = CS.Coverage.TableLengths
    local function sized(t, n)
        return setmetatable(t, {__len = function() return n end})
    end
    ASSERT_EQ(T.OfList({1, 2, 3}), "1,2,3")
    ASSERT_EQ(T.OfArray({"a", "b"}), "a,b")
    -- A length far beyond the entries of the table: # takes the last power of two.
    local powers = {}
    for i = 0, 30 do powers[2^i] = 1 end
    local function refused(f, t)
        local ok, e = pcall(T[f], t)
        ASSERT_EQ(ok, false)
        ASSERT_TRUE(string.find(e, "is far larger than the number of its entries", 1, true) ~= nil)
    end
    if #powers > 2^20 then -- Lua 5.5 searches at random places
        refused("OfList", powers)
        refused("OfArray", powers)
    end
    local long = {}
    for i = 1, 200000 do long[i] = 7 end
    ASSERT_EQ(#T.OfList(long), 399999)
    if jit then return end -- LuaJIT ignores the __len of a table
    refused("OfList", sized({1, 2}, 2147483647))
    refused("OfArray", sized({}, 65537))
    ASSERT_EQ(#T.OfArray(sized({}, 65536)), 5 * 65536 - 1) -- "null,null,..."
    ASSERT_EQ(#T.OfArray(sized({"a"}, 65538)), 5 * 65538 - 4)
    ASSERT_EQ(#T.OfList(sized(long, 400000)), 399999)
    ASSERT_EQ(T.OfList(sized({1, 2, 3, 4}, 2)), "1,2")
    ASSERT_EQ(T.OfArray(sized({"a", nil, "c"}, 4)), "a,null,c,null")
    ASSERT_EQ(T.OfList(sized({1, 2}, 0)), "")
    for _, n in ipairs({2147483648, 4294967295, 4294967297, -1, -4294967295, math.maxinteger, math.mininteger}) do
        for _, f in ipairs({"OfList", "OfArray"}) do
            local ok, e = pcall(T[f], sized({}, n))
            ASSERT_EQ(ok, false)
            ASSERT_TRUE(string.find(e, "the length of the table is negative or too large", 1, true) ~= nil)
        end
    end
end

-- A __gc that runs in LuaEnv.Dispose can call C# and use C# objects.
function CMyTestCaseLuaCallCSCoverage.CaseGcAtDisposeCallsCSharp(self)
    local once = "close a;close b;close c;close b;answer 42"
    ASSERT_EQ(CS.Coverage.GcAtDispose.Check(), table.concat({once, once, once}, ";"))
end

-- The statistics and Interrupt, used by a thread while another disposes the
-- LuaEnv. A __gc on the thread that disposes still reads them; LuaJIT's
-- allocator counts nothing.
function CMyTestCaseLuaCallCSCoverage.CaseStatisticsWhileDisposing(self)
    local bytes = jit and "False" or "True"
    ASSERT_EQ(CS.Coverage.StatisticsWhileDisposing.Check(), table.concat({
        "MemoryUsed disposed, here " .. bytes,
        "MemoryPeak disposed, here " .. bytes,
        "MemoryLimit disposed, here 0",
        "InstructionLimit disposed, here 0",
        "TimeLimit disposed, here 0",
        "LastInstructionCount disposed, here 0",
        "Interrupt returned, here returned",
    }, ";"))
end

-- An extension method of a [LuaCallCSharp] enum.
function CMyTestCaseLuaCallCSCoverage.CaseEnumExtension(self)
    local K = CS.Coverage.ParityKind
    ASSERT_EQ(K.A:Describe(), "kind A")
    ASSERT_EQ(K.B:Describe(), "kind B")
    ASSERT_EQ(K.B:Describe(3), "kind B3")
    ASSERT_EQ(K.__CastFrom("A"):Describe(), "kind A")
end

-- GetInPath and SetInPath with a NUL in the path raise; they read and wrote the
-- key before it.
function CMyTestCaseLuaCallCSCoverage.CaseNulInPath(self)
    local e = "a path of GetInPath or SetInPath cannot have a NUL character"
    local t = {a = 1}
    ASSERT_EQ(CS.Coverage.NulInPath.Check(t), table.concat({e, e, e, e}, ";"))
    ASSERT_EQ(t.a, 1)
    ASSERT_EQ(next(t, "a"), nil)
end

-- Parameter and member shapes that the binding modes treated differently.
local function shapes(T, Indexer, Struct, Plain)
    local o, made = T(1, 2) -- (out int made, int a, int b)
    ASSERT_EQ(o.Made, "1,2")
    ASSERT_EQ(made, 12)
    ASSERT_EQ(o:V(1), "int 1")
    ASSERT_EQ(o:V(4294967297), "long 4294967297")
    ASSERT_EQ(o:Marked({1, 2, 3}, 4), "3,4")
    ASSERT_EQ(o:Marked(nil, 4), "null,4")
    ASSERT_EQ(o:Bytes(), "")
    ASSERT_EQ(o:Bytes(1, 200), "1,200")
    local K = CS.Coverage.LongKind
    for _, name in ipairs({"Big", "Negative", "One"}) do
        ASSERT_EQ(tostring(o:Kind(K[name])):match("^%a+"), name)
        o.KindField = K[name]
        ASSERT_EQ(o.KindField, K[name])
    end
    ASSERT_EQ(o:Boxed(), 5)
    ASSERT_EQ(o:Same(o:BoxedKind()), CS.Coverage.ParityKind.B)
    ASSERT_EQ(o:Hidden("x"), "hidden x")
    o.Item = 3
    ASSERT_EQ(o.Item, 3)

    local i = Indexer()
    i[1] = 2
    ASSERT_EQ(i[1], 2)
    ASSERT_EQ(pcall(function() i[2] = "x" end), false)
    ASSERT_EQ(i.Count, 1)

    ASSERT_EQ(Struct().N, 5)
    ASSERT_EQ(Struct(3):Get(), 3)
    ASSERT_EQ(pcall(Struct(3).Get, nil), false) -- no self
    ASSERT_EQ(Plain().N, 0)
    ASSERT_EQ(pcall(Plain, 1), false)
end

function CMyTestCaseLuaCallCSCoverage.CaseShapes(self)
    local C = CS.Coverage
    shapes(C.Shapes, C.ShapesIndexer, C.ShapesStruct, C.ShapesPlain)
    ASSERT_EQ(C.ShapesCalls.Bytes(function(...)
        local n = select("#", ...)
        ASSERT_EQ(type(... or 0), "number")
        return n
    end), "0,2,1")
    -- A field that the class hides is set too, as reflection does.
    ASSERT_EQ(C.ShapesCalls.Fill({Own = 1, Inherited = 2, Twice = 3, Hidden = 4}), "1,3,0 2,3,4")
end

function CMyTestCaseLuaCallCSCoverage.CaseShapesReflected(self)
    local C = CS.Coverage
    shapes(C.ShapesReflected, C.ShapesIndexerReflected, C.ShapesStructReflected, C.ShapesPlainReflected)
    -- A key with the name of a static field does not change the static field.
    ASSERT_EQ(C.ShapesCalls.FillReflected({Own = 1, Inherited = 2, Twice = 3, Hidden = 4, OwnShared = 3}), "1,3,0 2,3,4,1")
end

-- C# gets the same string object for a short text that it has read before, and never the text of another one.
function CMyTestCaseLuaCallCSCoverage.CaseShortStrings(self)
    local S = CS.Coverage.ShortStrings
    local n32, n33 = ("n"):rep(32), ("n"):rep(33)
    for _, name in ipairs({"speed", n32}) do -- one after the other: their addresses can give them one place
        S.Same(name, name) -- kept from the second time on
        ASSERT_EQ(S.Same(name, name), true)
    end
    ASSERT_EQ(S.Same(n33, n33), false)
    for _ = 1, 3 do
        ASSERT_EQ(S.Codes("a\0b"), "97,0,98")
        ASSERT_EQ(S.Codes("a\0c"), "97,0,99")
        ASSERT_EQ(S.Codes("\0"), "0")
        ASSERT_EQ(S.Codes(""), "")
        ASSERT_EQ(S.Codes("\195\169"), "233")
        ASSERT_EQ(S.Codes("\195\131"), "195")
        ASSERT_EQ(S.Codes("\240\159\152\128"), "55357,56832")
        ASSERT_EQ(S.Codes("\233"), "65533") -- not UTF-8
        ASSERT_EQ(S.Codes("a\255"), "97,65533")
        ASSERT_EQ(S.Codes("a\254"), "97,65533")
    end
    -- More strings than places, all of one length, each three times. They end alike, so only the whole text tells them apart.
    local t = {}
    for i = 10000, 24999 do t[i] = i .. " place" end
    for i = 10000, 24999 do
        for _ = 1, 3 do
            if not S.Is(t[i], i, " place") then ASSERT_EQ(i, "another string") end
        end
    end
    -- Strings that die, so that others get their addresses.
    for i = 10000, 29999 do
        local s = i .. " again"
        if not (S.Is(s, i, " again") and S.Is(s, i, " again")) then ASSERT_EQ(i, "another string") end
        if i % 500 == 0 then collectgarbage() end
    end
    ASSERT_EQ(S.OtherEnvs(), "")
    ASSERT_EQ(S.Codes("a\0b"), "97,0,98")
end

-- LuaFunction.Call<T1> to Call<T1, T2, T3, T4> pass what params object[] passes.
function CMyTestCaseLuaCallCSCoverage.CaseCallOverloads(self)
    local C = CS.Coverage.CallOverloads
    local function describe(...)
        local out = {}
        for i = 1, select("#", ...) do
            local v = select(i, ...)
            local kind = type(v)
            if kind == "number" then kind = math.type and math.type(v) or kind end
            out[i] = kind .. " " .. (kind == "userdata" and tostring(v):gsub(": %-?%d+$", "") or kind == "string" and ("%q"):format(v) or tostring(v))
        end
        return table.concat(out, ","), select("#", ...)
    end
    ASSERT_EQ(C.Kinds(describe, {}), "")

    local lists = C.Lists(function(...)
        local out = {}
        for i = 1, select("#", ...) do
            local v = select(i, ...)
            out[i] = type(v) == "userdata" and "object" or type(v) == "number" and ("%g"):format(v) or tostring(v)
        end
        return table.concat(out, ","), "x"
    end)
    ASSERT_EQ(lists:gsub("String:", ""), table.concat({
        ";x", ";x", "nil;x", ";x", "a,b;x", "1,b,nil;x", "object,object;x", "object;x", "object;x", "nil;x",
        "a,b;x", "1,b,nil;x", ";x", "a,b;x", "object,object;x", "object,1;x",
        "1,2.5,c;x", "1,nil,true,4;x", "1,2,3,4,5;x"}, "|"))

    ASSERT_EQ(C.Raises(function(a, b) return a + b end, {}):gsub("%a+%d*:", ""), "600 3")

    local seen = {}
    local function nested(depth, text, half)
        if depth > 0 then
            local inner = C.Nested(nested, depth - 1)
            seen[#seen + 1] = inner
        end
        return depth, text, half
    end
    ASSERT_EQ(C.Nested(nested, 5), "3:5,in 5,5.5")
    ASSERT_EQ(table.concat(seen, " "), "3:0,in 0,0.5 3:1,in 1,1.5 3:2,in 2,2.5 3:3,in 3,3.5 3:4,in 4,4.5")
end

-- A [LuaCallCSharp] delegate called through generated code gives what one
-- called by reflection gives, errors included.
function CMyTestCaseLuaCallCSCoverage.CaseDelegateCalls(self)
    local C = CS.Coverage.DelegateCalls
    local function show(v)
        if type(v) ~= "userdata" then return type(v) .. ":" .. tostring(v) end
        local ok, x = pcall(function() return v.X .. ";" .. v.Y end)
        return ok and x or "object"
    end
    local function call(name, ...)
        local function pack(...) return {n = select("#", ...), ...} end
        local results = pack(pcall(C.Make(name), ...))
        local out = {}
        for i = 1, results.n do out[i] = show(results[i]) end
        local text = table.concat(out, " ")
        return (text:gsub("\n.*", ""):gsub("Plain", "Bound")) -- without the stack trace
    end
    local function same(name, ...)
        local bound, plain = call("Bound" .. name, ...), call("Plain" .. name, ...)
        ASSERT_EQ(bound, plain)
        return bound
    end
    local at, plainAt = CS.Coverage.PackedPoint(1, 2), CS.Coverage.BoxedPoint()
    plainAt.X, plainAt.Y = 3, 4
    local friday = 5

    ASSERT_TRUE(same("Mix", 1, "abc", at, 1.5, 10, 20):find("2;4", 1, true) ~= nil)
    same("Mix", 1, "abc", at, 1.5)
    same("Mix", 1, nil, {X = 5, Y = 6}, 1)
    same("Mix", 1, "abc")
    same("Mix", "x", 5, at, 1.5)
    same("Mix", 2.5, "abc", at, 1.5)
    same("Mix", 1, "abc", "no struct", 1.5)
    same("Mix")

    ASSERT_EQ(same("Default", 1), "boolean:true string:1,5,c")
    same("Default", 1, 2)
    same("Default", 1, 2, "x")
    ASSERT_EQ(call("BoundDefault", "x"):find("invalid arguments to Coverage.BoundDefault", 1, true) ~= nil, true)
    ASSERT_EQ(call("PlainDefault", "x"):find("invalid arguments to Coverage.BoundDefault", 1, true) ~= nil, true)

    ASSERT_EQ(same("Object", "o", plainAt, friday, 7), "boolean:true string:o,3,Friday,7")
    same("Object", nil, plainAt, friday, nil)
    same("Object", at, {X = 1}, 5)
    same("Object", at, nil, friday, nil)
    same("Object", at, plainAt, nil, nil)
    same("Object")

    -- Both listeners of a multicast delegate, a target that is gone, and no delegate.
    C.Sum = 0
    ASSERT_EQ(same("Twice", 4), "boolean:true")
    ASSERT_EQ(C.Sum, 16)
    ASSERT_TRUE(same("Throws", 9):find("c# exception:System.ObjectDisposedException", 1, true) ~= nil)
    same("Number")
    same("Number", nil)
    same("Number", "x")
    same("Number", 1, 2, 3)

    if not CS.LuaTestCommon.NoReflection() and CS.XLua.DelegateBridge.Gen_Flag then
        local number = C.Make("BoundNumber")
        local bytes = CS.StaticPusherStructFlags.Allocated(function(n) for i = 1, n do number(i) end end, 2000)
        ASSERT_EQ(bytes < 2000 or bytes, true)
    end
end

-- An indexer by an integer takes integers only: any other key is the name of a member or an error.
function CMyTestCaseLuaCallCSCoverage.CaseIndexerByInteger(self)
    local C = CS.Coverage
    for _, o in ipairs({ C.ByInt(), C.ByIntChild() }) do
        ASSERT_EQ(o[0], "at 0")
        ASSERT_EQ(o[-5], "at -5")
        ASSERT_EQ(o[7.0], "at 7")
        ASSERT_EQ(o[2147483647], "at 2147483647")
        ASSERT_EQ(o.Name, "member")
        ASSERT_EQ(o.Missing, nil)
        ASSERT_EQ(o["1"], nil)
        ASSERT_EQ(o[true], nil)
        ASSERT_EQ(pcall(function() return o[1.5] end) and o[1.5], nil)
        local ok, text = pcall(function() return o[13] end)
        ASSERT_EQ(ok, false)
        ASSERT_EQ(text:find("no 13", 1, true) ~= nil, true)
        o[3] = "x"
        ASSERT_EQ(o.Name, "3x")
    end
    ASSERT_EQ(C.ByIntChild().Own, 1)
    ASSERT_EQ(C.ByByte()[200], 200)
    if not debug.getmetatable then return end -- release players reduce debug (XLUA_REDUCED_DEBUG)
    local index = debug.getmetatable(C.ByInt()).__index
    ASSERT_EQ(pcall(index, C.ByByte(), 1) and index(C.ByByte(), 1) or nil, nil)
    ASSERT_EQ(pcall(index, {}, 1) and index({}, 1) or nil, nil)
end

-- An index outside int is refused. It was cut to 32 bits: a[2^32] read and wrote
-- element 0. The same for the position in a list, in every way to bind it. The
-- int of any other indexer is a key and wraps: a hash or a colour is ordinary there.
function CMyTestCaseLuaCallCSCoverage.CaseIndexOutsideInt(self)
    local C = CS.Coverage
    local outside = { 2^31, 2^32, -2^32, 2^40 + 1, 2^53, -2^31 - 1 }

    for _, a in ipairs({ C.Probe.Doubles(), C.Probe.Decimals(), C.Probe.Strings() }) do
        local first = a[0]
        for _, i in ipairs(outside) do
            local text = "index out of range! i =" .. string.format("%.0f", i) .. ", array.Length=" .. a.Length
            expectError(text, function() return a[i] end)
            expectError(text, function() a[i] = a[1] end)
        end
        for _, i in ipairs({ 0.5, 1.5, 0/0, 1/0 }) do
            expectError("number has no integer representation", function() return a[i] end)
            expectError("number has no integer representation", function() a[i] = a[1] end)
        end
        -- as text: a build without reflection has no == for System.Decimal
        ASSERT_EQ(tostring(a[0]), tostring(first))
        ASSERT_EQ(tostring(a[1.0]), tostring(a[1]))
        expectError("", function() return a[-1] end)
    end
    -- pairs of an array: a control value that no element has ends the loop.
    if rawget(_G, "jit") == nil then
        local a = C.Probe.Doubles()
        local next = pairs(a)
        ASSERT_EQ(next(a, 0), 1)
        ASSERT_EQ(next(a, 2^32), nil)
        ASSERT_EQ(next(a, math.maxinteger), nil)
    end

    local reflection = not CS.LuaTestCommon.NoReflection()
    local lists = { C.ListGenerated() }
    if reflection then
        lists[2], lists[3], lists[4] = C.ListEmitted(), C.Keyed.Reflected(), C.ReflectedCalls.Ints()
    end
    for _, o in ipairs(lists) do
        if reflection and o.Count == 0 then o:Add(4) end -- List<int> has no bindings of its own
        o[0] = 5
        for _, i in ipairs(outside) do
            local text = "index " .. string.format("%.0f", i) .. " is outside the range of int"
            expectError(text, function() return o[i] end)
            expectError(text, function() o[i] = 7 end)
        end
        ASSERT_EQ(o[0], 5)
    end

    if not CS.BridgeHardening.Defines.StrictIntRange() then
        local colour, signed = 0xFF8800FF, 0xFF8800FF - 2^32
        ASSERT_EQ(C.ByInt()[colour], "at " .. string.format("%.0f", signed))
        if reflection then
            for _, o in ipairs({ C.ShapesIndexerReflected(), CS.Upstream.EnvReflectionCache.Make() }) do
                o[colour] = 3
                ASSERT_EQ(o[signed], 3)
                ASSERT_EQ(o[colour], 3)
            end
            local d = C.Keyed.Dictionary()
            d[colour] = "red"
            ASSERT_EQ(d[signed], "red")
            local keyed = C.Keyed()
            keyed:Add(string.format("%.0f", signed))
            ASSERT_EQ(keyed[colour], string.format("%.0f", signed))
            -- Its int is the key, also where the linker saw no C# that calls this indexer (KeyIndexerXml).
            keyed:Add("5")
            ASSERT_EQ(keyed[5], "5")
            expectError("", function() return keyed[1] end)
        end
    end
end

-- The fields of a packed struct, which xlua.c reads and writes, are those of a
-- class with the same fields, which C# does: values, conversions and errors.
function CMyTestCaseLuaCallCSCoverage.CaseStructFields(self)
    local C = CS.Coverage
    local names = { "I1", "U1", "I2", "U2", "Ch", "I4", "U4", "I8", "U8", "F4", "F8", "B1" }
    local values = { 0, 1, -1, 2, 127, 128, -128, -129, 255, 256, 32767, 32768, -32769, 65535, 65536,
        2147483647, 2147483648, -2147483648, -2147483649, 4294967295, 4294967296, 1.5, 3.0, 1e300, 0/0, 1/0, 2^53,
        true, false, "12", "x", {}, print }
    if math.type then values[#values + 1] = math.maxinteger values[#values + 1] = math.mininteger end
    local struct, class = C.FieldKinds(), C.FieldKindsClass()
    local function same(a, b) return tostring(a) == tostring(b) and type(a) == type(b) and (not math.type or math.type(a) == math.type(b)) end
    for _, name in ipairs(names) do
        ASSERT_EQ(same(struct[name], class[name]) or name, true)
        for i = 1, #values + 1 do -- the last is nil
            local a = pcall(function() struct[name] = values[i] end)
            local b = pcall(function() class[name] = values[i] end)
            local good = a == b and same(struct[name], class[name])
            ASSERT_EQ(good or name .. " = " .. tostring(values[i]) .. ": " .. tostring(struct[name]) .. " " .. tostring(class[name]), true)
        end
        for _, other in ipairs(names) do
            ASSERT_EQ(same(struct[other], class[other]) or name .. " changes " .. other, true)
        end
    end
    struct = C.FieldKinds()
    struct.I4 = 7
    struct.F4 = 2.5
    struct.B1 = true
    struct.At = C.PackedPoint(3, 4)
    ASSERT_EQ(struct.At.Y, 4)
    ASSERT_EQ(struct.I4, 7)
    ASSERT_EQ(struct.Sum, 9.5)
    ASSERT_EQ(C.FieldCalls.Read(struct), "7,0,2.5,True")
    ASSERT_EQ(C.FieldCalls.Kinds.B1, true)
    ASSERT_EQ(pcall(function() return struct.Nothing.x end), false)
    ASSERT_EQ(pcall(function() struct.Nothing = 1 end), false)

    local shared = C.SharedFields()
    shared.Whole = 0x01020304
    ASSERT_EQ(shared.Low, 4)
    shared.Low = 9
    ASSERT_EQ(shared.Whole, 0x01020309)

    local p = C.WithProperty()
    p.Level = 50
    p.Plain = 3
    ASSERT_EQ(p.Level, 10)
    ASSERT_EQ(C.FieldCalls.ReadLevel(p), 1003)

    -- Neither the layout of the struct in C# nor its order of fields counts.
    for _, name in ipairs({ "Tight", "Spread", "Auto" }) do
        local s = C[name .. "Layout"]()
        s.A = 200
        s.B = 2.5
        s.C = -7
        s.D = 123456789
        s.At = C.PackedPoint(3, 4)
        s.E = true
        s.At.X = 99 -- in a copy, as in C#
        ASSERT_EQ(C.FieldCalls["Read" .. name](s), "200,5,-7,123456789,3,4,True")
        ASSERT_EQ(s.A == 200 and s.B == 2.5 and s.C == -7 and s.D == 123456789 and s.At.X == 3 and s.At.Y == 4 and s.E, true)
    end

    -- Registering a type calls no property of the game.
    ASSERT_EQ(C.HoldsPicky().X, 0)
    local picky = C.PickyProperty()
    ASSERT_EQ(picky.X, 0)
    ASSERT_EQ(picky.Share, -50)

    local held = C.HeldFields(5)
    held.Count = 9
    held.Flag = 1 -- Flags.A, which the minimal preset does not bind
    ASSERT_EQ(held.Count, 9)
    ASSERT_EQ(held.FlagName, "A")
    ASSERT_EQ(held.Fixed, 6)
    ASSERT_EQ(held.Hidden, 7)
    ASSERT_EQ(pcall(function() held.Fixed = 1 end), false)
    ASSERT_EQ(held.Fixed, 6)

    local s = C.SameNames()
    s.X = 5
    s.Y = 1
    ASSERT_EQ(s.x, 10)
    s.x = 14
    ASSERT_EQ(s.X, 7)
    ASSERT_EQ(s.All, 65543)
    ASSERT_EQ(C.FieldCalls.ReadNames(s), 65543)
    if pcall(xlua.private_accessible, C.SameNames) then
        ASSERT_EQ(s.all, 65543)
        ASSERT_EQ(s.X, 7)
        s.X = 8
        ASSERT_EQ(s.all, 65544)
        ASSERT_EQ(s.Y, 1)
    end

    if not debug.getmetatable then return end -- release players reduce debug (XLUA_REDUCED_DEBUG)
    -- A getter must not take another type's userdata for the struct.
    local index = debug.getmetatable(struct).__index
    ASSERT_EQ(index(struct, "I4"), 7)
    ASSERT_EQ(pcall(index, p, "I4"), false)
    ASSERT_EQ(pcall(index, class, "I4"), false)
    ASSERT_EQ(pcall(index, io and io.stdout or {}, "I4"), false)
    ASSERT_EQ(pcall(index, 5, "I4"), false)

    -- With the source generator the getter is xlua.c's own, no C# function.
    local _, getters = debug.getupvalue(index, 2)
    local direct = type(getters) == "table" and type(rawget(getters, "I4")) == "userdata"
    ASSERT_EQ(direct, C.FieldCalls.SourceGenerated())
    if direct then
        ASSERT_EQ(type(rawget(getters, "At")), "function")
        local _, plain = debug.getupvalue(debug.getmetatable(p).__index, 2)
        ASSERT_EQ(type(rawget(plain, "Level")), "function")
        local _, both = debug.getupvalue(debug.getmetatable(shared).__index, 2)
        ASSERT_EQ(type(rawget(both, "Low")), "function")
    end
end

-- A struct with private fields and without references: Lua gets a copy of its bytes.
function CMyTestCaseLuaCallCSCoverage.CaseStructAsBytes(self)
    local C = CS.Coverage.RayHits
    local all = "4,-4,9,True,40,9223372036854775803,4"
    local ok, hit = C.Raycast(4)
    ASSERT_EQ(ok, true)
    ASSERT_EQ(hit:All(), all)
    ASSERT_EQ(C.Read(hit), all)
    ASSERT_EQ(C.ReadObject(hit), all)
    ASSERT_EQ(hit.Point.Y, -4)
    ASSERT_EQ(hit.Distance, 4.5)
    ASSERT_EQ(hit.Front, true)
    ASSERT_EQ(hit.Collider, "collider 40")
    ASSERT_EQ(hit.Weight, 1)

    -- Lua's copy changes, by a property and by a method, and the original does not.
    hit = C.Hits[1]
    hit.Distance = 7
    hit:Move(5)
    ASSERT_EQ(hit:All(), "7,3,14,True,20,9223372036854775805,2")
    ASSERT_EQ(C.Hits[1]:All(), "2,-2,5,True,20,9223372036854775805,2")
    ASSERT_EQ(C.Closer(hit).Distance, 6)
    ASSERT_EQ(hit.Distance, 6)
    C.Hits[2] = hit
    ASSERT_EQ(C.Hits[2]:All(), "7,3,12,True,20,9223372036854775805,2")
    C.Hits[2] = CS.Coverage.RayHit(3)
    if not CS.LuaTestCommon.NoReflection() then -- which has no List without bindings
        ASSERT_EQ(C.List[0]:All(), "1,-1,3,False,10,9223372036854775806,1")
    end
    ASSERT_EQ(C.Nearest, nil)
    C.Nearest = hit
    ASSERT_EQ(C.Nearest:All(), C.Read(hit))
    C.Nearest = nil
    ASSERT_EQ(C.DayOf(C.Day(24)), 24)

    -- What is no such struct raises.
    for _, wrong in ipairs({ C.Other(), CS.Coverage.PackedPoint(1, 2), "x", 5 }) do
        ASSERT_EQ(pcall(C.Read, wrong), false)
    end
    -- A table has no field to set, as without [GCOptimize].
    ASSERT_EQ(pcall(C.Read, { Nothing = 1 }), not CS.LuaTestCommon.NoReflection())
    ASSERT_EQ(pcall(C.Read, nil), false)

    if not CS.LuaTestCommon.NoReflection() and CS.XLua.DelegateBridge.Gen_Flag then
        local bytes = CS.StaticPusherStructFlags.Allocated(function(n)
            for i = 1, n do
                local _, hit = C.Raycast(i)
                local x = hit.Distance
            end
        end, 2000)
        ASSERT_EQ(bytes < 2000 or bytes, true)
    end
end
