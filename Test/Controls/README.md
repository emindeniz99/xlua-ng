# Standing controls: planted faults

A test suite that passes says nothing about the faults it would miss. The patches
in [`faults/`](faults) break the C glue or the C# side on purpose, one place each,
and `check.py` fails when the test that guards the place does not notice. They are
for the moments when a guard can get lost in silence: a test that is rewritten, a
check that moves to another function, a new fast path that skips it.

The survey they come from, with what each kind of fault found, is
[docs/research/2026-12-24-planted-faults.md](../../docs/research/2026-12-24-planted-faults.md).

## Running

It needs Python 3.9, git, CMake, a C compiler, Mono and the .NET SDK of
[mise.toml](../../mise.toml):

```sh
python3 Test/Controls/check.py                  # every fault
python3 Test/Controls/check.py limit sandbox    # those with a word in their file name
```

The script copies the working tree to a temporary folder, with your uncommitted
changes, builds it there and never touches the repository. The named tests have to
pass in the copy first. Then it plants one fault at a time, builds what it touches
and runs the tests that the patch names. It exits with 1 when

- a test does not notice its fault (`NOT NOTICED`),
- a patch no longer applies (`STALE`) or does not compile,
- a named test does not exist, or fails without a fault.

A test that hangs or ends the process has noticed the fault too: some of these
faults are endless loops. Such a fault takes the whole `--timeout`, 60 seconds.
All 18 take five minutes on four cores, three of them in such loops.

## Adding a fault

1. Break one line in your working tree, in a way that a programmer could: a check
   that is gone, a boundary off by one, a case that is forgotten.
2. Find or write the test that has to fail, and see it fail.
3. Save the difference with a few lines before it, then undo the change:

   ```sh
   { echo "Fault: a stop that pcall caught is not armed again, so the script goes on"
     echo "Test: sandbox nothing ran after the stop that pcall caught"
     echo; git diff; } > Test/Controls/faults/limit-pcall.patch
   git restore build Assets
   ```

   `Fault:` says what is broken and what that lets happen. Each `Test:` line names
   one test that has to fail:

   | Kind | Test |
   |---|---|
   | `native core_limits` | a check of `Test/Native/native_regression.py` or `core_regression.py`, on a legacy library with `XLUA_LUASCRIPT=ON` |
   | `sandbox words` | `core_smoke.c` with `core_sandbox_cases.txt`, on the core preset; the words are part of the failure message |
   | `core TestTimeLimit` | a method of `Test/Core`, on .NET |
   | `managed Class.Case` | a case of `Test/UnitTest`, on Mono |
4. Run `check.py` with the name of the file.

Keep the set small, at one or two faults per guard that matters. When a patch goes
stale because the code moved, plant the same fault in the new place. Remove one only
when the guard itself is gone.
