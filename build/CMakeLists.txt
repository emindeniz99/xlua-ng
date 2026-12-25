# Tencent is pleased to support the open source community by making xLua available.
# Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
# Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
# http://opensource.org/licenses/MIT
# Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.

cmake_minimum_required(VERSION 3.22...4.4)

# macOS plugins run on macOS 12.0 and later (build/README.md, "macOS and iOS
# deployment targets"). Without a target, Xcode and clang build for the macOS
# of the build machine, and Unity cannot load the plugin on anything older.
# 12.0 is the lowest target Xcode 27 builds, and what Unity 6000.3 requires.
# A -DCMAKE_OSX_DEPLOYMENT_TARGET or MACOSX_DEPLOYMENT_TARGET in the
# environment wins; toolchain files (iOS, Android) set their own. FORCE
# replaces the empty value that a build directory configured before this
# default has in its cache. Test/Native/check_apple_minos.py checks the result.
if (CMAKE_HOST_APPLE AND NOT CMAKE_TOOLCHAIN_FILE AND NOT CMAKE_SYSTEM_NAME
        AND "${CMAKE_OSX_DEPLOYMENT_TARGET}" STREQUAL "" AND "$ENV{MACOSX_DEPLOYMENT_TARGET}" STREQUAL "")
    set(CMAKE_OSX_DEPLOYMENT_TARGET 12.0 CACHE STRING "Minimum macOS version of the plugin" FORCE)
endif ()

project(XLua)

# The make_*.sh scripts run `cmake --build ... --config Release`, which only
# multi-config generators (Visual Studio, Xcode) honour. Without this default a
# Makefile or Ninja build has no CMAKE_BUILD_TYPE and compiles without -O.
get_property(XLUA_MULTI_CONFIG GLOBAL PROPERTY GENERATOR_IS_MULTI_CONFIG)
if (NOT XLUA_MULTI_CONFIG AND NOT CMAKE_BUILD_TYPE)
    set(CMAKE_BUILD_TYPE Release CACHE STRING "Build type (default Release)" FORCE)
endif ()

# All C sources (xLua's own and the vendored libraries) compile as C17. GNU
# extensions stay on (gnu17), because Lua's POSIX build needs declarations
# such as popen and mkstemp. Assets/Plugins/WebGL/xlua_webgl.cpp includes the
# same files in a C++ translation unit, so xLua's own C must also stay valid C++.
# C17 rather than C23: Unity 2021.3 builds WebGL with Emscripten 2.0.19 (clang
# 13), which cannot compile C23.
set(CMAKE_C_STANDARD 17)
set(CMAKE_C_STANDARD_REQUIRED ON)

# Desktop Windows links the static C runtime, like LuaJIT's msvcbuild_mt.bat.
if (MSVC AND NOT CMAKE_SYSTEM_NAME STREQUAL "WindowsStore")
    set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")
endif ()

# Reproducible builds (build/README.md, "Reproducible builds"): the same sources
# and options give the same bytes in any checkout and build directory. The
# directory of this file (build/ of the repository) becomes "build" and the
# build directory "." in debug information, __FILE__ and assertion messages;
# the build directory's mapping comes last so that it wins when it lies inside
# build/, as the make_* scripts put it (GCC and Clang take the last match).
# Without it the NDK's -g put both absolute paths into the DWARF and the GNU
# build ID of the Android libraries. __DATE__, __TIME__ and __TIMESTAMP__ are
# errors in every C file (none uses them today). MSVC gets /Brepro (no
# timestamps in objects and DLLs) and /pathmap where cl.exe knows it; each flag
# a compiler does not take is skipped. Test/Native/repro_check.py checks it.
# Every target defined below gets these, the test interpreter included.
include(CheckCCompilerFlag)
if (MSVC)
    check_c_compiler_flag ("/Brepro" XLUA_HAS_BREPRO)
    if (XLUA_HAS_BREPRO)
        add_compile_options (/Brepro)
    endif ()
    include (CheckLinkerFlag)
    check_linker_flag (C "/Brepro" XLUA_HAS_LINK_BREPRO)
    if (XLUA_HAS_LINK_BREPRO)
        add_link_options (/Brepro)
    endif ()
    # A forward slash: check_c_compiler_flag evaluates the flag again as CMake
    # code, where "C:\a" is an invalid escape that stops configure.
    check_c_compiler_flag ("/pathmap:C:/a=b" XLUA_HAS_PATHMAP)
    if (XLUA_HAS_PATHMAP)
        file (TO_NATIVE_PATH "${CMAKE_CURRENT_SOURCE_DIR}" xlua_native_source_dir)
        file (TO_NATIVE_PATH "${CMAKE_CURRENT_BINARY_DIR}" xlua_native_binary_dir)
        add_compile_options ("/pathmap:${xlua_native_source_dir}=build" "/pathmap:${xlua_native_binary_dir}=.")
    endif ()
    message (STATUS "Reproducible build flags: /Brepro ${XLUA_HAS_BREPRO} (link ${XLUA_HAS_LINK_BREPRO}), /pathmap ${XLUA_HAS_PATHMAP}")
else ()
    check_c_compiler_flag ("-ffile-prefix-map=/a=b" XLUA_HAS_FILE_PREFIX_MAP)
    if (XLUA_HAS_FILE_PREFIX_MAP)
        add_compile_options ("-ffile-prefix-map=${CMAKE_CURRENT_SOURCE_DIR}=build"
                             "-ffile-prefix-map=${CMAKE_CURRENT_BINARY_DIR}=.")
    else ()
        # GCC before 8 and Clang before 10 have the two halves only.
        foreach (xlua_map_kind debug macro)
            string (TOUPPER "XLUA_HAS_${xlua_map_kind}_PREFIX_MAP" xlua_map_var)
            check_c_compiler_flag ("-f${xlua_map_kind}-prefix-map=/a=b" ${xlua_map_var})
            if (${xlua_map_var})
                add_compile_options ("-f${xlua_map_kind}-prefix-map=${CMAKE_CURRENT_SOURCE_DIR}=build"
                                     "-f${xlua_map_kind}-prefix-map=${CMAKE_CURRENT_BINARY_DIR}=.")
            endif ()
        endforeach ()
    endif ()
    check_c_compiler_flag ("-Werror=date-time" XLUA_HAS_DATE_TIME_ERROR)
    if (XLUA_HAS_DATE_TIME_ERROR)
        add_compile_options (-Werror=date-time)
    endif ()
    # Apple's linker writes the absolute path of every object file into a
    # library built with debug information (the OSO entries dsymutil reads);
    # -oso_prefix makes them relative to the build directory. Release builds
    # have no debug information and no such entries.
    if (APPLE)
        include (CheckLinkerFlag)
        check_linker_flag (C "-Wl,-oso_prefix,/" XLUA_HAS_OSO_PREFIX)
        if (XLUA_HAS_OSO_PREFIX)
            add_link_options ("-Wl,-oso_prefix,${CMAKE_CURRENT_BINARY_DIR}/")
        endif ()
    endif ()
endif ()


option ( UINT_ESPECIALLY "using custom ulong" OFF )
option ( USING_LUAJIT "using luajit" OFF )
option ( LUAC_COMPATIBLE_FORMAT "compatible format" OFF )
set ( XLUA_SANITIZE "" CACHE STRING "Comma-separated -fsanitize list for test builds, e.g. address,undefined" )
option ( XLUA_COVERAGE "Clang source-based coverage of xLua's own C files for test builds" OFF )
option ( XLUA_APICHECK "Lua C API argument checks (LUA_USE_APICHECK, with assert kept on) for test builds" OFF )
# Presets (docs/design/presets.md): legacy, the default, and minimal build the
# C# bridge on top of xlua_core.c; core builds xlua_core.c and LuaScript's
# sandbox without the bridge (docs/design/core-luascript.md). A preset sets the defaults of the
# native options below (build/xlua_presets.cmake); the file selection
# (XLUA_SOURCES) follows it too. Like the options, it takes its default from the
# environment variable of the same name (XLUA_PRESET=minimal
# build/make_android_lua55.sh).
if (DEFINED ENV{XLUA_PRESET} AND NOT "$ENV{XLUA_PRESET}" STREQUAL "")
    set (XLUA_PRESET_DEFAULT "$ENV{XLUA_PRESET}")
else ()
    set (XLUA_PRESET_DEFAULT legacy)
endif ()
set ( XLUA_PRESET "${XLUA_PRESET_DEFAULT}" CACHE STRING "legacy (default), minimal or core: the native file set and the defaults of the native options (docs/design/presets.md)" )
set_property ( CACHE XLUA_PRESET PROPERTY STRINGS legacy minimal core )
if (NOT XLUA_PRESET MATCHES "^(legacy|minimal|core)$")
    message(FATAL_ERROR "XLUA_PRESET must be legacy, minimal or core, not ${XLUA_PRESET}")
endif ()
# The options keep the values the cache has, so a build directory stays with the
# preset it was first configured with.
if (DEFINED XLUA_PRESET_CONFIGURED AND NOT XLUA_PRESET STREQUAL XLUA_PRESET_CONFIGURED)
    message(FATAL_ERROR "This build directory was configured with XLUA_PRESET=${XLUA_PRESET_CONFIGURED}; its cached options keep that preset's values. Use a fresh build directory for XLUA_PRESET=${XLUA_PRESET}.")
endif ()
if (DEFINED XLUA_PRESET_CONFIGURED AND DEFINED ENV{XLUA_PRESET} AND NOT "$ENV{XLUA_PRESET}" STREQUAL ""
        AND NOT "$ENV{XLUA_PRESET}" STREQUAL XLUA_PRESET)
    message(FATAL_ERROR "The environment asks for XLUA_PRESET=$ENV{XLUA_PRESET}, but this build directory was configured with XLUA_PRESET=${XLUA_PRESET}. Use a fresh build directory (the make_* scripts: XLUA_VARIANT=<name>).")
endif ()
if (DEFINED XLUA_PRESET_CONFIGURED)
    set (XLUA_RECONFIGURE ON)   # xlua_presets.cmake, xlua_env_option_changed
endif ()
set ( XLUA_PRESET_CONFIGURED "${XLUA_PRESET}" CACHE INTERNAL "The preset this build directory was configured with" )
message (STATUS "Preset: ${XLUA_PRESET}")
include (${CMAKE_CURRENT_SOURCE_DIR}/xlua_presets.cmake)
set (xlua_preset_XLUA_WERROR OFF)

# XLUA_WERROR and XLUA_HARDEN take their default from the environment variable of
# the same name, so CI and the make_* scripts can switch them without editing
# every cmake call. An explicit -D or an existing cache entry wins.
xlua_option_default (XLUA_WERROR)
xlua_option_default (XLUA_HARDEN)
xlua_option_default (XLUA_CHEAP_HARDEN)
option ( XLUA_WERROR "Turn warnings in xLua's own C files into errors (CI)" ${XLUA_WERROR_DEFAULT} )
option ( XLUA_HARDEN "Compiler hardening: stack protector, branch protection, auto-var-init, fortify, CFG" ${XLUA_HARDEN_DEFAULT} )
option ( XLUA_CHEAP_HARDEN "The cheap hardening set (on in every preset): -fno-delete-null-pointer-checks for every C file, -ftrivial-auto-var-init=zero for xLua's own files" ${XLUA_CHEAP_HARDEN_DEFAULT} )
# Size flags measured in build/FLAGS.md: on for Android and OpenHarmony (clang
# and lld), off elsewhere until they are measured there.
if (ANDROID OR CMAKE_SYSTEM_NAME STREQUAL "OHOS")
    set (XLUA_SIZE_FLAGS_DEFAULT ON)
else ()
    set (XLUA_SIZE_FLAGS_DEFAULT OFF)
endif ()
option ( XLUA_SIZE_FLAGS "-O3 for XLUA_HOT_FILES and -Oz for the rest, identical code folding, packed relocations (Android API 23 to 27)" ${XLUA_SIZE_FLAGS_DEFAULT} )
set ( XLUA_HOT_FILES
    # The VM, calls, tables, GC, strings, the C API, closures, numbers.
    lvm.c ldo.c ltable.c lgc.c lstring.c lapi.c lfunc.c lobject.c
    # String patterns and formatting, luaL_Buffer, allocation, metamethods, table.sort.
    lstrlib.c lauxlib.c lmem.c ltm.c ltablib.c
    # The compiler and the bytecode loader.
    llex.c lparser.c lcode.c lundump.c lzio.c
    # The bridge and the core layer under it, which holds the C# function
    # trampolines (compiled at -O3 with xlua.c until the split, build/FLAGS.md).
    xlua.c xlua_core.c xlua_small_blocks.c
    CACHE STRING "Source file names that XLUA_SIZE_FLAGS compiles at -O3 (build/FLAGS.md)" )
mark_as_advanced ( XLUA_HOT_FILES )
option ( XLUA_ICF "With XLUA_SIZE_FLAGS: identical code folding (-Wl,--icf=all)" ${xlua_preset_XLUA_ICF} )
# XLUA_EXPORTS takes its default from the preset and the environment variable of
# the same name.
if (DEFINED ENV{XLUA_EXPORTS} AND NOT "$ENV{XLUA_EXPORTS}" STREQUAL "")
    set (XLUA_EXPORTS_DEFAULT "$ENV{XLUA_EXPORTS}")
    xlua_env_option_changed (XLUA_EXPORTS "${XLUA_EXPORTS_DEFAULT}")
else ()
    set (XLUA_EXPORTS_DEFAULT "${xlua_preset_XLUA_EXPORTS}")
endif ()
set ( XLUA_EXPORTS "${XLUA_EXPORTS_DEFAULT}" CACHE STRING "all: export the whole Lua and xLua API; managed: only what LuaDLL.cs imports (build/xlua_exports.txt; the core preset: build/xlua_core_exports.txt) and XLUA_EXPORTS_EXTRA" )
set_property ( CACHE XLUA_EXPORTS PROPERTY STRINGS all managed )
set ( XLUA_EXPORTS_EXTRA "" CACHE STRING "With XLUA_EXPORTS=managed: more functions to export, for native plugins that call them" )
# C modules that register themselves in package.preload from luaopen_xlua
# (build/xlua.c), so LuaDLL.cs imports nothing for them. Off leaves the sources
# out of the library and nothing is registered; require "socket" then fails
# with "module 'socket' not found". Both are on unless the environment variable
# of the same name is OFF (or another false value), or the preset turns them off
# (minimal), so the make_* scripts take them from the environment; an explicit -D
# or an existing cache entry wins.
# XLUA_LEAK_CHECKER and XLUA_UINT64 (below) take their default the same way.
foreach (xlua_env_option XLUA_LUASOCKET XLUA_MIME XLUA_LEAK_CHECKER XLUA_UINT64)
    xlua_option_default (${xlua_env_option})
endforeach ()
option ( XLUA_LUASOCKET "Build LuaSocket and register socket.core and socket in package.preload" ${XLUA_LUASOCKET_DEFAULT} )
option ( XLUA_MIME "With XLUA_LUASOCKET: also build LuaSocket's mime.c and register mime.core and mime" ${XLUA_MIME_DEFAULT} )
# The leak checker of memory_leak_checker.c (xlua_report_table_size,
# xlua_report_object_relationship, xlua_registry_pointer, xlua_global_pointer),
# which General/LuaMemoryLeakChecker imports and Assets/XLua never calls. It walks
# Lua's internal object list, so it exists on Lua 5.3 to 5.5 only; LuaJIT never
# had it. Independent of XLUA_MEMORY_SNAPSHOT.
option ( XLUA_LEAK_CHECKER "Build the internal-header leak checker (xlua_report_*, General/LuaMemoryLeakChecker; Lua 5.3 to 5.5)" ${XLUA_LEAK_CHECKER_DEFAULT} )
# The uint64 table of i64lib.c (uint64.tostring, compare, divide, remainder, parse;
# on LuaJIT also the bitwise, shift and floor division helpers), which
# luaopen_i64lib sets as a global. OFF leaves the table out; the push and get
# functions the C# side imports (lua_pushint64, lua_touint64 ...) stay, so 64-bit
# integers keep all 64 bits either way. LuaJIT refuses OFF: there the int64
# userdata needs the table for unsigned text, comparison and division, and LuaEnv
# finds the userdata's metatable through uint64.parse (docs/MIGRATING.md).
option ( XLUA_UINT64 "Register the uint64 helper table from luaopen_i64lib (OFF is refused on LuaJIT)" ${XLUA_UINT64_DEFAULT} )
# The Lua standard libraries the library contains and luaL_openlibs (and with it
# luaopen_xlua) opens: "all", or a list of names from package, coroutine, table,
# io, os, string, math, utf8 and debug (LuaJIT: package, table, io, os, string,
# math, debug, bit, jit and ffi). The base library is always opened. A list leaves
# the other libraries' sources and Lua's linit.c out (xlua_libs.c opens the list
# instead), so their luaopen_* functions are not in the library. The legacy
# preset needs package (LuaEnv's searchers) and debug (the error handler's
# debug.traceback). The environment variable of the same name gives the default,
# with commas or semicolons: XLUA_LIBS=package,debug,string,table,math
# build/make_android_lua55.sh.
if (DEFINED ENV{XLUA_LIBS} AND NOT "$ENV{XLUA_LIBS}" STREQUAL "")
    string (REPLACE "," ";" XLUA_LIBS_DEFAULT "$ENV{XLUA_LIBS}")
    xlua_env_option_changed (XLUA_LIBS "${XLUA_LIBS_DEFAULT}")
else ()
    set (XLUA_LIBS_DEFAULT "${xlua_preset_XLUA_LIBS}")
endif ()
set ( XLUA_LIBS "${XLUA_LIBS_DEFAULT}" CACHE STRING "Lua standard libraries to build and open: all, or a list such as package;debug;string;table;math (base is always opened)" )
# Parts of the libraries that the minimal preset leaves out (docs/design/presets.md).
# OFF compiles the vendored loslib.c, loadlib.c and lbaselib.c without them (the
# xlua-ng guards of build/LUA_PATCHES.md), so their code is not in the library:
#   XLUA_OS_FULL  OFF: os has only time, clock, date and difftime (no exit, getenv,
#                 remove, rename, setlocale, tmpname);
#   XLUA_LOADLIB  OFF: no package.loadlib, no C searchers and no dlopen (libdl);
#                 require keeps the preload and Lua searchers and xLua's loaders;
#   XLUA_DOFILE   OFF: no dofile and loadfile.
# On LuaJIT, whose libraries come from libluajit.a, xlua_libs.c removes the same
# fields when it opens the libraries; the code stays. Like the options above,
# each takes its default from the environment variable of the same name.
foreach (xlua_env_option XLUA_OS_FULL XLUA_LOADLIB XLUA_DOFILE)
    xlua_option_default (${xlua_env_option})
endforeach ()
option ( XLUA_OS_FULL "The whole os library; OFF keeps only os.time, clock, date and difftime" ${XLUA_OS_FULL_DEFAULT} )
option ( XLUA_LOADLIB "package.loadlib, the C searchers and dlopen; OFF leaves them out" ${XLUA_LOADLIB_DEFAULT} )
option ( XLUA_DOFILE "dofile and loadfile; OFF leaves them out" ${XLUA_DOFILE_DEFAULT} )
# The memory snapshot walk (xlua_memory_snapshot in memory_leak_checker.c) behind
# LuaEnv.TakeMemorySnapshot(), which only the Editor and development builds
# compile. On for the desktop plugins the Editor loads (macOS, Windows, Linux)
# and for static libraries (iOS, tvOS, visionOS), whose players drop the walk
# when nothing calls it; off for the shared libraries that ship in players
# (Android, OpenHarmony, UWP) and for Switch, where it would cost about 7.5 KB
# in every release build (build/SIZE.md). The minimal preset turns it off
# everywhere. The environment variable of the same name overrides the default
# (XLUA_MEMORY_SNAPSHOT=ON build/make_android_lua55.sh for a development Android
# build); an explicit -D or an existing cache entry wins.
xlua_option_default (XLUA_MEMORY_SNAPSHOT)
option ( XLUA_MEMORY_SNAPSHOT "Build the memory snapshot walk for LuaEnv.TakeMemorySnapshot() (Editor and development builds)" ${XLUA_MEMORY_SNAPSHOT_DEFAULT} )

find_path(XLUA_PROJECT_DIR NAMES SConstruct
    PATHS 
    ${CMAKE_SOURCE_DIR}
    NO_DEFAULT_PATH
    )

MARK_AS_ADVANCED(XLUA_PROJECT_DIR)

if (NOT LUA_VERSION)
    set(LUA_VERSION "5.5.1")
endif()

if (XLUA_PRESET STREQUAL "core" AND (USING_LUAJIT OR NOT LUA_VERSION MATCHES "^5[.][45][.]"))
    message(FATAL_ERROR "XLUA_PRESET=core needs Lua 5.4 or 5.5 (-DLUA_VERSION=5.5.1 or 5.4.9); LuaJIT and Lua 5.3 have no core preset")
endif ()
# LuaScript's native sandbox (build/xlua_core_sandbox.c: xlua_core_open and the
# other sandbox exports, core-luascript.md section 4). The core preset is that
# layer and always builds it; the bridge presets add it with this option, so that
# LuaScript and LuaEnv can share one plugin. Off in legacy and minimal for now
# (provisional), which keeps their libraries as they were. Lua 5.4 and 5.5 only.
xlua_option_default (XLUA_LUASCRIPT)
option ( XLUA_LUASCRIPT "Build LuaScript's native sandbox (xlua_core_open ...) into the bridge presets; always on in the core preset (Lua 5.4 and 5.5)" ${XLUA_LUASCRIPT_DEFAULT} )
if (XLUA_PRESET STREQUAL "core")
    set (XLUA_LUASCRIPT ON)
    # The core preset has no bridge, so the options of the bridge's parts must stay off.
    foreach (xlua_bridge_option XLUA_LUASOCKET XLUA_MIME XLUA_LEAK_CHECKER XLUA_UINT64 XLUA_MEMORY_SNAPSHOT)
        if (${xlua_bridge_option})
            message(FATAL_ERROR "XLUA_PRESET=core has no C# bridge: ${xlua_bridge_option} must be OFF")
        endif ()
    endforeach ()
endif ()
if (XLUA_LUASCRIPT AND (USING_LUAJIT OR NOT LUA_VERSION MATCHES "^5[.][45][.]"))
    message(FATAL_ERROR "XLUA_LUASCRIPT needs Lua 5.4 or 5.5 (-DLUA_VERSION=5.5.1 or 5.4.9)")
endif ()
# LuaScript's buffer library (build/xlua_core_buffer.c, core-luascript.md section
# 2.10, milestone 10): opened by LuaOptions.Libraries = ... | LuaLibs.Buffer. On in
# the core preset, off in legacy and minimal, which may turn it on together with
# XLUA_LUASCRIPT. Off leaves the library out; its two C exports stay and report
# that the build has no buffer. Takes its default from the environment like the
# options above.
xlua_option_default (XLUA_BUFFER)
option ( XLUA_BUFFER "LuaScript's buffer library (LuaLibs.Buffer); needs LuaScript's sandbox (XLUA_PRESET=core or XLUA_LUASCRIPT=ON)" ${XLUA_BUFFER_DEFAULT} )
if (XLUA_BUFFER AND NOT XLUA_LUASCRIPT)
    message(FATAL_ERROR "XLUA_BUFFER needs LuaScript's sandbox (XLUA_PRESET=core or XLUA_LUASCRIPT=ON)")
endif ()
message (STATUS "LuaScript sandbox: ${XLUA_LUASCRIPT}, buffer library: ${XLUA_BUFFER}")

if (LUAC_COMPATIBLE_FORMAT AND NOT USING_LUAJIT AND NOT LUA_VERSION MATCHES "^5[.]3[.]")
    message(FATAL_ERROR "LUAC_COMPATIBLE_FORMAT requires Lua 5.3; select -DLUA_VERSION=5.3.6")
endif()

set(LUA_SRC_PATH lua-${LUA_VERSION}/src)
set(LUAJIT_SRC_PATH luajit-2.1/src)
# Static LuaJIT library to link. Cross builds (make_android_luajit.sh) point this at a per-target copy.
set(LUAJIT_STATIC_LIB "${CMAKE_SOURCE_DIR}/${LUAJIT_SRC_PATH}/libluajit.a" CACHE FILEPATH "LuaJIT static library to link when USING_LUAJIT is ON")

if (USING_LUAJIT)
	# Vendored headers are SYSTEM headers, so the warnings set on xLua's own
	# files (below) reports only xLua's code. The search order is unchanged.
	include_directories(${CMAKE_SOURCE_DIR})
	include_directories(SYSTEM
	  ${LUAJIT_SRC_PATH}
	  ${CMAKE_CURRENT_BINARY_DIR}
	  ${THIRDPART_INC}
	)

	set ( LUA_CORE )
	set_property( SOURCE xlua.c xlua_core.c xlua_core_limits.c APPEND PROPERTY COMPILE_DEFINITIONS USING_LUAJIT )
	set ( LUA_LIB )

	# A 64-bit LuaJIT must be GC64: xlua_gl reads lua_State through lj_obj.h,
	# and xlua.c refuses LUAJIT_DISABLE_GC64 with an #error. A library built
	# without GC64 (msvcbuild_mt.bat nogc64) still links and then gives wrong
	# values. Only that mode defines lj_state_newstate (lj_state.c, lib_aux.c),
	# so its name in the library gives the mode away, with MSVC as well.
	if (CMAKE_SIZEOF_VOID_P EQUAL 8)
		if (WIN32 AND NOT CYGWIN)
			set ( xlua_luajit_lib "${CMAKE_SOURCE_DIR}/${LUAJIT_SRC_PATH}/lua51.lib" )
		else ()
			set ( xlua_luajit_lib "${LUAJIT_STATIC_LIB}" )
		endif ()
		if (EXISTS "${xlua_luajit_lib}")
			file ( STRINGS "${xlua_luajit_lib}" xlua_luajit_nogc64 REGEX "lj_state_newstate" LIMIT_COUNT 1 )
			if (xlua_luajit_nogc64)
				message ( FATAL_ERROR "${xlua_luajit_lib} is a 64-bit LuaJIT without GC64 (LUAJIT_DISABLE_GC64, "
					"msvcbuild_mt.bat nogc64), which xLua does not support. Rebuild it in GC64 mode, the default "
					"(build/README.md, \"LuaJIT GC64\")." )
			endif ()
		endif ()
	endif ()
else ()
	set ( LUA_IDSIZE 120 CACHE STRING "gives the maximum size for the description of the source." )

	# Lua 5.3 and 5.4 ship a luaconf.h.in template. Lua 5.5 ships a plain luaconf.h
	# (default LUA_IDSIZE 120) so Unity's WebGL build can compile the same sources
	# without CMake. LUA_IDSIZE is then passed as a compile definition instead.
	if (EXISTS ${CMAKE_CURRENT_SOURCE_DIR}/${LUA_SRC_PATH}/luaconf.h.in)
		configure_file ( ${LUA_SRC_PATH}/luaconf.h.in ${CMAKE_CURRENT_BINARY_DIR}/luaconf.h )
	else ()
		add_definitions ( -DLUA_IDSIZE=${LUA_IDSIZE} )
	endif ()

	# SYSTEM for the same reason as LuaJIT's headers above.
	include_directories(${CMAKE_SOURCE_DIR})
	include_directories(SYSTEM
		${LUA_SRC_PATH}
		${CMAKE_CURRENT_BINARY_DIR}
		${THIRDPART_INC}
	)

    aux_source_directory(${LUA_SRC_PATH} LUA_CORE)
    list(REMOVE_ITEM LUA_CORE ${LUA_SRC_PATH}/lua.c ${LUA_SRC_PATH}/luac.c)
	set ( LUA_LIB )

	# set ( LUA_CORE ${LUA_SRC_PATH}/lapi.c ${LUA_SRC_PATH}/lcode.c ${LUA_SRC_PATH}/lctype.c ${LUA_SRC_PATH}/ldebug.c ${LUA_SRC_PATH}/ldo.c ${LUA_SRC_PATH}/ldump.c
	#   ${LUA_SRC_PATH}/lfunc.c ${LUA_SRC_PATH}/lgc.c ${LUA_SRC_PATH}/llex.c ${LUA_SRC_PATH}/lmem.c ${LUA_SRC_PATH}/lobject.c ${LUA_SRC_PATH}/lopcodes.c ${LUA_SRC_PATH}/lparser.c
	#   ${LUA_SRC_PATH}/lstate.c ${LUA_SRC_PATH}/lstring.c ${LUA_SRC_PATH}/ltable.c ${LUA_SRC_PATH}/ltm.c ${LUA_SRC_PATH}/lundump.c ${LUA_SRC_PATH}/lvm.c ${LUA_SRC_PATH}/lzio.c )
	# set ( LUA_LIB ${LUA_SRC_PATH}/lauxlib.c ${LUA_SRC_PATH}/lbaselib.c ${LUA_SRC_PATH}/lbitlib.c ${LUA_SRC_PATH}/lcorolib.c ${LUA_SRC_PATH}/ldblib.c
	#   ${LUA_SRC_PATH}/liolib.c ${LUA_SRC_PATH}/lmathlib.c ${LUA_SRC_PATH}/loslib.c ${LUA_SRC_PATH}/lstrlib.c ${LUA_SRC_PATH}/ltablib.c ${LUA_SRC_PATH}/linit.c
	#   ${LUA_SRC_PATH}/lutf8lib.c ${LUA_SRC_PATH}/loadlib.c )
endif ()
# The test interpreter (XLUA_LUA_INTERPRETER) keeps every library.
set ( LUA_CORE_ALL ${LUA_CORE} )

# XLUA_LIBS: the standard libraries, their source files (PUC Lua) and the
# definition xlua_libs.c opens each one under.
if (USING_LUAJIT)
    set (xlua_known_libs package table io os string math debug bit jit ffi)
    set (xlua_other_libs coroutine utf8) # coroutine is part of LuaJIT's base library; utf8 does not exist
else ()
    set (xlua_known_libs package coroutine table io os string math utf8 debug)
    set (xlua_other_libs bit jit ffi)
endif ()
set (xlua_lib_file_package loadlib.c)
set (xlua_lib_file_coroutine lcorolib.c)
set (xlua_lib_file_table ltablib.c)
set (xlua_lib_file_io liolib.c)
set (xlua_lib_file_os loslib.c)
set (xlua_lib_file_string lstrlib.c)
set (xlua_lib_file_math lmathlib.c)
set (xlua_lib_file_utf8 lutf8lib.c)
set (xlua_lib_file_debug ldblib.c)
if (XLUA_LIBS MATCHES "^[ ]*[Aa][Ll][Ll][ ]*$")
    set (XLUA_LIBS_SELECTED ${xlua_known_libs})
    set (XLUA_LIBS_REDUCED OFF)
else ()
    set (XLUA_LIBS_SELECTED)
    foreach (xlua_lib ${XLUA_LIBS})
        string (STRIP "${xlua_lib}" xlua_lib)
        string (TOLOWER "${xlua_lib}" xlua_lib)
        if (xlua_lib STREQUAL "" OR xlua_lib STREQUAL "base" OR xlua_lib STREQUAL "_g")
            continue () # always opened
        elseif (xlua_lib IN_LIST xlua_known_libs)
            list (APPEND XLUA_LIBS_SELECTED ${xlua_lib})
        elseif (xlua_lib IN_LIST xlua_other_libs)
            message (STATUS "XLUA_LIBS: ${xlua_lib} does not apply to this runtime, ignored")
        else ()
            message (FATAL_ERROR "XLUA_LIBS: unknown library '${xlua_lib}'; use all or names from ${xlua_known_libs}")
        endif ()
    endforeach ()
    list (REMOVE_DUPLICATES XLUA_LIBS_SELECTED)
    # A list that names every library builds what "all" builds.
    set (XLUA_LIBS_REDUCED OFF)
    foreach (xlua_lib ${xlua_known_libs})
        if (NOT xlua_lib IN_LIST XLUA_LIBS_SELECTED)
            set (XLUA_LIBS_REDUCED ON)
        endif ()
    endforeach ()
endif ()
if (NOT XLUA_PRESET STREQUAL "core")
    foreach (xlua_lib package debug)
        if (NOT xlua_lib IN_LIST XLUA_LIBS_SELECTED)
            message (FATAL_ERROR "XLUA_LIBS: the ${XLUA_PRESET} preset needs ${xlua_lib} (LuaEnv's searchers use package, its error handler debug.traceback)")
        endif ()
    endforeach ()
else ()
    # LuaScript never opens these (core-luascript.md, section 3.8), so the core
    # library does not contain them.
    foreach (xlua_lib package io os debug)
        if (xlua_lib IN_LIST XLUA_LIBS_SELECTED)
            message (FATAL_ERROR "XLUA_LIBS: the core preset cannot contain ${xlua_lib}; use names from coroutine, table, string, math and utf8")
        endif ()
    endforeach ()
    # Core loads text only: the bytecode loader and dumper are replaced by
    # xlua_core_nobc.c (core-luascript.md, section 3.9).
    list (REMOVE_ITEM LUA_CORE ${LUA_SRC_PATH}/lundump.c ${LUA_SRC_PATH}/ldump.c)
endif ()
set (XLUA_LIBS_DEFINITIONS)
foreach (xlua_lib ${XLUA_LIBS_SELECTED})
    string (TOUPPER "${xlua_lib}" xlua_lib_upper)
    list (APPEND XLUA_LIBS_DEFINITIONS XLUA_LIB_${xlua_lib_upper})
endforeach ()
# The definitions of XLUA_OS_FULL, XLUA_LOADLIB and XLUA_DOFILE (OFF), for the
# vendored PUC Lua sources and, on LuaJIT, for xlua_libs.c.
set (XLUA_LIB_PART_DEFINITIONS)
if (NOT XLUA_OS_FULL)
    list (APPEND XLUA_LIB_PART_DEFINITIONS XLUA_OS_TIME_ONLY)
endif ()
if (NOT XLUA_LOADLIB)
    list (APPEND XLUA_LIB_PART_DEFINITIONS XLUA_NO_LOADLIB)
endif ()
if (NOT XLUA_DOFILE)
    list (APPEND XLUA_LIB_PART_DEFINITIONS XLUA_NO_DOFILE)
endif ()
# xlua_libs.c defines luaL_openlibs when the libraries are a subset, and on
# LuaJIT also when it removes the fields of a part that is off.
set (XLUA_LIBS_FILE ${XLUA_LIBS_REDUCED})
if (USING_LUAJIT AND XLUA_LIB_PART_DEFINITIONS)
    set (XLUA_LIBS_FILE ON)
endif ()
message (STATUS "os: ${XLUA_OS_FULL} (OFF: time, clock, date, difftime), package.loadlib: ${XLUA_LOADLIB}, dofile and loadfile: ${XLUA_DOFILE}")
if (XLUA_LIBS_REDUCED)
    # xlua_libs.c replaces linit.c, which references every library.
    if (NOT USING_LUAJIT)
        list (REMOVE_ITEM LUA_CORE ${LUA_SRC_PATH}/linit.c)
        foreach (xlua_lib ${xlua_known_libs})
            if (NOT xlua_lib IN_LIST XLUA_LIBS_SELECTED)
                list (REMOVE_ITEM LUA_CORE ${LUA_SRC_PATH}/${xlua_lib_file_${xlua_lib}})
            endif ()
        endforeach ()
    endif ()
endif ()
list (JOIN XLUA_LIBS_SELECTED ", " xlua_libs_text)
message (STATUS "Lua standard libraries: base, ${xlua_libs_text}")

set ( LUA_SOCKET
    luasocket/auxiliar.c
    luasocket/buffer.c
    luasocket/compat.c
    luasocket/except.c
    luasocket/inet.c
    luasocket/io.c
    luasocket/luasocket.c
    luasocket/mime.c
    luasocket/options.c
    luasocket/select.c
    luasocket/tcp.c
    luasocket/timeout.c
    luasocket/udp.c 
)

if ( WIN32 AND NOT CYGWIN )
    list (APPEND LUA_SOCKET luasocket/wsocket.c)
else ( )
    list (APPEND LUA_SOCKET luasocket/usocket.c)
endif ( )

# The Switch build never compiled LuaSocket.
if (NOT XLUA_LUASOCKET OR "${CMAKE_SYSTEM_NAME}" STREQUAL "Switch")
    set ( LUA_SOCKET )
    set ( XLUA_LUASOCKET OFF )
    set ( XLUA_MIME OFF )
else ()
    set_property( SOURCE xlua.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_LUASOCKET )
    if (XLUA_MIME)
        set_property( SOURCE xlua.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_MIME )
    else ()
        list (REMOVE_ITEM LUA_SOCKET luasocket/mime.c)
    endif ()
endif ()
message (STATUS "LuaSocket: ${XLUA_LUASOCKET}, mime: ${XLUA_MIME}")
if (NOT XLUA_MEMORY_SNAPSHOT)
    set_property( SOURCE memory_leak_checker.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_NO_MEMORY_SNAPSHOT )
endif ()
message (STATUS "Memory snapshot: ${XLUA_MEMORY_SNAPSHOT}")
if (USING_LUAJIT)
    set (XLUA_LEAK_CHECKER OFF) # needs PUC Lua's internal headers
endif ()
if (NOT XLUA_LEAK_CHECKER)
    set_property( SOURCE memory_leak_checker.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_NO_LEAK_CHECKER )
endif ()
message (STATUS "Leak checker: ${XLUA_LEAK_CHECKER}")
if (NOT XLUA_UINT64)
    if (USING_LUAJIT)
        message (FATAL_ERROR "XLUA_UINT64=OFF is not available on LuaJIT: its int64 userdata needs the uint64 table (build/README.md)")
    endif ()
    set_property( SOURCE i64lib.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_NO_UINT64 )
endif ()
message (STATUS "uint64 table: ${XLUA_UINT64}")

# xLua's own C files. XLUA_CORE_SOURCES is the native layer every preset
# builds; XLUA_BRIDGE_SOURCES is the C# bridge on top of it, which the legacy
# and minimal presets add (docs/design/core-luascript.md, section 3.1).
# XLUA_SOURCES is the set this preset compiles; the warning, coverage and size
# flags below apply to it.
set ( XLUA_CORE_SOURCES
    xlua_core.c
    xlua_core_limits.c
)
# LuaScript's sandbox, which opens the libraries the build contains (XLUA_LIB_<NAME>).
if (XLUA_LUASCRIPT)
    list (APPEND XLUA_CORE_SOURCES xlua_core_sandbox.c)
    set (xlua_sandbox_definitions)
    foreach (xlua_lib ${XLUA_LIBS_SELECTED})
        string (TOUPPER "${xlua_lib}" xlua_lib_upper)
        list (APPEND xlua_sandbox_definitions XLUA_LIB_${xlua_lib_upper})
    endforeach ()
    set_property( SOURCE xlua_core_sandbox.c APPEND PROPERTY COMPILE_DEFINITIONS ${xlua_sandbox_definitions} XLUA_SANDBOX )
    # xlua_core_limits.c: the stop check after a host function (xlua_core_check_stop).
    set_property( SOURCE xlua_core.c xlua_core_limits.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_SANDBOX )
    # The buffer exports are always there with the sandbox; XLUA_BUFFER adds the library.
    list (APPEND XLUA_CORE_SOURCES xlua_core_buffer.c)
    if (XLUA_BUFFER)
        # xlua_core.c: buffer arguments and results of host functions (the trampoline).
        set_property( SOURCE xlua_core.c xlua_core_sandbox.c xlua_core_buffer.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_BUFFER )
    endif ()
endif ()
if (XLUA_PRESET STREQUAL "core")
    # The bytecode stubs, and xlua_core.c without the bridge's trampolines and handler.
    list (APPEND XLUA_CORE_SOURCES xlua_core_nobc.c)
    # xlua_core_limits.c: no xlua.sethook profiler (xlua.c) to call from the hook.
    set_property( SOURCE xlua_core.c xlua_core_limits.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_CORE_ONLY )
endif ()

# Bytecode options (build/README.md, "Bytecode options"). Both are off in every
# preset and take their default from the environment variable of the same name.
#  - XLUA_BYTECODE_ONLY leaves Lua's compiler out (lparser.c, lcode.c, llex.c;
#    build/xlua_noparser.c stubs it), for projects that precompile every script:
#    a text chunk then fails with "text chunks are not supported in this build".
#    PUC Lua with the bridge only: LuaJIT's parser is inside libluajit.a, and
#    LuaScript's sandbox loads text.
#  - XLUA_TRUSTED_BYTECODE lets LuaScript's host entries load the host's own
#    precompiled chunks (xlua_core_call with XLUA_CORE_MODE_BINARY); the core preset then contains
#    Lua's lundump.c again. Scripts' load stays text only.
foreach (xlua_bytecode_option XLUA_BYTECODE_ONLY XLUA_TRUSTED_BYTECODE)
    if (NOT DEFINED xlua_preset_${xlua_bytecode_option})
        set (xlua_preset_${xlua_bytecode_option} OFF)
    endif ()
    xlua_option_default (${xlua_bytecode_option})
endforeach ()
option ( XLUA_BYTECODE_ONLY "Leave Lua's compiler out: only precompiled chunks load (PUC Lua 5.3 to 5.5, bridge presets)" ${XLUA_BYTECODE_ONLY_DEFAULT} )
option ( XLUA_TRUSTED_BYTECODE "LuaScript's xlua_core_call loads the host's precompiled chunks (XLUA_CORE_MODE_BINARY); core then contains lundump.c" ${XLUA_TRUSTED_BYTECODE_DEFAULT} )
if (XLUA_BYTECODE_ONLY)
    if (USING_LUAJIT)
        message (FATAL_ERROR "XLUA_BYTECODE_ONLY is not available on LuaJIT: its parser (lj_parse.c) is part of libluajit.a")
    endif ()
    if (XLUA_LUASCRIPT)
        message (FATAL_ERROR "XLUA_BYTECODE_ONLY cannot be combined with LuaScript's sandbox (XLUA_PRESET=core or XLUA_LUASCRIPT=ON), which loads text")
    endif ()
    list (REMOVE_ITEM LUA_CORE ${LUA_SRC_PATH}/lparser.c ${LUA_SRC_PATH}/lcode.c ${LUA_SRC_PATH}/llex.c)
    list (APPEND XLUA_CORE_SOURCES xlua_noparser.c)
    set_property( SOURCE xlua.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_BYTECODE_ONLY )
    # LuaEnv's own Lua source, precompiled into the library (build/README.md,
    # "Bytecode-only builds"; the generation is below the library target). Its
    # setup chunks are always there; the embedded modules, which C# defines
    # leave out, each have an option: on as the legacy preset's C# has them
    # (xlua.util, perf.profiler), off in minimal (XLUA_NO_UTIL, XLUA_NO_PROFILER),
    # and xlua.memory where the memory snapshot it calls is built. Like the other
    # options, each takes its default from the environment variable of the same name.
    if (XLUA_PRESET STREQUAL "minimal")
        set (xlua_preset_XLUA_BYTECODE_UTIL OFF)
        set (xlua_preset_XLUA_BYTECODE_PROFILER OFF)
    else ()
        set (xlua_preset_XLUA_BYTECODE_UTIL ON)
        set (xlua_preset_XLUA_BYTECODE_PROFILER ON)
    endif ()
    set (xlua_preset_XLUA_BYTECODE_MEMORY ${XLUA_MEMORY_SNAPSHOT})
    foreach (xlua_bytecode_option XLUA_BYTECODE_UTIL XLUA_BYTECODE_PROFILER XLUA_BYTECODE_MEMORY)
        xlua_option_default (${xlua_bytecode_option})
    endforeach ()
    option ( XLUA_BYTECODE_UTIL "With XLUA_BYTECODE_ONLY: precompiled xlua.util for LuaEnv (C# without XLUA_NO_UTIL)" ${XLUA_BYTECODE_UTIL_DEFAULT} )
    option ( XLUA_BYTECODE_PROFILER "With XLUA_BYTECODE_ONLY: precompiled perf.profiler (C# without XLUA_NO_PROFILER, Development Builds)" ${XLUA_BYTECODE_PROFILER_DEFAULT} )
    option ( XLUA_BYTECODE_MEMORY "With XLUA_BYTECODE_ONLY: precompiled xlua.memory (Development Builds, XLUA_MEMORY_DIAGNOSTICS)" ${XLUA_BYTECODE_MEMORY_DEFAULT} )
    # The C# files with <xlua-chunk> markers.
    set ( XLUA_CHUNK_SOURCES_DIR "${CMAKE_CURRENT_SOURCE_DIR}/../Assets/XLua/Src" CACHE PATH "With XLUA_BYTECODE_ONLY: the C# runtime (Assets/XLua/Src) whose built-in chunks the library carries" )
    set ( XLUA_CHUNKC "" CACHE FILEPATH "With XLUA_BYTECODE_ONLY: a prebuilt build/xlua_chunkc.c host program of the same Lua version and bytecode format; empty builds it" )
    mark_as_advanced ( XLUA_CHUNK_SOURCES_DIR XLUA_CHUNKC )
    message (STATUS "Precompiled modules: xlua.util ${XLUA_BYTECODE_UTIL}, perf.profiler ${XLUA_BYTECODE_PROFILER}, xlua.memory ${XLUA_BYTECODE_MEMORY}")
endif ()
if (XLUA_TRUSTED_BYTECODE)
    if (NOT XLUA_LUASCRIPT)
        message (FATAL_ERROR "XLUA_TRUSTED_BYTECODE needs LuaScript's sandbox (XLUA_PRESET=core or XLUA_LUASCRIPT=ON)")
    endif ()
    set_property( SOURCE xlua_core_sandbox.c xlua_core_nobc.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_TRUSTED_BYTECODE )
    if (XLUA_PRESET STREQUAL "core")
        list (APPEND LUA_CORE ${LUA_SRC_PATH}/lundump.c)
    endif ()
endif ()

# docs/design/small-blocks.md: LuaEnv's state takes blocks of up to 128 bytes from pages of
# its own instead of malloc. lauxlib.c's luaL_newstate reaches it through the renamed
# lua_newstate, so Lua's files stay as they are. States with limits (xlua_core_newstate) keep
# their allocator. On for Android, whose malloc is slow for small blocks and where a phone has
# measured it, with the Lua versions and presets that can have it; off elsewhere until it is
# measured there. XLUA_SMALL_BLOCKS=OFF, also in the environment, turns it off.
if (ANDROID AND NOT USING_LUAJIT AND LUA_VERSION MATCHES "^5[.][45][.]" AND NOT XLUA_PRESET STREQUAL "core")
    set (xlua_preset_XLUA_SMALL_BLOCKS ON)
else ()
    set (xlua_preset_XLUA_SMALL_BLOCKS OFF)
endif ()
xlua_option_default (XLUA_SMALL_BLOCKS)
option ( XLUA_SMALL_BLOCKS "A pool for the small blocks of LuaEnv's Lua state (Lua 5.4 and 5.5, bridge presets)" ${XLUA_SMALL_BLOCKS_DEFAULT} )
if (XLUA_SMALL_BLOCKS)
    if (USING_LUAJIT)
        message (FATAL_ERROR "XLUA_SMALL_BLOCKS is not available on LuaJIT, which has an allocator of its own")
    endif ()
    if (NOT LUA_VERSION MATCHES "^5[.][45][.]")
        # A block that shrinks to 128 bytes moves into the pool, which can fail. Lua 5.3 has
        # already changed the table's size by then (ltable.c, luaH_resize); 5.4 allows it.
        message (FATAL_ERROR "XLUA_SMALL_BLOCKS needs Lua 5.4 or 5.5: Lua 5.3 relies on shrinking a block never failing")
    endif ()
    if (XLUA_PRESET STREQUAL "core")
        message (FATAL_ERROR "XLUA_SMALL_BLOCKS is for LuaEnv: XLUA_PRESET=core has none")
    endif ()
    if (NOT (WIN32 OR APPLE OR ANDROID OR CMAKE_SYSTEM_NAME STREQUAL "Linux"))
        message (FATAL_ERROR "XLUA_SMALL_BLOCKS supports Windows, Apple's systems, Android and Linux, not ${CMAKE_SYSTEM_NAME}")
    endif ()
    list (APPEND XLUA_CORE_SOURCES xlua_small_blocks.c)
    set_property( SOURCE ${LUA_SRC_PATH}/lauxlib.c APPEND PROPERTY COMPILE_DEFINITIONS lua_newstate=xlua_small_newstate )
    set_property( SOURCE xlua.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_SMALL_BLOCKS )  # xlua.small_blocks()
endif ()
message (STATUS "Small blocks: ${XLUA_SMALL_BLOCKS}")
message (STATUS "Bytecode only: ${XLUA_BYTECODE_ONLY}, trusted bytecode: ${XLUA_TRUSTED_BYTECODE}")
# xlua_build_info(): what the library contains, for the errors of the C# side.
# Without spaces, quotes or semicolons, which generators escape differently.
set (xlua_build_info "preset=${XLUA_PRESET}")
if (XLUA_LIBS_REDUCED)
    list (JOIN XLUA_LIBS_SELECTED "+" xlua_build_info_libs)
    string (APPEND xlua_build_info ",libs=${xlua_build_info_libs}")
else ()
    string (APPEND xlua_build_info ",libs=all")
endif ()
foreach (xlua_build_option OS_FULL LOADLIB DOFILE LUASOCKET MIME LUASCRIPT BUFFER BYTECODE_ONLY)
    if (XLUA_${xlua_build_option})
        set (xlua_build_value on)
    else ()
        set (xlua_build_value off)
    endif ()
    string (TOLOWER "${xlua_build_option}" xlua_build_option)
    string (APPEND xlua_build_info ",${xlua_build_option}=${xlua_build_value}")
endforeach ()
if (XLUA_SMALL_BLOCKS)
    string (APPEND xlua_build_info ",small_blocks=on")
endif ()
set_property( SOURCE xlua_core.c APPEND PROPERTY COMPILE_DEFINITIONS "XLUA_BUILD_INFO=\"${xlua_build_info}\"" )
message (STATUS "Build info: ${xlua_build_info}")
# With a reduced XLUA_LIBS, xlua_libs.c defines luaL_openlibs (Lua 5.5:
# luaL_openselectedlibs) for the libraries the build contains. The core preset
# opens its libraries in xlua_core_sandbox.c and has no luaL_openlibs.
if (XLUA_LIBS_FILE)
    if (NOT XLUA_PRESET STREQUAL "core")
        list (APPEND XLUA_CORE_SOURCES xlua_libs.c)
        set_property( SOURCE xlua_libs.c APPEND PROPERTY COMPILE_DEFINITIONS ${XLUA_LIBS_DEFINITIONS} )
    endif ()
    if (USING_LUAJIT)
        set_property( SOURCE xlua_libs.c APPEND PROPERTY COMPILE_DEFINITIONS USING_LUAJIT )
    endif ()
endif ()
# Without the coroutine library there is no coroutine.resume to replace
# (xlua_core_limits.c, the switch accounting of the limits).
if (XLUA_LIBS_REDUCED AND NOT "coroutine" IN_LIST XLUA_LIBS_SELECTED)
    set_property( SOURCE xlua_core_limits.c APPEND PROPERTY COMPILE_DEFINITIONS XLUA_NO_COROUTINE_LIB )
endif ()

# memory_leak_checker.c holds the internal-header leak checker (Lua 5.3 to 5.5
# only, by #if) and the memory snapshot walk (every runtime, LuaJIT too, unless
# XLUA_MEMORY_SNAPSHOT is off).
set ( XLUA_BRIDGE_SOURCES
    i64lib.c
    xlua.c
    memory_leak_checker.c
)

set ( XLUA_SOURCES ${XLUA_CORE_SOURCES} )
if (NOT XLUA_PRESET STREQUAL "core")
    list (APPEND XLUA_SOURCES ${XLUA_BRIDGE_SOURCES})
endif ()

macro(source_group_by_dir proj_dir source_files)
    if(MSVC OR APPLE)
        get_filename_component(sgbd_cur_dir ${proj_dir} ABSOLUTE)
        foreach(sgbd_file ${${source_files}})
			get_filename_component(sgbd_abs_file ${sgbd_file} ABSOLUTE)
            file(RELATIVE_PATH sgbd_fpath ${sgbd_cur_dir} ${sgbd_abs_file})
            string(REGEX REPLACE "\(.*\)/.*" \\1 sgbd_group_name ${sgbd_fpath})
            string(COMPARE EQUAL ${sgbd_fpath} ${sgbd_group_name} sgbd_nogroup)
            string(REPLACE "/" "\\" sgbd_group_name ${sgbd_group_name})
            if(sgbd_nogroup)
                set(sgbd_group_name "\\")
            endif(sgbd_nogroup)
            source_group(${sgbd_group_name} FILES ${sgbd_file})
        endforeach(sgbd_file)
    endif(MSVC OR APPLE)
endmacro(source_group_by_dir)

source_group_by_dir(${CMAKE_CURRENT_SOURCE_DIR} LUA_SOCKET)
source_group_by_dir(${CMAKE_CURRENT_SOURCE_DIR} LUA_CORE)
source_group_by_dir(${CMAKE_CURRENT_SOURCE_DIR} LUA_LIB)
source_group_by_dir(${CMAKE_CURRENT_SOURCE_DIR} XLUA_SOURCES)

# Linux, Android and OpenHarmony (musl) get Lua's POSIX build like macOS
# (LUA_USE_MACOSX below): mkstemp for os.tmpname, io.popen, and dlopen for
# package.loadlib. Without a define Lua falls back to ISO C there (tmpnam, no
# popen, no C modules).
if (ANDROID OR CMAKE_SYSTEM_NAME STREQUAL "Linux" OR CMAKE_SYSTEM_NAME STREQUAL "OHOS")
    ADD_DEFINITIONS(-DLUA_USE_LINUX)
    # Lua asks for 64-bit off_t, but 32-bit bionic only has fseeko64/ftello64
    # from API 24; below that keep the 32-bit fseeko/ftello.
    if (ANDROID AND CMAKE_SIZEOF_VOID_P EQUAL 4 AND ANDROID_PLATFORM_LEVEL LESS 24)
        ADD_DEFINITIONS(-D_FILE_OFFSET_BITS=32)
    endif ()
endif ()

if (APPLE)
    if (IOS)
        ADD_DEFINITIONS(-DLUA_USE_IOS) # Despite claiming to be ISO C, iOS does not implement 'system'.(iOS11)
        set(CMAKE_OSX_ARCHITECTURES "$(ARCHS_STANDARD)")
        add_library(xlua STATIC
           ${LUA_CORE}
           ${LUA_LIB}
           ${LUA_SOCKET}
           ${XLUA_SOURCES}
           ${THIRDPART_SRC}
        )
		# Use the deployment target selected by the toolchain.
    else ()
        ADD_DEFINITIONS(-DLUA_USE_MACOSX) #osx platform emmylua debugger must have this option or can not load cpath
        if (BUILD_SILICON)
           set(CMAKE_OSX_ARCHITECTURES arm64)

            add_library(xlua SHARED
                ${LUA_CORE}
                ${LUA_LIB}
                ${LUA_SOCKET}
                ${XLUA_SOURCES}
                ${THIRDPART_SRC}
            )
        else ()
            set(CMAKE_OSX_ARCHITECTURES "$(ARCHS_STANDARD_64_BIT)")
            add_library(xlua MODULE
                ${LUA_CORE}
                ${LUA_LIB}
                ${LUA_SOCKET}
                ${XLUA_SOURCES}
                ${THIRDPART_SRC}
            )
            set_target_properties ( xlua PROPERTIES BUNDLE TRUE )
            #set_target_properties ( xlua PROPERTIES FRAMEWORK TRUE )
            #set_target_properties ( xlua PROPERTIES MACOSX_RPATH TRUE )
        endif ()
    endif ()
elseif ("${CMAKE_SYSTEM_NAME}" STREQUAL "Switch")
    add_library(xlua STATIC
        ${LUA_CORE}
        ${LUA_LIB}
        ${XLUA_SOURCES}
        ${THIRDPART_SRC}
    )
    target_compile_options(xlua PRIVATE -m64 -mcpu=cortex-a57+fp+simd+crypto+crc -fno-common -fno-short-enums -ffunction-sections -fdata-sections -fPIC -fms-extensions)
else ( )
    add_library(xlua SHARED
        ${LUA_CORE}
        ${LUA_LIB}
        ${LUA_SOCKET}
        ${XLUA_SOURCES}
        ${THIRDPART_SRC}
    )
endif ( )

if ( WIN32 AND NOT CYGWIN )
    target_compile_definitions (xlua PRIVATE LUA_BUILD_AS_DLL)
endif ( )

if (LUAC_COMPATIBLE_FORMAT AND NOT USING_LUAJIT)
    target_compile_definitions (xlua PRIVATE LUAC_COMPATIBLE_FORMAT)
endif ()

# XLUA_OS_FULL, XLUA_LOADLIB, XLUA_DOFILE: libxlua only, so the test interpreter
# (XLUA_LUA_INTERPRETER) keeps upstream's libraries.
if (XLUA_LIB_PART_DEFINITIONS)
    target_compile_definitions (xlua PRIVATE ${XLUA_LIB_PART_DEFINITIONS})
endif ()

# The hooks of build/xlua_luahooks.h, which Lua 5.4's luaconf.h.in includes
# (LuaOptions.HashSeed). libxlua only: the test interpreter keeps upstream Lua.
if (NOT USING_LUAJIT)
    target_compile_definitions (xlua PRIVATE XLUA_LUA_HOOKS)
endif ()

if (XLUA_SANITIZE)
    target_compile_options (xlua PRIVATE -fsanitize=${XLUA_SANITIZE} -fno-omit-frame-pointer -fno-sanitize-recover=all -g)
    target_link_options (xlua PRIVATE -fsanitize=${XLUA_SANITIZE})
endif ()

if (XLUA_COVERAGE)
    if (NOT CMAKE_C_COMPILER_ID MATCHES "Clang")
        message(FATAL_ERROR "XLUA_COVERAGE requires Clang (source-based coverage)")
    endif ()
    # Only xLua's own files are instrumented; the vendored runtimes are not measured.
    # Atomic counters: the suite runs a LuaEnv on each of four threads, and a lost
    # count can show a branch that ran as one that did not.
    set_property(SOURCE ${XLUA_SOURCES} APPEND PROPERTY COMPILE_OPTIONS -fprofile-instr-generate -fcoverage-mapping -fprofile-update=atomic)
    target_link_options (xlua PRIVATE -fprofile-instr-generate)
endif ()

if (XLUA_APICHECK)
    # Lua turns luai_apicheck into assert(), so NDEBUG must not be defined
    # (RelWithDebInfo and Release define it). LuaJIT's checks are compiled into
    # libluajit.a: build it with XCFLAGS=-DLUA_USE_APICHECK as well.
    target_compile_definitions (xlua PRIVATE LUA_USE_APICHECK)
    if (MSVC)
        target_compile_options (xlua PRIVATE /UNDEBUG)
        # Failed checks print to stderr and abort instead of opening a message
        # box (the static C runtime does not know the host is a console program).
        target_sources (xlua PRIVATE xlua_apicheck_msvc.c)
    else ()
        target_compile_options (xlua PRIVATE -UNDEBUG)
    endif ()
    # A libluajit.a made without the checks would link and pass silently, and
    # LuaJIT's make does not rebuild when only XCFLAGS change. lj_assert.c
    # defines lj_assert_fail only with LUA_USE_APICHECK or LUA_USE_ASSERT.
    if (USING_LUAJIT AND CMAKE_NM AND EXISTS "${LUAJIT_STATIC_LIB}")
        execute_process (COMMAND "${CMAKE_NM}" "${LUAJIT_STATIC_LIB}"
            OUTPUT_VARIABLE xlua_luajit_symbols ERROR_QUIET RESULT_VARIABLE xlua_nm_status)
        if (xlua_nm_status EQUAL 0 AND NOT xlua_luajit_symbols MATCHES "lj_assert_fail")
            message (FATAL_ERROR "XLUA_APICHECK: ${LUAJIT_STATIC_LIB} has no API checks. "
                "Rebuild it with: make -C build/luajit-2.1 clean; make -C build/luajit-2.1 BUILDMODE=static XCFLAGS=\"-fPIC -DLUA_USE_APICHECK\"")
        endif ()
    elseif (USING_LUAJIT)
        message (WARNING "XLUA_APICHECK: cannot check that ${LUAJIT_STATIC_LIB} was built with -DLUA_USE_APICHECK")
    endif ()
endif ()

include(CheckCCompilerFlag)
include(CheckCSourceCompiles)

# Adds each flag the C compiler accepts to the list named by out_var. Flags that
# a compiler does not know are skipped, so older or other toolchains still build.
function (xlua_supported_flags out_var)
    set (supported ${${out_var}})
    foreach (flag ${ARGN})
        string (MAKE_C_IDENTIFIER "XLUA_HAS${flag}" var)
        check_c_compiler_flag ("${flag}" ${var})
        if (${var})
            list (APPEND supported "${flag}")
        endif ()
    endforeach ()
    set (${out_var} ${supported} PARENT_SCOPE)
endfunction ()

# Warnings for xLua's own C files only; the vendored Lua, LuaJIT and LuaSocket
# sources are left as upstream wrote them. APPEND keeps the coverage options.
# See docs/research/c17-setup.md for the measured hits behind this set.
if (MSVC)
    # C4013 implicit declaration, C4024/C4047/C4133 incompatible pointer and
    # integer conversions, C4716 missing return value: always errors, like the
    # -Werror= set below.
    set (XLUA_WARNING_FLAGS /W4 /utf-8 /we4013 /we4024 /we4047 /we4133 /we4716)
    if (XLUA_WERROR)
        list (APPEND XLUA_WARNING_FLAGS /WX)
    endif ()
else ()
    # Known to GCC and Clang for many years.
    set (XLUA_WARNING_FLAGS -Wall -Wextra -Wpedantic -Wformat=2 -Wshadow -Wundef
        -Wstrict-prototypes -Wold-style-definition -Wcast-qual -Wwrite-strings
        -Wcast-align -Wconversion -Wno-sign-conversion
        -Werror=return-type -Werror=implicit-function-declaration)
    # The 55 sign conversions (-Wsign-conversion) are left for a manual
    # triage; casting them all would hide the real ones.
    xlua_supported_flags (XLUA_WARNING_FLAGS -Wvla -Wimplicit-fallthrough
        -Wdouble-promotion -Wnull-dereference -Wc++-compat
        -Werror=int-conversion -Werror=incompatible-pointer-types)
    if (XLUA_WERROR)
        list (APPEND XLUA_WARNING_FLAGS -Werror)
    endif ()
endif ()
set_property(SOURCE ${XLUA_SOURCES} APPEND PROPERTY COMPILE_OPTIONS ${XLUA_WARNING_FLAGS})
if (NOT MSVC AND NOT USING_LUAJIT)
    # Lua's gco2* macros cast GCObject * to union GCUnion *, which needs 8-byte
    # alignment on armeabi-v7a; Lua's allocator provides it. Only the leak
    # checker walks Lua's internal objects.
    set_property(SOURCE memory_leak_checker.c APPEND PROPERTY COMPILE_OPTIONS -Wno-cast-align)
endif ()
# The limits' spinlock (xlua_core_limits.c) is one atomic exchange. On AArch64
# clang calls out-of-line helpers for it, which link compiler-rt's CPU feature
# detection (about 1 KB); the inline exclusive-load loop works on every ARMv8.
set (XLUA_ATOMIC_FLAGS)
if (CMAKE_SYSTEM_PROCESSOR MATCHES "^(aarch64|arm64|ARM64)$" AND NOT APPLE AND NOT MSVC)
    xlua_supported_flags (XLUA_ATOMIC_FLAGS -mno-outline-atomics)
endif ()
if (XLUA_ATOMIC_FLAGS)
    set_property(SOURCE xlua_core_limits.c APPEND PROPERTY COMPILE_OPTIONS ${XLUA_ATOMIC_FLAGS})
endif ()

# Hardening for the whole library (vendored sources too). Off by default until
# its cost is decided; build/FLAGS.md has the measurements. LuaJIT's own
# Makefile builds libluajit.a with -U_FORTIFY_SOURCE -fno-stack-protector;
# with XLUA_HARDEN set in the environment, the make_* scripts pass the same
# flags to it (build/luajit_harden.sh).
if (XLUA_HARDEN)
    set (XLUA_HARDEN_FLAGS)
    if (MSVC)
        list (APPEND XLUA_HARDEN_FLAGS /guard:cf)
        target_link_options (xlua PRIVATE /guard:cf)
    else ()
        xlua_supported_flags (XLUA_HARDEN_FLAGS -fstack-protector-strong -fno-delete-null-pointer-checks)
        # Zero-initialised locals hide the uninitialised reads MSan and valgrind look for.
        if (NOT XLUA_SANITIZE MATCHES "memory")
            xlua_supported_flags (XLUA_HARDEN_FLAGS -ftrivial-auto-var-init=zero)
        endif ()
        # PAC and BTI on arm64. Their instructions are NOPs on CPUs without them.
        if (CMAKE_SYSTEM_PROCESSOR MATCHES "^(aarch64|arm64|ARM64)$"
                AND (ANDROID OR CMAKE_SYSTEM_NAME STREQUAL "Linux" OR CMAKE_SYSTEM_NAME STREQUAL "OHOS"))
            xlua_supported_flags (XLUA_HARDEN_FLAGS -mbranch-protection=standard)
        endif ()
        # CET and stack clash protection on desktop Linux x86_64.
        if (CMAKE_SYSTEM_PROCESSOR MATCHES "^(x86_64|AMD64|amd64)$" AND CMAKE_SYSTEM_NAME STREQUAL "Linux")
            xlua_supported_flags (XLUA_HARDEN_FLAGS -fcf-protection -fstack-clash-protection)
        endif ()
        # _FORTIFY_SOURCE=2 (bionic and Apple support no higher level), only in
        # optimised builds and not under sanitizers, whose interceptors replace
        # the same functions. A level the toolchain already sets is kept: the
        # NDK passes 2 and Ubuntu's GCC 3.
        if (NOT XLUA_SANITIZE)
            set (CMAKE_REQUIRED_FLAGS -O2)
            check_c_source_compiles ("#ifndef _FORTIFY_SOURCE\n#error not set\n#endif\nint main(void) { return 0; }" XLUA_FORTIFY_PREDEFINED)
            unset (CMAKE_REQUIRED_FLAGS)
            if (NOT XLUA_FORTIFY_PREDEFINED)
                list (APPEND XLUA_HARDEN_FLAGS $<$<NOT:$<CONFIG:Debug>>:-D_FORTIFY_SOURCE=2>)
            endif ()
        endif ()
    endif ()
    target_compile_options (xlua PRIVATE ${XLUA_HARDEN_FLAGS})
    message (STATUS "XLUA_HARDEN flags: ${XLUA_HARDEN_FLAGS}")
endif ()

# xlua.c calculates Unity's vector maths to the last bit of C#'s results. On ARM64,
# GCC would fuse a multiplication and an addition into one rounding, and so would
# Clang with -ffp-contract=fast, which its pragma in the file does not stop.
if ( NOT MSVC )
    set_property( SOURCE xlua.c APPEND PROPERTY COMPILE_OPTIONS -ffp-contract=off )
endif ( )

# The cheap hardening set (build/FLAGS.md, "A cheaper hardening split"; on in
# every preset since the owner's decision of 2026-10-18, docs/design/presets.md):
#  - -fno-delete-null-pointer-checks for every C file of the library (the
#    vendored Lua and LuaSocket sources too), so that a null check after a
#    dereference is not optimised away;
#  - -ftrivial-auto-var-init=zero for xLua's own files only (XLUA_SOURCES),
#    where bridge and script input arrives. The vendored sources keep
#    uninitialised locals: zeroing them costs Lua's protected-call path (the
#    jmp_buf in ldo.c), which is what makes XLUA_HARDEN slower.
# Measured on Android at no speed cost and 0.2 KB of APK. A flag the compiler
# does not take is skipped; MSVC has neither and gets nothing. XLUA_HARDEN
# already applies both to the whole library. LuaJIT's libluajit.a comes from
# its own Makefile and is not covered; the zeroed locals are left out under
# MemorySanitizer, which looks for the reads they would hide. The WebGL and
# Android source plugins are compiled by Unity and do not go through CMake.
if (XLUA_CHEAP_HARDEN AND NOT XLUA_HARDEN AND NOT MSVC)
    set (XLUA_CHEAP_HARDEN_ALL)
    xlua_supported_flags (XLUA_CHEAP_HARDEN_ALL -fno-delete-null-pointer-checks)
    if (XLUA_CHEAP_HARDEN_ALL)
        target_compile_options (xlua PRIVATE ${XLUA_CHEAP_HARDEN_ALL})
    endif ()
    set (XLUA_CHEAP_HARDEN_OWN)
    if (NOT XLUA_SANITIZE MATCHES "memory")
        xlua_supported_flags (XLUA_CHEAP_HARDEN_OWN -ftrivial-auto-var-init=zero)
    endif ()
    if (XLUA_CHEAP_HARDEN_OWN)
        set_property(SOURCE ${XLUA_SOURCES} APPEND PROPERTY COMPILE_OPTIONS ${XLUA_CHEAP_HARDEN_OWN})
    endif ()
    message (STATUS "Cheap hardening: ON (every file: ${XLUA_CHEAP_HARDEN_ALL}; xLua's own files: ${XLUA_CHEAP_HARDEN_OWN})")
elseif (XLUA_CHEAP_HARDEN AND XLUA_HARDEN)
    message (STATUS "Cheap hardening: ON (part of XLUA_HARDEN)")
elseif (XLUA_CHEAP_HARDEN)
    message (STATUS "Cheap hardening: ON (MSVC: no such flags)")
else ()
    message (STATUS "Cheap hardening: OFF")
endif ()

if (ANDROID AND ANDROID_PLATFORM_LEVEL LESS 23)
    message (WARNING "xlua-ng supports Android API 23 and later; this build is for API ${ANDROID_PLATFORM_LEVEL} (set ANDROID_PLATFORM=android-23)")
endif ()

# Size flags, measured in build/FLAGS.md. Debug builds keep their -O0.
if (XLUA_SIZE_FLAGS AND MSVC)
    message (STATUS "XLUA_SIZE_FLAGS: not available for MSVC, ignored")
elseif (XLUA_SIZE_FLAGS)
    include (CheckLinkerFlag)
    set (XLUA_HOT_SOURCES)
    set (XLUA_COLD_SOURCES)
    foreach (xlua_src ${LUA_CORE} ${LUA_LIB} ${LUA_SOCKET} ${XLUA_SOURCES})
        get_filename_component (xlua_name ${xlua_src} NAME)
        if (xlua_name IN_LIST XLUA_HOT_FILES)
            list (APPEND XLUA_HOT_SOURCES ${xlua_src})
        else ()
            list (APPEND XLUA_COLD_SOURCES ${xlua_src})
        endif ()
    endforeach ()
    xlua_supported_flags (XLUA_COLD_FLAGS -Oz)
    if (NOT XLUA_COLD_FLAGS)
        set (XLUA_COLD_FLAGS -Os) # GCC before 12
    endif ()
    # Clang's -Oz runs the machine outliner on AArch64. In an ELF library every
    # outlined sequence gets its own unwind entry, which costs more than it
    # saves; Apple's compact unwind makes the outliner pay, so it stays there.
    if (CMAKE_C_COMPILER_ID MATCHES "Clang" AND NOT APPLE)
        list (APPEND XLUA_COLD_FLAGS -mllvm -enable-machine-outliner=never)
    endif ()
    set_property (SOURCE ${XLUA_HOT_SOURCES} APPEND PROPERTY COMPILE_OPTIONS "$<$<NOT:$<CONFIG:Debug>>:-O3>")
    set_property (SOURCE ${XLUA_COLD_SOURCES} APPEND PROPERTY COMPILE_OPTIONS "$<$<NOT:$<CONFIG:Debug>>:${XLUA_COLD_FLAGS}>")
    # Identical code folding (lld, gold). Folded functions share an address,
    # so two such C functions compare equal in Lua.
    check_linker_flag (C "-Wl,--icf=all" XLUA_HAS_ICF)
    if (XLUA_ICF AND XLUA_HAS_ICF)
        target_link_options (xlua PRIVATE -Wl,--icf=all)
    endif ()
    # Android's packed relocations need API 23. From API 28 the NDK already
    # packs relative relocations as RELR, which is smaller; keep that.
    if (ANDROID AND NOT ANDROID_PLATFORM_LEVEL LESS 23 AND ANDROID_PLATFORM_LEVEL LESS 28)
        target_link_options (xlua PRIVATE -Wl,--pack-dyn-relocs=android)
    endif ()
    message (STATUS "XLUA_SIZE_FLAGS: -O3 for ${XLUA_HOT_SOURCES}; ${XLUA_COLD_FLAGS} for the rest")
endif ()

# Exported functions. "all" exports every non-static function, as upstream.
# "managed" compiles with hidden visibility and links with a version script
# from build/xlua_exports.txt (Test/Native/managed_imports.py keeps it in sync
# with the C# imports, Assets/XLua/Core and Src/LuaDLLBridge.cs); LUA_API in luaconf.h, LuaJIT's LUA_API and LUASOCKET_API
# keep default visibility, so the version script decides what is exported.
# Native plugins that call other Lua or xLua functions need "all" or their
# functions in XLUA_EXPORTS_EXTRA.
if (XLUA_EXPORTS STREQUAL "managed")
    get_target_property (xlua_type xlua TYPE)
    if (APPLE OR WIN32 OR NOT xlua_type STREQUAL "SHARED_LIBRARY")
        message (FATAL_ERROR "XLUA_EXPORTS=managed needs an ELF shared library (Android, OpenHarmony, Linux)")
    endif ()
    # The core preset exports what LuaScript imports (build/xlua_core_exports.txt);
    # a bridge preset with XLUA_LUASCRIPT exports both lists.
    if (XLUA_PRESET STREQUAL "core")
        set (xlua_export_lists ${CMAKE_CURRENT_SOURCE_DIR}/xlua_core_exports.txt)
    elseif (XLUA_LUASCRIPT)
        set (xlua_export_lists ${CMAKE_CURRENT_SOURCE_DIR}/xlua_exports.txt ${CMAKE_CURRENT_SOURCE_DIR}/xlua_core_exports.txt)
    else ()
        set (xlua_export_lists ${CMAKE_CURRENT_SOURCE_DIR}/xlua_exports.txt)
    endif ()
    # A line is "name" or "name OPTION": the function exists only when that
    # CMake option is on, so the list follows the options of this build.
    set (xlua_export_lines)
    foreach (xlua_export_list ${xlua_export_lists})
        file (STRINGS ${xlua_export_list} xlua_export_list_lines REGEX "^[A-Za-z_]")
        list (APPEND xlua_export_lines ${xlua_export_list_lines})
    endforeach ()
    set (xlua_export_names)
    foreach (xlua_export_line ${xlua_export_lines})
        string (REGEX REPLACE "[ \t]+" ";" xlua_export_fields "${xlua_export_line}")
        list (GET xlua_export_fields 0 xlua_export_name)
        list (LENGTH xlua_export_fields xlua_export_field_count)
        if (xlua_export_field_count GREATER 1)
            list (GET xlua_export_fields 1 xlua_export_option)
            if (NOT DEFINED ${xlua_export_option})
                message (FATAL_ERROR "build/xlua_exports.txt or xlua_core_exports.txt: ${xlua_export_name} names an unknown option ${xlua_export_option}")
            endif ()
            if (NOT ${xlua_export_option})
                continue ()
            endif ()
        endif ()
        list (APPEND xlua_export_names ${xlua_export_name})
    endforeach ()
    list (APPEND xlua_export_names ${XLUA_EXPORTS_EXTRA})
    list (REMOVE_DUPLICATES xlua_export_names)
    list (JOIN xlua_export_names ";\n    " xlua_export_body)
    set (xlua_version_script ${CMAKE_CURRENT_BINARY_DIR}/xlua_exports.map)
    file (CONFIGURE OUTPUT ${xlua_version_script} CONTENT "{\n  global:\n    ${xlua_export_body};\n  local:\n    *;\n};\n" @ONLY)
    set_property (DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS ${xlua_export_lists})
    set_target_properties (xlua PROPERTIES C_VISIBILITY_PRESET hidden)
    target_link_options (xlua PRIVATE "-Wl,--version-script=${xlua_version_script}")
    set_property (TARGET xlua APPEND PROPERTY LINK_DEPENDS ${xlua_version_script})
elseif (NOT XLUA_EXPORTS STREQUAL "all")
    message (FATAL_ERROR "XLUA_EXPORTS must be all or managed, not ${XLUA_EXPORTS}")
endif ()

if (LUA_SOCKET)
    set_property(
	SOURCE ${LUA_SOCKET}
	APPEND
	PROPERTY COMPILE_DEFINITIONS
	LUA_LIB _CRT_SECURE_NO_WARNINGS _WINSOCK_DEPRECATED_NO_WARNINGS
    )
endif ()

if(UINT_ESPECIALLY)
    ADD_DEFINITIONS(-DUINT_ESPECIALLY)
endif()
	
if ( WIN32 AND NOT CYGWIN )
    if (USING_LUAJIT)
        target_link_libraries(xlua
            ${CMAKE_SOURCE_DIR}/${LUAJIT_SRC_PATH}/lua51.lib
            ws2_32
            ${THIRDPART_LIB} 
        )
    else ()
        target_link_libraries(xlua
            ws2_32
            ${THIRDPART_LIB} 
        )
    endif()
else ( )
    if (USING_LUAJIT AND NOT IOS)
		target_link_libraries(xlua
			${LUAJIT_STATIC_LIB}
			m
            ${THIRDPART_LIB} 
		)
    else ()
        # dlopen is for package.loadlib, which the core preset does not build,
        # nor a build with XLUA_LOADLIB=OFF.
        if (XLUA_PRESET STREQUAL "core" OR NOT XLUA_LOADLIB)
            set (xlua_dl_libs)
        else ()
            set (xlua_dl_libs ${CMAKE_DL_LIBS})
        endif ()
        target_link_libraries(xlua
            m
            ${xlua_dl_libs}
            ${THIRDPART_LIB} 
        )
    endif()
endif ( )

if ( ANDROID )
    target_link_options(xlua PRIVATE -Wl,-z,max-page-size=16384 -Wl,-z,common-page-size=16384) # android 16K Pagesize
endif ( )

# In an ELF shared library every exported function can be interposed, so the
# library's calls to its own exports (xlua.c to lua_*, lauxlib.c to lapi.c,
# LuaSocket to luaL_*) went through the PLT: an indirect branch through the GOT
# each, about a tenth of a C# LuaTable read on the emulator, and one PLT entry,
# GOT slot and JUMP_SLOT relocation per such function (144 in the Lua 5.5.1
# arm64-v8a library with every export, 36 with XLUA_EXPORTS=managed).
# -Bsymbolic-functions binds them to the library's own definitions at link
# time (docs/research/benchmark-vs-moonsharp-ng.md, 2026-10-31). The exports do
# not change; a library loaded before this one that defines the same functions
# no longer replaces them for the calls inside it (docs/MIGRATING.md). Android
# and Linux, where it was tested; Apple and Windows bind such calls directly
# anyway, and iOS, WebGL and the consoles link a static library.
# check_android_elf.py fails an Android library with a PLT call to itself.
get_target_property (xlua_link_type xlua TYPE)
if ((ANDROID OR CMAKE_SYSTEM_NAME STREQUAL "Linux") AND xlua_link_type STREQUAL "SHARED_LIBRARY")
    target_link_options (xlua PRIVATE -Wl,-Bsymbolic-functions)
endif ()

# XLUA_BYTECODE_ONLY: LuaEnv's own Lua source (init_xlua, the pairs helper,
# xlua.util ...) precompiled into the library, which has no compiler
# (build/README.md, "Bytecode-only builds"). The C# strings between
# <xlua-chunk> markers are the only copy of that source: build/xlua_chunkc.c, a
# host program built from the same vendored Lua, finds them in the C# files,
# compiles them and writes xlua_builtin_chunks.h into the build directory,
# which xlua.c includes. Nothing generated is committed, and the C# side needs
# no build step. The program is a target of this project when its output runs
# on the build machine; for another system (Android, iOS, OpenHarmony, UWP,
# Windows ARM64 on x64) a separate configuration of build/cmake/xlua_chunkc
# builds it at configure time with the host's compiler, from the settings that
# decide the bytecode format (LUA_VERSION, LUAC_COMPATIBLE_FORMAT). Lua 5.4's
# and 5.5's format is the same on every target (little-endian, 32-bit int and
# Instruction, 64-bit lua_Integer and lua_Number; lundump.c, checkHeader); Lua
# 5.3's also has sizeof(size_t), so a 32-bit target compiled on a 64-bit host
# needs LUAC_COMPATIBLE_FORMAT. xlua.c checks the sizes the header records.
if (XLUA_BYTECODE_ONLY)
    file (GLOB xlua_chunk_cs CONFIGURE_DEPENDS ${XLUA_CHUNK_SOURCES_DIR}/*.cs)
    if (NOT xlua_chunk_cs)
        message (FATAL_ERROR "XLUA_BYTECODE_ONLY: no C# files in XLUA_CHUNK_SOURCES_DIR=${XLUA_CHUNK_SOURCES_DIR} (Assets/XLua/Src), whose built-in chunks the library carries")
    endif ()
    set (xlua_chunkc_args)
    foreach (xlua_bytecode_option XLUA_BYTECODE_UTIL XLUA_BYTECODE_PROFILER XLUA_BYTECODE_MEMORY)
        if (${xlua_bytecode_option})
            list (APPEND xlua_chunkc_args -D ${xlua_bytecode_option})
        endif ()
    endforeach ()
    # The program runs on the build machine unless the target is another system,
    # or another CPU that Windows on x64 does not run.
    set (xlua_chunkc_separate OFF)
    if (CMAKE_CROSSCOMPILING OR (MSVC AND CMAKE_GENERATOR_PLATFORM MATCHES "^[Aa][Rr][Mm]"
            AND NOT CMAKE_HOST_SYSTEM_PROCESSOR MATCHES "^([Aa][Rr][Mm]64|aarch64)$"))
        set (xlua_chunkc_separate ON)
    endif ()
    if (XLUA_CHUNKC)
        set (xlua_chunkc_command ${XLUA_CHUNKC})
        set (xlua_chunkc_depends ${XLUA_CHUNKC})
    elseif (NOT xlua_chunkc_separate)
        add_executable (xlua_chunkc xlua_chunkc.c ${LUA_CORE_ALL})
        if (LUAC_COMPATIBLE_FORMAT)
            target_compile_definitions (xlua_chunkc PRIVATE LUAC_COMPATIBLE_FORMAT)
        endif ()
        if (NOT WIN32)
            target_link_libraries (xlua_chunkc m)
        endif ()
        set_property (SOURCE xlua_chunkc.c APPEND PROPERTY COMPILE_OPTIONS ${XLUA_WARNING_FLAGS})
        if (XLUA_COVERAGE)
            # Test/Native/coverage.sh measures the program too (Test/Native/chunkc_check.py).
            set_property (SOURCE xlua_chunkc.c APPEND PROPERTY COMPILE_OPTIONS -fprofile-instr-generate -fcoverage-mapping)
            target_link_options (xlua_chunkc PRIVATE -fprofile-instr-generate)
        endif ()
        set (xlua_chunkc_command xlua_chunkc)
        set (xlua_chunkc_depends xlua_chunkc)
    else ()
        if (LUA_VERSION MATCHES "^5[.]3[.]" AND NOT LUAC_COMPATIBLE_FORMAT AND CMAKE_SIZEOF_VOID_P EQUAL 4)
            message (FATAL_ERROR "XLUA_BYTECODE_ONLY on Lua 5.3 for a 32-bit target needs -DLUAC_COMPATIBLE_FORMAT=ON: "
                "Lua 5.3's bytecode records sizeof(size_t), which the 64-bit host compiler of the built-in chunks does not share. "
                "Or pass -DXLUA_CHUNKC=<a 32-bit build of build/xlua_chunkc.c>.")
        endif ()
        # The host's compiler and SDK, not the target's: none of the variables a
        # toolchain or Xcode sets reaches the host configuration.
        set (xlua_host_env ${CMAKE_COMMAND} -E env --unset=CC --unset=CXX --unset=CFLAGS --unset=CXXFLAGS
            --unset=CPPFLAGS --unset=LDFLAGS --unset=SDKROOT --unset=CMAKE_TOOLCHAIN_FILE --unset=CMAKE_GENERATOR_PLATFORM
            --unset=IPHONEOS_DEPLOYMENT_TARGET --unset=TVOS_DEPLOYMENT_TARGET --unset=XROS_DEPLOYMENT_TARGET)
        if (CMAKE_GENERATOR MATCHES "^(Ninja|Unix Makefiles|Visual Studio)")
            set (xlua_host_generator -G "${CMAKE_GENERATOR}")
            if (CMAKE_GENERATOR MATCHES "^Ninja|Makefiles" AND CMAKE_MAKE_PROGRAM)
                list (APPEND xlua_host_generator "-DCMAKE_MAKE_PROGRAM=${CMAKE_MAKE_PROGRAM}")
            endif ()
        elseif (CMAKE_HOST_WIN32)
            set (xlua_host_generator) # CMake's default, Visual Studio for the host
        else ()
            set (xlua_host_generator -G "Unix Makefiles") # Xcode's builds for an SDK
        endif ()
        set (xlua_host_dir ${CMAKE_CURRENT_BINARY_DIR}/xlua_chunkc_host)
        message (STATUS "XLUA_BYTECODE_ONLY: building the host chunk compiler in ${xlua_host_dir}")
        execute_process (COMMAND ${xlua_host_env} ${CMAKE_COMMAND} -S ${CMAKE_CURRENT_SOURCE_DIR}/cmake/xlua_chunkc
                -B ${xlua_host_dir} ${xlua_host_generator} -DXLUA_SOURCE_DIR=${CMAKE_CURRENT_SOURCE_DIR}
                -DLUA_VERSION=${LUA_VERSION} -DLUAC_COMPATIBLE_FORMAT=${LUAC_COMPATIBLE_FORMAT} -DLUA_IDSIZE=${LUA_IDSIZE}
            RESULT_VARIABLE xlua_host_status OUTPUT_VARIABLE xlua_host_log ERROR_VARIABLE xlua_host_log)
        if (xlua_host_status EQUAL 0)
            execute_process (COMMAND ${xlua_host_env} ${CMAKE_COMMAND} --build ${xlua_host_dir} --config Release
                RESULT_VARIABLE xlua_host_status OUTPUT_VARIABLE xlua_host_log ERROR_VARIABLE xlua_host_log)
        endif ()
        if (NOT xlua_host_status EQUAL 0)
            message (FATAL_ERROR "XLUA_BYTECODE_ONLY: the host chunk compiler (build/cmake/xlua_chunkc) did not build with the host's compiler:\n${xlua_host_log}\n"
                "Pass -DXLUA_CHUNKC=<a host build of build/xlua_chunkc.c> to use another one.")
        endif ()
        # Changes of the program or of Lua configure and build it again.
        file (GLOB xlua_host_sources ${CMAKE_CURRENT_SOURCE_DIR}/${LUA_SRC_PATH}/*.[ch] ${CMAKE_CURRENT_SOURCE_DIR}/${LUA_SRC_PATH}/luaconf.h.in)
        set_property (DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS ${CMAKE_CURRENT_SOURCE_DIR}/xlua_chunkc.c
            ${CMAKE_CURRENT_SOURCE_DIR}/cmake/xlua_chunkc/CMakeLists.txt ${xlua_host_sources})
        if (CMAKE_HOST_WIN32)
            set (xlua_chunkc_command ${xlua_host_dir}/bin/xlua_chunkc.exe)
        else ()
            set (xlua_chunkc_command ${xlua_host_dir}/bin/xlua_chunkc)
        endif ()
        set (xlua_chunkc_depends ${xlua_chunkc_command})
    endif ()
    set (xlua_chunks_header ${CMAKE_CURRENT_BINARY_DIR}/xlua_builtin_chunks.h)
    add_custom_command (OUTPUT ${xlua_chunks_header}
        COMMAND ${xlua_chunkc_command} ${xlua_chunkc_args} -o ${xlua_chunks_header} ${xlua_chunk_cs}
        DEPENDS ${xlua_chunk_cs} ${xlua_chunkc_depends}
        COMMENT "Compiling LuaEnv's built-in chunks (xlua_builtin_chunks.h)"
        VERBATIM)
    target_sources (xlua PRIVATE ${xlua_chunks_header})
    set_property (SOURCE xlua.c APPEND PROPERTY OBJECT_DEPENDS ${xlua_chunks_header})
endif ()

# Test-only stand-alone interpreter for Lua's official test suites
# (Test/Native/lua_tests.sh). It compiles the same core sources with the same
# definitions as libxlua (LUA_USE_*, LUA_IDSIZE, LUAC_COMPATIBLE_FORMAT,
# XLUA_SANITIZE) plus the vendored lua.c. XLUA_LUA_LTESTS_DIR points at the
# suite's ltests/ directory and builds the interpreter for the internal tests:
# ltests.c is added and LUA_USER_H="ltests.h" applies to this target only.
option ( XLUA_LUA_INTERPRETER "Also build a stand-alone lua interpreter for Lua's test suites" OFF )
set ( XLUA_LUA_LTESTS_DIR "" CACHE PATH "ltests/ directory of a Lua test suite (internal-test interpreter)" )
if (XLUA_LUA_INTERPRETER)
    if (USING_LUAJIT)
        message(FATAL_ERROR "XLUA_LUA_INTERPRETER builds PUC Lua only")
    endif ()
    set ( XLUA_LUA_SOURCES ${LUA_CORE_ALL} ${LUA_SRC_PATH}/lua.c )
    if (XLUA_LUA_LTESTS_DIR)
        list (APPEND XLUA_LUA_SOURCES ${XLUA_LUA_LTESTS_DIR}/ltests.c)
    endif ()
    add_executable (xlua_lua ${XLUA_LUA_SOURCES})
    set_target_properties (xlua_lua PROPERTIES OUTPUT_NAME lua ENABLE_EXPORTS ON)
    if (XLUA_LUA_LTESTS_DIR)
        target_include_directories (xlua_lua BEFORE PRIVATE ${XLUA_LUA_LTESTS_DIR})
        target_compile_definitions (xlua_lua PRIVATE [=[LUA_USER_H="ltests.h"]=])
    endif ()
    if (LUAC_COMPATIBLE_FORMAT)
        target_compile_definitions (xlua_lua PRIVATE LUAC_COMPATIBLE_FORMAT)
    endif ()
    # The cheap hardening set's flag for every file, so that Lua's suites run the
    # vendored sources as libxlua compiles them.
    if (XLUA_CHEAP_HARDEN_ALL)
        target_compile_options (xlua_lua PRIVATE ${XLUA_CHEAP_HARDEN_ALL})
    endif ()
    if (XLUA_SANITIZE)
        target_compile_options (xlua_lua PRIVATE -fsanitize=${XLUA_SANITIZE} -fno-omit-frame-pointer -fno-sanitize-recover=all -g)
        target_link_options (xlua_lua PRIVATE -fsanitize=${XLUA_SANITIZE})
    endif ()
    if ( WIN32 AND NOT CYGWIN )
        target_link_libraries (xlua_lua ${THIRDPART_LIB})
    else ()
        target_link_libraries (xlua_lua m ${CMAKE_DL_LIBS} ${THIRDPART_LIB})
    endif ()
    # The REPL uses readline as upstream's makefiles build it: luaconf.h turns
    # LUA_USE_READLINE on with LUA_USE_MACOSX (5.3, 5.5) and LUA_USE_LINUX
    # (5.3); for 5.4 it comes from the linux-readline and macosx targets, and
    # main.lua's prompt tests expect readline's echo of piped input. Lua 5.5
    # on Linux loads libreadline.so with dlopen instead. Only lua.c reads the
    # macro, and lua.c is not part of libxlua.
    if (LUA_VERSION MATCHES "^5[.]4[.]")
        target_compile_definitions (xlua_lua PRIVATE LUA_USE_READLINE)
    endif ()
    if (NOT WIN32 AND (APPLE OR LUA_VERSION MATCHES "^5[.][34][.]"))
        find_library (XLUA_READLINE_LIB readline)
        if (NOT XLUA_READLINE_LIB)
            message(FATAL_ERROR "XLUA_LUA_INTERPRETER needs libreadline (Debian/Ubuntu: libreadline-dev)")
        endif ()
        target_link_libraries (xlua_lua ${XLUA_READLINE_LIB})
    endif ()
endif ()