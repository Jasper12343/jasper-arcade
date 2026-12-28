# Jasper Arcade

One launcher with all my games.

**[Get Jasper Arcade for Windows](https://github.com/Jasper12343/jasper-arcade/releases/latest/download/JasperArcade.exe)**

Open `JasperArcade.exe`. It installs the games by itself (about 500 MB the first time) and keeps them up to date. Once installed, they start without internet.

Windows may say the publisher is unknown, because the program is not signed. Choose **More info**, then **Run anyway**.

## Games
- **Empty the Fountain:** grab a million coins from a giant wishing fountain.
- **3D Flappy Bird:** fly through the pipes alone, or race a friend online.
- **One Million Bubbles:** pop every one of 1,000,000 bubbles.
- **Junkyard Brawl:** collect scrap, build bots and forge weapons against up to 3 others.
- **TAG Remastered:** don't be it when the time runs out. For 2 players on one PC, or on two PCs in the same network.

## For Jasper
- **New version of a game:** release it in its own repo as usual, then double-click `Publish.cmd`.
- **New game:** add it to `games.json` with a picture in `covers`, then double-click `Publish.cmd`.
- **Change the launcher:** edit `src`, run `build.ps1`, then `publish.ps1 -Launcher 1.1`.

Games are installed in `%LOCALAPPDATA%\JasperArcade`.
