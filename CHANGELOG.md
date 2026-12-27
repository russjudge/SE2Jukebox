# Change log

What changed with each commit, newest first. Changes that are not in a commit yet are under "Not committed yet".

## Not committed yet

- First version. The Jukebox block (Decor > Sound): one large block, 1 kW, made of 10 steel plates, 10 construction
  components, 1 motor, 4 electronic components and 4 glass.
- It plays its list in a random order, for ever: the record changer puts a record on (4.5 seconds), the record turns
  while the song plays, and it is put back at the end.
- A new jukebox's list has the game's own "Music" tracks, the Space Engineers 1 music and "Working As Intended",
  each song once: the twenty Space Engineers 1 songs that the game has itself, and one file that was there twice,
  are left out.
- On the Control page: volume (0 to 100%), how far it is heard (up to 500 m, quieter with distance), the list with
  "Remove" for each track, the removed tracks and the player's own music files with "Add", and "Next track".
- Each jukebox's settings are saved with the world.
- The player uses the jukebox by aiming at the row of four red and four blue keys on its front, no longer at any part
  of the cabinet.
- Two new buttons on the Control page: "Order" (random, or in sequence) and "Repeat the list" (on, or off: it stops
  after the last track). A new jukebox plays at random and repeats, as before.
- Each of the eight selector keys on the front is now a place to use the jukebox, and only the key the player aims at
  lights up. For that, key A1 no longer moves in when a record is chosen.
- A small display on the deck, to the left of the turntable, shows the title of the track that is being put on or
  played. It is one of the game's own LCD screens (512 x 128), added to the model by `Art\build_jukebox.py`.
