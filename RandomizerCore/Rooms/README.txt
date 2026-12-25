Custom palace rooms

Put .json or .yaml room files directly here in Rooms/, then select
Custom under Palaces → Room Pool. The app refreshes the files before generation.

CustomRoomPool.yaml controls which rooms are included. Rooms in this folder
default to group CUSTOM. Add CUSTOM to the pool's groups_include list, or
enable it through a groups entry:

groups:
- name: CUSTOM
  priority: 1

The optional priority setting tries these rooms before regular priority 0
rooms when they fit.

The full field reference, including boss values, overrides, vanilla ROM
references, segmented rooms, and requirements, is in Rooms-File-Format.md
beside this README. In the source repository it lives at
docs/Rooms-File-Format.md.

The JSON and YAML examples below describe the same room. Save just one.

JSON example

{
  "name": "Example Room",
  "author": "Your name",
  "targetPalaceNumber": null,
  "tags": ["Local"],
  "connections": "0101",
  "sideview": "27600F08F75010F1D2071082138F1305D9136071D409A021D20B7102D10EE30082C29080A00F08",
  "enemies": "0739445E8B7C44",
  "elevatorScreen": 0
}

YAML example

name: Example Room
author: Your name
target_palace_number: null
tags: [Local]
connections: "0101"
sideview: "27600F08F75010F1D2071082138F1305D9136071D409A021D20B7102D10EE30082C29080A00F08"
enemies: "0739445E8B7C44"
elevator_screen: 0
