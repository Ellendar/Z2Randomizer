Z2Randomizer command-line guide
==============================

Getting started
---------------

Extract the entire CommandLine archive for your platform and open a terminal
in the extracted folder. The executable includes .NET. Keep the data files
and subfolders beside it.

On Linux and macOS, run chmod +x ./Z2R after extracting a nightly-build ZIP.
Release tar.gz archives preserve executable permissions.

  Windows x64 (PowerShell)    .\Z2R.exe --help
  Linux x64                   ./Z2R --help
  macOS Apple Silicon         ./Z2R --help

PalaceRooms.json contains the bundled palace room definitions. Generation
settings select which rooms can be drawn from it. DefaultPlayerOptions.json
supplies player settings such as the sprite, music, and low-health beep.
CustomRoomPool.yaml and the Rooms/ folder let you define your own room pool.

Generate a ROM from flags
-------------------------

Put a clean, unmodified US release of Zelda II: The Adventure of Link in
the extracted folder as Zelda2.nes, or pass its path with -r. The examples
use a flag string from the current Standard preset. To use your own
settings, copy the flag string from the randomizer of the same version.

Windows (PowerShell)

  mkdir output
  .\Z2R.exe -f 'AAABvvyhALt3kTALsjKBoqqc9bx+7pWVbXrWoBBDhABLAMR' -r Zelda2.nes -o output -s 20261130

Linux and macOS

  mkdir -p output
  ./Z2R -f 'AAABvvyhALt3kTALsjKBoqqc9bx+7pWVbXrWoBBDhABLAMR' -r Zelda2.nes -o output -s 20261130

Quote paths that contain spaces. Use -o to point to a folder that already
exists. Z2R prints the path to the generated Z2_<seed>_<flags>.nes and to
the matching .mlb debug-symbol file if one is emitted. With -o omitted,
Z2R uses the directory in the ROM path, or the current directory when
you pass a bare filename.

Use -s to pin an integer seed. If you omit it, Z2R chooses a seed and
prints it with the flag string. To reproduce a ROM, use the same Z2R
version, base ROM, generation settings, seed, player options, and any
custom room or other asset files. Running the same command in the same
output folder overwrites the matching output files.

Use a configuration file or player options
------------------------------------------

To set generation options in JSON, save this example as settings.json.
Properties you omit start with the randomizer's configuration defaults.

  {
    "NormalPalaceStyle": "RANDOM_WALK",
    "RoomPoolOption": "V5_0"
  }

Use -c in place of -f. The CLI takes the seed from -s or chooses one
when -s is omitted, even if the configuration file contains a Seed field.

  .\Z2R.exe -c settings.json -r Zelda2.nes -o output -s 20261130

To customize player settings, copy DefaultPlayerOptions.json to
player-options.json and edit that copy. Pass it with -po alongside
either -c or -f. Z2R applies these settings over the generation
configuration. If you omit -po, Z2R loads the packaged defaults.

  .\Z2R.exe -c settings.json -po player-options.json -r Zelda2.nes -o output -s 20261130

For these and later commands, use ./Z2R in place of .\Z2R.exe on Linux
and macOS.

Use a custom room pool
----------------------

Change RoomPoolOption in settings.json to "CUSTOM" and rerun the -c
command. You can also use a flag string with Palaces > Room Pool set to
Custom in the desktop app. Z2R reads CustomRoomPool.yaml beside the
executable when run from the extracted folder. Edit or replace this
file to choose groups, include or exclude individual rooms, or set
room overrides.

Put loose .json or .yaml room files directly in Rooms/ beside the
executable. These rooms default to group CUSTOM, which is enabled in the
packaged CustomRoomPool.yaml. See Rooms/README.txt for room examples.

Troubleshooting
---------------

  Missing ROM            Check the -r path and quote it if it has spaces.
  Invalid ROM            Use a clean US ROM before applying any patches.
  Missing/invalid flags  Use -f with the complete string from this version,
                         or pass a JSON configuration with -c.
  Output path error      Create the folder first and point -o to it.
  Missing data files     Extract the whole archive into one folder. For a
                         custom pool, check CustomRoomPool.yaml and Rooms/.
