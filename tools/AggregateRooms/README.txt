AggregateRooms
==============

Combine Zelda II Randomizer room definitions into one JSON or YAML file.
Extract the archive and run AggregateRooms from a terminal. On Windows,
the executable is AggregateRooms.exe.

Windows example

  .\AggregateRooms.exe --output PalaceRooms.yaml first.json second.yaml

Linux and macOS example

  chmod +x ./AggregateRooms
  ./AggregateRooms --output PalaceRooms.yaml first.json second.yaml

Run chmod after extracting the ZIP to restore executable permissions.

Pass one or more .json or .yaml input files. You can mix formats in
one command. The output extension determines the format. Output follows
the order of the input files and the rooms within each file.

Convert existing enemy data for editing

  .\AggregateRooms.exe --output draft.yaml --convert-enemies first.json second.yaml

This adds an enemy_shuffle layout to each room with enemy data and keeps the
original enemies field or inherited fallback. The tool converts ordinary
enemies to selections using pool types such as Small and Flying. Special
entries such as strike-for-jar enemies and bosses use their names.
Add --rom <base.nes> when the input uses the vanilla ROM's enemy data.
For linked rooms, the tool converts the primary room's enemy data.
Shared definitions with an ambiguous source group are decoded as P125.
Use the draft and its terminal diagnostics as a starting point for editing.
Check the draft with ValidateRooms. The room format guide describes how
palace generation selects a layout and filters its enemy pools.

Join enemy layouts from z2edit

  .\AggregateRooms.exe --enemy-bytes 0572057904,0572058904

Copy each full hexadecimal enemy list, including its length byte. Separate
layouts with commas and no spaces, or repeat --enemy-bytes. Use 01 for an
empty layout. The command prints a YAML enemy_shuffle field to stdout.
Add --palace <1-7> to choose the palace for decoding enemy IDs. The default
is palace 1 (Palace125).

The example prints STRIKE_FOR_RED_JAR once, with a one_of for the two
possible Small enemy positions. The jar name works in every palace.
Empty and repeated alternatives keep their share of the roll.

Merge with an existing room

  .\AggregateRooms.exe rooms.yaml --room "Room A" --enemy-bytes 037904

This prints the merged enemy_shuffle field using the room's palace.
Add --output to write all rooms to a file instead.

  .\AggregateRooms.exe --output draft.yaml rooms.yaml --room "Room A" --enemy-bytes 037904,038904

The tool includes all choices from the existing enemy_shuffle. If there
is no authored layout, it converts the original enemies as the first
alternative and keeps the enemies field intact. Add --rom <base.nes> if
the room gets its enemies from the vanilla ROM. Include base definitions
for inherited layouts. For a linked room, name the primary room.

Use --help to see the command syntax.
