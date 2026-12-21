# Running tests

## Visual Studio

Build the `Tests` project, open **Test > Test Explorer**, and run the tests
normally. No run settings file or environment variable is needed for the
default ROM location.

## Command line

From the repository root:

```powershell
dotnet test Tests/Tests.csproj
```

## Optional vanilla ROM tests

Tests marked `[TestCategory("RequiresVanillaRom")]` read ROM data.
They automatically look for a vanilla ROM at:

```text
C:\emu\NES\roms\Zelda2.nes
```

If the file is absent, those tests are **inconclusive/skipped**, not failed.
The remaining tests run normally. The ROM is not included in the repository;
these tests read it and make changes only in memory. An existing file must be
a valid vanilla Zelda II NES ROM; validation errors fail the test.

To use a different path, optionally set `Z2R_TEST_ROM`. This takes precedence
over the default; if the overridden path is missing, the tests are also skipped.
For a command-line run in PowerShell:

```powershell
$env:Z2R_TEST_ROM = 'D:\ROMs\Zelda2.nes'
dotnet test Tests/Tests.csproj
```

An already-running Visual Studio instance does not inherit environment changes
from a separate terminal. Keep the ROM at the default path for setup-free
Visual Studio runs.

To run only ROM-dependent tests:

```powershell
dotnet test Tests/Tests.csproj --filter "TestCategory=RequiresVanillaRom"
```

To exclude them:

```powershell
dotnet test Tests/Tests.csproj --filter "TestCategory!=RequiresVanillaRom"
```

In Visual Studio Test Explorer, filter with
`Trait:"TestCategory=RequiresVanillaRom"`, or prefix it with `-` to exclude them.
