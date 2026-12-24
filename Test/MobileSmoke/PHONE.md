# The phone test

On a Mac, in this repository, with your iPhone and your Android phone.

0. **Look what is missing**, as often as you like:

   ```sh
   python3 Test/MobileSmoke/phone.py doctor
   ```

   It takes a few seconds, changes nothing and prints a line for each thing.
   `FIX` says what to do, `LOOK` is something it cannot tell for certain. Go from
   the top and run it again until it ends with `DOCTOR: nothing to fix`. It asks
   for:

   - Unity 2021.3 or newer (best 6000.3) from Unity Hub, signed in, with the iOS
     and Android modules (with SDK, NDK and OpenJDK);
   - Xcode 15 or newer, opened once, with your Apple ID (Settings, Accounts; a
     free one works) and its signing certificate (Manage Certificates);
   - `cmake` and the .NET SDK (`mise install dotnet`);
   - the phones, on iOS 17 and Android 8 or newer, as in step 2.

   On a new Mac, install Xcode first: `git` and `python3` come with it. Every
   other command ends with `PROBLEM:` and the same sentences when something is
   missing.

1. **Prepare**, once: builds the native libraries and makes two Unity projects
   in `../xlua-phone`.

   ```sh
   python3 Test/MobileSmoke/phone.py prepare
   ```

   It works when it ends with `PREPARED: ...`. Without `cmake`, add `--run ID`,
   a run of `native-build.yml`; its libraries have no LuaScript, so 4 checks
   then say NOT RUN and the result `PASS, 4 not run`. For one platform only, add `--only ios` or `--only android`.

2. **Phones**: connect them by cable and unlock them. iPhone: tap Trust, and
   turn on Settings, Privacy & Security, Developer Mode (the switch appears when
   Xcode is open and has seen the phone). Android: turn on USB debugging in
   Developer options and tap Allow. No Low Power Mode or battery saver. The
   iPhone needs the internet when you trust your own app on it.

3. **iPhone**:

   ```sh
   python3 Test/MobileSmoke/phone.py ios
   ```

4. **Android**:

   ```sh
   python3 Test/MobileSmoke/phone.py android
   ```

   Steps 3 and 4 build, install and start two apps, `xLua High` and `xLua
   Medium` (the stripping levels), one after the other. Leave the phone unlocked.
   `ACTION NEEDED:` says when you have to tap something; the command goes on by
   itself. The Mac may ask for a password for `codesign`: type the one of your
   Mac account and choose Always Allow, or the build waits. On the
   phone, each check is a line, PASS or FAIL, with a large PASS or FAIL on top at
   the end. It works when the command prints, for each app:

   ```text
   XLUA_PHONE_RESULT PASS: 22 passed, 0 failed, stripping High, <phone>, build <id>
   ```

5. **Send** the four files that the commands name at the end (in
   `../xlua-phone/results`), or a photo of each app's last screen. On the phone,
   **Copy the result** copies the same text.

With a free Apple ID a phone holds 3 apps that you signed yourself, and
MoonSharp's phone test has two more: delete the apps of one test before you
run the other.

A check that ends the app counts as FAIL: the app starts again, leaves that
check out and runs the others. The BENCH lines are the time of one call from Lua
to C#: the median, then the lowest and highest of 7 runs. Since 2026-12-24 the app has
`XLUA_STRICT_ARGUMENTS`, as the quick start sets it, which checks the arguments of each call: do
not compare with older results. To print the commands
without running them, add `--dry-run`. To clean up, delete the two apps and
`../xlua-phone`.
