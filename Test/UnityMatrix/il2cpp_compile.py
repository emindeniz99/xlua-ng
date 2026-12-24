"""Compile il2cpp's C++ and libil2cpp for Linux x64 with clang and ninja, in place of Unity's build driver.

il2cpp_linux.py --ninja uses it. The driver of 2021.3 writes the program and then does not end, and it compiles
libil2cpp again in every folder; here ccache keeps it. The flags are those that Unity 6000.0.85f1 gives clang for a
Release build.
"""
from pathlib import Path
import shutil
import subprocess


def compile_program(il2cpp, cpp, out, jobs, log, incremental=None, gc_check=False):
    """il2cpp: Editor/Data/il2cpp. cpp: what il2cpp --convert-to-cpp wrote. The program is out/app.

    incremental: the time slice of Unity's incremental collector in ms. gc_check: with Il2cppLinux/GcCheck.cpp."""
    lib, gc, baselib = il2cpp / "libil2cpp", il2cpp / "external/bdwgc", il2cpp / "external/baselib"
    machine = "--target=x86_64-linux-gnu -msse2 -mcx16"
    # libil2cpp has functions without code (RuntimeFieldInfo::ResolveType). At no size they share the address of the next
    # function and can hide its unwind entry: an exception through that one ends the process. A call of one stops the program.
    common = ("-w -fvisibility=hidden -O3 -fPIC -fno-strict-overflow -ffunction-sections -fdata-sections -fmessage-length=0 "
              "-mllvm -trap-unreachable -pthread -D_FILE_OFFSET_BITS=64 -DNDEBUG -D_GNU_SOURCE -DLINUX "
              "-D__STDC_FORMAT_MACROS " + machine)
    if incremental:
        common += " -DIL2CPP_ENABLE_WRITE_BARRIERS=1 -DIL2CPP_INCREMENTAL_TIME_SLICE=%d" % incremental
    wrap = ""
    if gc_check:
        common += " -DIL2CPP_ENABLE_STRICT_WRITE_BARRIERS=1"
        wrap = " ".join("-Wl,--wrap=GC_" + f for f in ("end_stubborn_change", "malloc", "malloc_uncollectable", "gcj_malloc",
                                                       "gcj_vector_malloc", "set_on_collection_event"))
    runtime = ("-fexceptions -DBASELIB_INLINE_NAMESPACE=il2cpp_baselib -DIL2CPP_MONO_DEBUGGER_DISABLED -DRUNTIME_IL2CPP "
               + " ".join("-I%s" % d for d in (lib / "pch", lib, baselib / "Include", baselib / "Platforms/Linux/Include",
                                               lib / "os/ClassLibraryPAL/brotli/include")))
    kinds = {
        "generated": ("-DHAVE_BDWGC_GC -I%s %s" % (cpp, runtime), sorted(cpp.glob("*.cpp")) + sorted(cpp.glob("*.c"))),
        "libil2cpp": ("-DGC_NOT_DLL -DIL2CPP_DEFAULT_DATA_DIR_PATH=Data -I%s/include %s" % (gc, runtime),
                      sorted(f for s in ("*.cpp", "*.c") for f in lib.rglob(s) if "pch" not in f.parts)),
        "gc": ("-fexceptions -DGC_NOT_DLL -DHAVE_BOEHM_GC -DDEFAULT_GC_NAME=\\\"BDWGC\\\" -DALL_INTERIOR_POINTERS=1 "
               "-DGC_GCJ_SUPPORT=1 -DJAVA_FINALIZATION=1 -DNO_EXECUTE_PERMISSION=1 -DGC_NO_THREADS_DISCOVERY=1 "
               "-DIGNORE_DYNAMIC_LOADING=1 -DGC_DONT_REGISTER_MAIN_STATIC_DATA=1 -DGC_VERSION_MAJOR=7 -DGC_VERSION_MINOR=7 "
               "-DGC_VERSION_MICRO=0 -DGC_THREADS=1 -DUSE_MMAP=1 -DUSE_MUNMAP=1 -I%s/libatomic_ops/src -I%s/include" % (gc, gc),
               [gc / "extra/gc.c", gc / "extra/krait_signal_handler.c"]),
        "zlib": ("", sorted((il2cpp / "external/zlib").glob("*.c"))),
    }
    if gc_check:
        kinds["libil2cpp"][1].append(Path(__file__).resolve().parent / "Il2cppLinux/GcCheck.cpp")
    ccache = shutil.which("ccache") or ""
    lines = ["rule cc\n  command = %s clang -c -MD -MF $out.d $flags $in -o $out\n  depfile = $out.d\n  deps = gcc" % ccache,
             "rule cxx\n  command = %s clang++ -std=c++17 -fno-rtti -c -MD -MF $out.d $flags $in -o $out\n"
             "  depfile = $out.d\n  deps = gcc" % ccache,
             "rule link\n  command = clang++ %s %s -fuse-ld=lld -pie -rdynamic -pthread -Wl,--gc-sections -Wl,--no-undefined "
             "-Wl,--exclude-libs,ALL @$out.rsp %s -ldl -lm -lrt -o $out\n  rspfile = $out.rsp\n  rspfile_content = $in"
             % (machine, wrap, il2cpp / "build/baselib/release_linux64/baselib.a")]
    built = []
    for kind, (flags, files) in kinds.items():
        for f in files:
            name = f.relative_to(il2cpp) if il2cpp in f.parents else "%s/%s" % (kind, f.name)
            built.append(str(out / "obj" / (str(name).replace(" ", "_") + ".o")))
            lines.append("build %s: %s %s\n  flags = %s %s"
                         % (built[-1], "cc" if f.suffix == ".c" else "cxx", str(f).replace(" ", "$ "), common, flags))
    lines.append("build %s: link %s\ndefault %s" % (out / "app", " ".join(built), out / "app"))
    (out / "obj").mkdir(parents=True, exist_ok=True)
    (out / "build.ninja").write_text("\n".join(lines) + "\n")
    with open(log, "a") as f:
        return subprocess.run(["ninja", "-C", str(out), "-j", str(jobs)], stdout=f, stderr=subprocess.STDOUT).returncode
