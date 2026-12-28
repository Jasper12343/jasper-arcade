# Jasper Arcade: design and plan

**Goal:** one Windows file that shows Jasper's games, fetches them by itself, and starts them on any PC.

## Approaches
- **Own launcher, public downloads (chosen by Jasper):** works on any PC and for friends, no sign-in.
- Own launcher, private downloads: every PC needs a GitHub sign-in.
- Browser page: no install, but the Unreal game cannot run there.
- DuoArcade itself: only accepts Cheetah builds and only syncs on a local network.

## Design
- `catalog.json` on the main branch lists games: id, title, tagline, version, url, sha256, size, exe, cover.
- Game zips are assets of releases in this repo. Game source stays in its private repos.
- `JasperArcade.exe` is one .NET Framework 4.8 WPF file. Nothing to install on Windows 10/11.
- On start it reads the catalog, then installs missing or outdated games one by one, smallest first.
- Files live in `%LOCALAPPDATA%\JasperArcade`. Without internet, the last catalog and installed games still work.
- `publish.ps1` copies the newest releases from the private repos here and updates the catalog.

## Rules
- Downloads must come from this repo, match the SHA-256, and unpack inside their own folder.
- A failed or interrupted download never damages the installed version; it resumes next time.
- A running game is never replaced. The update waits.
- Saves are outside the game folders, so updates leave them alone.

## Build order (each step has its tests in tests/Tests.cs or a live check)
1. `src/Core.cs`: catalog, download, verify, unpack, swap.
2. `src/App.cs`: window, cards, progress, Play.
3. `publish.ps1`: publish games, then catalog, then launcher.
4. Live check: start with an empty folder and no GitHub sign-in, install all three, start each one.

## Cases the tests must cover
Wrong hash, no internet, interrupted download, zip escaping its folder, game running during an update.
