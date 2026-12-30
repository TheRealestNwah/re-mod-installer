# re-mod-installer

WinForms app (.NET 8) that installs mods for the original RE1/2/3 PC games.

## Commands
Use `"C:\Program Files\dotnet\dotnet.exe"` if `dotnet --list-sdks` is empty (an x86 runtime-only install shadows it).
- Build: `dotnet build -c Release`
- Test: `dotnet test -c Release`
- Run: `dotnet run --project src/ReModInstaller`

## Layout
- `src/ReModInstaller/mods.json`: the mod catalogue (add mods here)
- `src/ReModInstaller/Downloader.cs`: resolves ModDB / classicrebirth.com pages
- `src/ReModInstaller/Installer.cs`: backup, copy, undo
- `tests/ReModInstaller.Tests`

## Gotchas
- Never commit game or mod files. Download only from the authors' own pages.
- ModDB links are resolved per run (mirror URLs expire); verify the page's MD5.
- Archives are unpacked with Windows' `tar.exe` (handles zip and 7z).
