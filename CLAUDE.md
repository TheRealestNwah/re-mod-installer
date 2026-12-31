# re-mod-installer

WinForms app (.NET 8) that installs mods for the original RE1/2/3 PC games.

## Commands
Use `"C:\Program Files\dotnet\dotnet.exe"` if `dotnet --list-sdks` is empty (an x86 runtime-only install shadows it).
- Build: `dotnet build -c Release`
- Test: `dotnet test -c Release`
- Run: `dotnet run --project src/ReModInstaller`

## Layout
- `src/ReModInstaller/mods.json`: the mod catalogue (add mods here)
- `src/ReModInstaller/Downloader.cs`: fetches from classicrebirth.com; finds ModDB downloads
- `src/ReModInstaller/Installer.cs`: backup, copy, undo
- `src/ReModInstaller/BrowserForm.cs`: WebView2 window where the user downloads from ModDB
- `tests/ReModInstaller.Tests`

## Gotchas
- Never commit game or mod files. Download only from the authors' own pages.
- ModDB challenges automated clients (Cloudflare). Do not work around it: the user clicks Download in the app's
  browser window (never script the click), and the app matches the file by the file name and MD5 in `mods.json`. Update both on new releases.
- RE2 copies with `data\Pl0` etc. get junctions beside the .exe; never delete recursively through them.
- Support game copies as packaged for BioRand: RE2 has `Common`, `Pl0`, `Pl1` under `data`, HD files are already
  present and Classic REbirth is older than current. Do not link to game downloads anywhere in the repo.
- A game staying open is not proof it works: error boxes keep it open and HD can silently not load. Look at it.
- RE1 Classic REbirth 1.1.4 has its own HD loader (`HDLoader` in config.ini); TeamX's `bio1hd.asi` crashes it.
- RE3 must keep TeamX's `ddraw.dll` (REbirth 1.0.1): newer ones drop the plugin loader and crash `bio3hd.asi`.
- Archives are unpacked with Windows' `tar.exe` (handles zip and 7z).
