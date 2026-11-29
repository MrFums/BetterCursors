> [!CAUTION]
> # PROOF OF CONCEPT: FOR SPT 5.0 ONLY
> **This version is a proof of concept of a client mod running on SPT 5.0.** It is not for SPT 4.1.
>
> - SPT 5.0 is still in bleeding edge testing, and this port has only been tried on that build (game 1.3.5.1.48982).
> - Expect bugs. Things may break with any SPT 5.0 update.
> - **On SPT 4.1, use [Better Cursors 1.0.0](https://github.com/MrFums/BetterCursors/releases/tag/v1.0.0) instead.**

# Better Cursors

Swap the game's cursor for a sharp one, pick its size and colour.

The game's cursor is small and Windows stretches it, so a large Windows pointer makes it blurry. Better Cursors draws the cursor at the exact size you pick, so it stays sharp.

![Better Cursors](imageExamples/Cursor.webp)

## Install
SPT 5.0. Client only, nothing goes on the server. Extract the zip into your SPT folder. It puts the plugin in `BepInEx\plugins\BetterCursors`.

To remove it, delete that folder.

## Settings
Press **F12** in game > Fums-BetterCursors, or edit `BepInEx\config\com.fums.bettercursors.cfg` with the game closed. The cursor is left alone until you pick a set.

On the current SPT 5.0 test builds F12 is broken (an SPT bug), so use the config file until SPT fixes it.

- **Cursor set**: Off (the default), the game's own cursors, or one of the 10 sets that come with it.
- **Size (pixels)**: how big the cursor is. The game's own is about 41.
- **Draw mode**: Software keeps it sharp at any size. Hardware follows the mouse a frame sooner but Windows may blur it.
- **Hover style**: over something you can click, Normal turns the cursor the hover colour, Hand swaps it for a pointing hand.
- **Colour** and **Hover colour**: a hex code, such as `#4DA3FF`. White (`#FFFFFF`) leaves a cursor as it's drawn.

## Your own cursors
Make a folder in `BepInEx\plugins\BetterCursors\cursors` with an `idle.png` in it and restart the game. It shows up in **Cursor set**. Big images (256 px) stay sharpest.

## Credits
The Kenney sets are made from Kenney's [Cursor Pack](https://kenney.nl/assets/cursor-pack) (CC0).

## Reporting issues
Please report issues in my Discord thread on the SPT server [here](https://discord.com/channels/875684761291599922/1562201063535415536), in this mods issue section, or on [GitHub issues](https://github.com/MrFums/BetterCursors/issues).
