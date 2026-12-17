# World editor for AAEmu 3.5

A 3D world editor that runs inside the game server and opens in a browser. Fly over the real terrain,
see every NPC and object spawn point, and move, turn, resize, remove or add spawn points. Changes show
up in game straight away, and **Save** keeps them across restarts.

## What you need

- An AAEmu-3.5 server you build from source (.NET SDK, same as the server itself).
- The game client files configured for the server, as for height maps and collision. They give the
  terrain and the real object shapes. Without them the terrain is flat and objects are drawn as cubes.
- A browser on the server PC. The page's three.js files are shipped with the editor, so no internet access is needed.

## Setup

1. Add the editor to your server source, either by merging the branch or with `git am` on the
   patch files.
2. Rebuild the game server (`dotnet build AAEmu.Game/AAEmu.Game.csproj -c Release`) and start it as usual.
3. On the server PC, open **http://127.0.0.1:1290** and sign in as user `editor` with the password
   stored in `%LOCALAPPDATA%\AAEmu.WorldEditor\password-<port>.txt` (a random password is created on
   first start; the file is readable only by the server account).

Settings (in your World config, both optional):

- `WorldEditorEnabled` (default `true`): turn the editor off with `false`.
- `WorldEditorPort` (default `1290`).

The editor only listens on 127.0.0.1 and requires HTTP Basic authentication; Host, Origin and JSON
request checks protect edit requests. The page is served with a strict Content Security Policy.

## Using it

- Mouse and WASD to fly. Click a cube for details, **F** to fly to it.
- **G** move arrows, **R** turn, **[** / **]** size, **Del** remove (it can be restored),
  **Ctrl+Z / Ctrl+Y** undo and redo.
- **Add to the world** panel: search NPCs or objects by name or id, then click the ground to place them.
- **Save** (or Ctrl+S) writes your changes. Until you save, a restart undoes them.

## Where changes go

Saved edits go to `Data/Worlds/main_world/world_editor.json` in the server's output folder (next to the
exe). The original spawn files are never changed. The previous file is backed up to
`world_editor_backups/` on every save (the newest 10 automatic backups are kept). The server applies the
file at startup, right after the spawn files load, and logs "World editor: applied world_editor.json".

To undo everything you saved: stop the server and delete or rename `world_editor.json`.

That file lives in the build output, so copy it somewhere safe before you wipe or rebuild that folder.

## Good to know

- It shows spawn points, not live NPCs (most NPCs only exist while a player is nearby).
- Several game spawners often share one spot. The editor moves and removes them together.
