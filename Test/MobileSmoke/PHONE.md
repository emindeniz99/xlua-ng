# The phone test

On a Mac, in this repository, with your iPhone and your Android phone. Four
steps, and one file to send for each phone.

1. **Look what is missing**, as often as you like:

   ```sh
   python3 Test/MobileSmoke/phone.py doctor
   ```

   It takes a few seconds, changes nothing and prints a line for each thing: `OK`,
   `FIX` with what to do, or `LOOK` for something it cannot tell for certain. Go
   from the top and run it again until its last line is `DOCTOR: nothing to fix`.
   For one phone only, add `--only ios` or `--only android`. It asks for:

   - Unity 2021.3 or newer (best 6000.3) from Unity Hub, signed in, with the iOS
     and Android modules (with SDK, NDK and OpenJDK);
   - Xcode 15 or newer, opened once, with your Apple ID (Settings, Accounts; a
     free one works) and its signing certificate (Manage Certificates);
   - `cmake` and the .NET SDK (`mise install dotnet`);
   - the phones, connected by cable and unlocked, on iOS 17 and Android 8 or newer.
     iPhone: tap Trust, and turn on Settings, Privacy & Security, Developer Mode
     (the switch appears when Xcode is open and has seen the phone). Android: turn
     on USB debugging in Developer options and tap Allow.

   On a new Mac, install Xcode first: `git` and `python3` come with it.

2. **iPhone**. No Low Power Mode, and with the internet: the phone needs it when
   you trust your own app.

   ```sh
   python3 Test/MobileSmoke/phone.py ios
   ```

3. **Android**. No battery saver.

   ```sh
   python3 Test/MobileSmoke/phone.py android
   ```

4. **The pool for small objects**, a fourth app beside the others. On Android xLua has its own memory
   pool, and this app is without it; on an iPhone xLua has none, and this app is with it: it tells
   whether iPhones should have it, too. With a free Apple ID, delete `xLua off` first.

   ```sh
   python3 Test/MobileSmoke/phone.py android --app malloc
   python3 Test/MobileSmoke/phone.py ios --app pool
   ```

Send the file that the last line names, one for each phone, after the last step:

```text
SEND THIS FILE: /Users/you/xlua-ng-phone/xlua-ng-phone-ios.txt
```

It is there also when something went wrong, so send it then, too. Your home
folder, the phone's name and id, your signing team and mail addresses are left
out of it.

## What happens in steps 2 and 3

The command builds xLua's native libraries, makes a Unity project in
`~/xlua-ng-phone`, and builds, installs and starts three apps, one after the
other:

| App | Lua | Incremental collector | Stripping |
|---|---|---|---|
| `xLua on` | 5.5 | on | High: Unity's defaults |
| `xLua off` | 5.5 | off | Medium |
| `xLua luajit` | LuaJIT | on | High |
| `xLua malloc`, Android, only in step 4 | 5.5 with [`XLUA_SMALL_BLOCKS=OFF`](../../docs/design/small-blocks.md) | on | High |
| `xLua pool`, iPhone, only in step 4 | 5.5 with `XLUA_SMALL_BLOCKS=ON` | on | High |

- The Unity builds take longest. `The phone is needed now` says when it is.
- Leave the phone unlocked. `ACTION NEEDED:` says when you have to tap something;
  the command goes on by itself.
- The Mac may ask for a password for `codesign`: type the one of your Mac account
  and choose Always Allow, or the build waits.
- `PROBLEM:` ends the command and says what to do. The same command then goes on
  from there: what is built and what has passed is not done again. `--again`
  forgets the results.
- Another iPhone, or another Android phone, runs the apps again, and its results
  replace the first one's in the file: send or copy the file before.
- On the phone, each check is a line, PASS or FAIL. The app shows a large PASS or
  FAIL at the end, and **Copy the result** copies the same text. LuaJIT has no
  limits and no LuaScript, so 6 checks say NOT RUN there.

`PASS Vector maths (42 of 42 in xlua.c)` says that xLua calculates with Unity's
vectors without a call into C#. With fewer, the line names what C# does instead: the
results are right, but these operations are several times slower on that phone.

A check that ends the app counts as FAIL: the app starts again, leaves that
check out and runs the others.

With a free Apple ID a phone holds 3 apps that you signed yourself: delete the
apps of another test, such as MoonSharp's, before you run this one. To run one
app only, add `--app on`, `--app off`, `--app luajit`, `--app malloc`
(Android) or `--app pool` (iPhone).

## The numbers in the file

Under `SPEED` the apps stand side by side, with their ratio to the first one.

- **`BENCH`**: nanoseconds, the median of 5 runs of about 40 ms, then the lowest
  and the highest. `static`, `instance`, `property` and `struct` are calls from Lua
  into C# with generated code; `inherited` ones are declared three classes up, as most
  members of a component; `instance through reflection` is one without. `C#
  calls Lua` is `LuaFunction.Call`, `as Func` a delegate with two numbers.
- **`game_`**: nine small programs in plain Lua ([games.lua](games.lua)), one
  operation each. MoonSharp's phone test runs the same text, so these lines and
  their mean can be compared.
- **`FRAMES`**: a small game with 60 objects takes one step in each frame of the
  app ([Test/FrameGarbage](../FrameGarbage/README.md)), for ten seconds as xLua's
  examples write it, then for five so that it leaves little garbage. The garbage is
  that of C#.

- **`MEMORY`**: 100,000 small tables made and dropped, in MB by Lua's count. Where the app has the
  pool, also what it holds, and for how many bytes. Compare the times of `pool` or `no pool` with
  `collector on`: `struct`, `game_vectors`, `game_path` and `game_inventory` make the most
  objects.

LuaJIT compiles nothing on an iPhone, as iOS does not allow it: there it is an
interpreter. The apps have `XLUA_STRICT_ARGUMENTS`, as the quick start sets it,
which checks the arguments of each call.

## Once by hand

- In Unity, open `~/xlua-ng-phone/android` and then `~/xlua-ng-phone/ios`, with that
  platform active, and run **XLua > Validate Setup**: send what the Console says. It
  should name no fault of the native plugin; no Unity Editor has run that check yet.

## Other options

- Without `cmake`: `--run ID`, a run of `native-build.yml`, takes its libraries.
  They have no LuaScript, so 4 checks say NOT RUN, and there is no LuaJIT app.
- `--dry-run` prints the commands without running them.
- To clean up, delete the apps and `~/xlua-ng-phone`.
