# Changelog

All notable changes to Rebornix are listed here. Older versions are described on the [Releases](https://github.com/cankaragoz11/Rebornix/releases) page.

## [Unreleased]

## [1.9.0] - 2026-12-28

### Changed
- **New look.** The whole interface was redrawn: navy and white themes with one blue action colour, lists of rows instead of walls of identical boxes, a clear path from *Back up* to *Restore* on the home page, numbered restore steps joined by a line, and a proper empty state when no backup is found. The restore steps now only show up once a backup is selected.
- **Motion.** Menu highlight, buttons, switches, tick boxes and the progress bar move smoothly. All of it switches off when animations are turned off in Windows.
- Quick Install cards fill the whole width of the window and each app has its own colour. The log panel at the bottom is closed until you open it.

### Fixed
- The window froze for up to a second when a page started another program (for example when opening Settings). Programs now start in the background.
- The bar at the bottom showed a green tick even when the last job had failed. It now shows a warning or error sign, and a long message ends with "…" and can be read by pointing at it.
- The header of the Logs page was squeezed in a small window.
- When saving a selection as a profile, *OK* stays off until you type a name.

## [1.8.0] - 2026-12-28

### Added
- **Is there enough space?** Before copying anything, Rebornix adds up the selected drivers, game saves and folders and compares the total with the free space on the target drive. It warns when the backup may not fit, and when a FAT32 stick can't take a file larger than 4 GB. *Calculate the size* shows the same numbers without starting a backup.
- **Browser bookmarks and extensions** (Back up page): bookmarks from Chrome, Edge, Firefox, Opera, Brave, Vivaldi and Yandex go into the backup as HTML files that any browser can import, one per browser profile. `Extensions.html` lists your extensions with links to their store pages. Passwords, history and cookies are never read, and nothing is written into the browser. Firefox keeps its live bookmarks in a database, so its own latest automatic copy is used.
- **Fonts** (Back up page): copies the fonts you installed for yourself. On the Restore page, step 6 opens both folders and says how to bring them back.
- **Developer settings** (Back up page): `.gitconfig`, settings, keybindings, tasks and snippets of VS Code, VSCodium and Cursor, Windows Terminal settings and the PowerShell profile. The backup also gets a small script that reinstalls your editor extensions. On the Restore page a button puts the files back and keeps a different existing file next to it as `.rebornix-old`. Only these known files are ever written. SSH keys are not copied, and the summary warns when a file seems to contain a password or access key.
- **PC information** (Back up page): motherboard, processor, graphics card, memory, drives, network card, sound, printers (with the address of network printers) and Windows version go into the backup as `PC-Info.txt`, with what to do when a driver is missing after the reinstall. *Show now* displays the same text without making a backup. The PC's serial numbers, network address and product key are left out; the file only says whether a Windows key is stored in the motherboard.
- **Is there a new version?** (Settings): asks GitHub when you press the button and opens the download page. Rebornix never checks by itself.

### Fixed
- The red "system drive selected" warning was cut off in a small window.

## [1.7.0] - 2026-12-27

### Added
- **Compare with another backup** (Restore page): pick an older backup and see what it has that this one doesn't: apps, game saves, your own folders, drivers and Windows settings. A newer version of the same app is not listed as a difference, and folders that lost files are pointed out. Wi-Fi names are encrypted, so only their number is compared. It changes nothing.

## [1.6.0] - 2026-12-26

### Added
- **Check backup** (Restore page, and after a backup): reads every file in the backup and tells you if something is missing, damaged or unreadable before you wipe the PC. It changes nothing.
- A backup now records the size and SHA-256 fingerprint of each file in `Data\checksums.json`. Backups made with older versions can still be checked, but only for missing files.

## [1.5.0] - 2026-12-23

### Changed
- New interface: calm warm-gray surfaces with a single accent color, no gradients, glows or floating animations.
- The sidebar is grouped into "Before reinstall", "After reinstall", "Tools" and "App" with single-color icons.
- The Home page shows the two phases as a path (01 back up → 02 restore) instead of three identical cards.
- The welcome screen follows the chosen theme and shows what is saved and in which order it comes back.
- The step-by-step guide has a lighter header and plain step numbers.
- Runs on .NET 10 (C# 14). CommunityToolkit.Mvvm 8.4.2.

### Fixed
- When started with `--lang` / `--theme`, the language and theme boxes now show the active choice.

### Maintenance
- Dependabot keeps NuGet packages and GitHub Actions up to date.

[Unreleased]: https://github.com/cankaragoz11/Rebornix/compare/v1.9.0...HEAD
[1.9.0]: https://github.com/cankaragoz11/Rebornix/compare/v1.8.0...v1.9.0
[1.8.0]: https://github.com/cankaragoz11/Rebornix/compare/v1.7.0...v1.8.0
[1.7.0]: https://github.com/cankaragoz11/Rebornix/compare/v1.6.0...v1.7.0
[1.6.0]: https://github.com/cankaragoz11/Rebornix/compare/v1.5.0...v1.6.0
[1.5.0]: https://github.com/cankaragoz11/Rebornix/compare/v1.4.0...v1.5.0
