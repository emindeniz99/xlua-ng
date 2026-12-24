# From nothing to the first phone build

Date: 2026-12-24. Branch: `fix/first-phone-build`, walked at `c891abcf`. Machine: 4-core Linux x64 VM. The reader is a Unity
developer who wants one `LuaEnv`, one type of their own with generated code and a build for a phone, and follows README.md to
the letter. MoonSharp's README had the same walk on the same day.

No Unity editor and no phone took part. In their place: Unity's compiler, linker and il2cpp of 6000.0.85f1 on Linux, with
`Test/UnityMatrix/il2cpp_linux.py`.

Marks: [C] confirmed here, [S] from Unity's manual, [U] unconfirmed.

## The walk

| Step | Where one was stopped, or had to guess | Now |
|---|---|---|
| Libraries | The first step was to build them for every target: NDK, Xcode, CMake and Visual Studio, before the first line of Lua. That CI uploads them stood in one clause, without a command | The libraries of the last green run, of all platforms, with one loop; building them yourself is a section of its own |
| Which C# goes with them | Nothing said that the two must be of one commit | The commands check out the commit of the run |
| Package | Three steps by hand (copy, copy over it, build and install the generator), or a tarball | `make_upm_package.py` writes the folder into `Packages` of the project |
| **Tarball** | **Unity 6.7 blocks it by default** (below) | Written where the README names tarballs, in the package's README and in MIGRATING.md |
| Own type | The sample had a delegate for `math.max` and no type of the game, and the script stood inside the C# | A script file, a type with `[LuaCallCSharp]`, a delegate for a function of the script |
| `Tick` | Not in the sample | In `Update` |
| Build | Not one word | Four steps, the oldest Android and iOS, 16 KB pages, where the output is |

Times: the commands of step 1 take 14 s with the .NET SDK there, 8 s for an update. The game as IL2CPP code takes 2 minutes.

[C] Commands and files were extracted from the README and run. The package has a `.meta` for each library; those of the Android
arm64, iOS and macOS libraries are byte for byte those of `Assets/Plugins`, so platform and CPU survive. The Android 64-bit
libraries of the CI run have 0x4000 aligned segments. The script and the class print `LUA: gold: 5` and `bonus: 30` as IL2CPP
code at stripping level High, with the CI run's library for Linux.

## Unity and packages without a signature

- [S] Unity 6.3 and later check tarballs and packages of registries for a signature and show a warning for one without
  ([6000.3](https://docs.unity.com/en-us/engine/6000.3/manual/packages-list/upm-signature-lp/upm-signature)).
- [S] Unity 6.7 has a threshold, by default "Accept packages from Unity, Asset Store, or my organizations", at which "Package
  Manager blocks the installation" of a package without a signature
  ([6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)).
- [U] A folder in `Packages`, a folder on disk and a git URL are not in the lists of what is checked. No page says in words that
  they are not checked. So the `upm` branch of [release.md](../design/release.md) should work without a signature.

## Left

1. CI kept the libraries for 7 days (90 since `ci/library-artifacts`), and `main` has no run of its own: the newest one belongs to a pull request. A release
   ends both.
2. *Done on `ci/library-artifacts`.* The macOS library of CI was `arm64/libxlua.dylib` only; an Editor on an Intel Mac needs `xlua.bundle`.
3. Only an editor can show that Unity 6.7 takes the embedded package without a question and loads the library, and only a phone
   shows the build. `phone.py` ([PHONE.md](../../Test/MobileSmoke/PHONE.md)) does both with one command per platform, on a Mac.
