# SE2Jukebox

Built with Claude Code

A Space Engineers 2 prototype plugin that adds the **Jukebox**: a decorative block that plays music in a random order,
with a record changer that moves and lamps that light up.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

**Taking the plugin away removes the block.** If you load a save without this plugin, the game drops every Jukebox
in it, and saving then makes that permanent. The rest of the ship is untouched.

## Try it

1. Unzip anywhere.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Load a world, open the build menu and find the **Jukebox** (Decor > Sound).
4. Place it on a floor or against a wall of a grid that has power, and weld it. It picks a record, takes 4.5 seconds
   to put it on, and plays.
5. Look at one of the red and blue keys on the jukebox's front (it lights up) and press the use key. On the **Control** page, below the on/off switch, are its volume, how
   far it is heard, and its list of tracks.

Prefer starting from Steam? Add this to the game's Launch Options instead. The game reads only one `-plugins:`
argument, so list several plugins in it with `;` between them:
`-plugins:"C:\full\path\to\SE2Jukebox.dll"`

## What it does

| | |
|---|---|
| Size | takes one large block (2.5 m); the cabinet is life-size, 0.8 x 1.5 x 0.65 m, and stands on the floor at the back of it |
| Power | 1 kW |
| Recipe | 10 steel plates, 10 construction components, 1 motor, 4 electronic components, 4 glass |
| Attaches | underneath and at its back |

- **Music.** A new jukebox has every track on its list: the game's own Sound Block tracks whose title starts with
  "Music", the Space Engineers 1 music and "Working As Intended" (the files in `Music\` beside the DLL). No song is
  on it twice: the Space Engineers 1 songs that the game already has are left out.
- **Order.** Random (every track on the list once, then all of them again in a new order) or in sequence, the order
  of the list. Set with the "Order" button; a new jukebox plays at random.
- **Repeat.** On for a new jukebox: after the last track the list starts again. With "Repeat the list" off it stops
  after the last track; "Next track", or switching it off and on, starts the list again.
- **Each song:** the record changer picks a record and puts it on (4.5 seconds), the record turns while the song
  plays, and it is put back when the song ends. Without power, or switched off, the music stops and the lamps go dark.
- **Display.** A small screen beside the turntable shows the title of the track that is being put on or played, and
  is blank otherwise. It is one of the game's own LCD screens, so its colours and letter size can be changed in the
  game's screen settings; the jukebox writes the text.
- **Volume** 0 to 100% and **range** 1 to 500 m. The music gets quieter with distance and is gone at the range.
- **The list.** "Remove" takes a track off this jukebox's list; it then appears under "Music to add", where "Add"
  puts it back. "Next track" skips the current song.
- **Your own music.** Put .mp3, .ogg, .wav or .flac files in `%APPDATA%\SpaceEngineers2\Jukebox\My Music` (the panel
  has a button that opens it), press "Look again" and add them, or type a file's full path and press "Add file".
- Each jukebox keeps its own settings and list, and they are saved with the world.

## Keys

None.

## Known limits

- Prototype: single player only.
- The game's own tracks follow the game's sound volume settings; music files only follow the master volume, and may
  play on while the game is paused.
- Music is not affected by walls or by vacuum.
- Your own files are remembered by their path: a file that is moved or deleted is skipped.
- The music in `Music\` belongs to Keen Software House. Don't pass the zip on to people outside it without asking them.
- Built against Space Engineers 2 4.1.1.97 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\Jukebox\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`.

## Build from source

`run-game.ps1` builds, deploys a copy to `bin\Deploy` and launches the game.
`package.ps1` makes the shareable zip in `dist\`.

The block's files in `Content\` and the music in `Music\` are made, not written by hand:

- `Art\build.ps1` makes the models, textures, animation, icon and definitions from `Starline-Jukebox.glb`.
  It needs Blender.
- `Art\convert_music.ps1` makes `Music\` (Ogg Vorbis files and `tracks.json`, the list with their titles) from the
  `SE1\` folder and `WorkingAsIntended.mp3`. It needs Blender too, for its sound library. `Music\` is not in git;
  run this once after cloning.
