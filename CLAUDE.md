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
- `tests/ReModInstaller.Tests`

## Gotchas
- Never commit game or mod files. Download only from the authors' own pages.
- ModDB challenges automated clients (Cloudflare). Do not work around it: the app opens the page and
  matches the user's browser download by the file name and MD5 in `mods.json`. Update both on new releases.
- Archives are unpacked with Windows' `tar.exe` (handles zip and 7z).
