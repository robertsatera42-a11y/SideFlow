# Building SideFlow.exe

`SideFlow.exe` is built as a Windows self-contained single-file app. That means people can download it, unzip it, and run it without installing the .NET runtime first.

## Local publish

From the repository root, run:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-sideflow.ps1
```

This creates:

- `publish\SideFlow-win-x64\SideFlow.exe`
- `publish\SideFlow-win-x64.zip`

The app stores its database and plugin files under `%LocalAppData%\SideFlow`, so the executable can be launched from any folder on the machine.

## Raw dotnet command

If someone prefers not to use the script, this command produces the same single-file executable:

```powershell
dotnet publish src\Tasklist.App\Tasklist.App.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -o publish\SideFlow-win-x64 `
  /p:PublishSingleFile=true `
  /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:DebugType=None `
  /p:DebugSymbols=false
```

## Sharing through GitHub

`publish/` is ignored by git, so the compiled `.exe` is not meant to live in the repository itself.

If you want other people to download a ready-made build without compiling it themselves:

- Run `powershell -ExecutionPolicy Bypass -File .\publish-sideflow.ps1`
- Take `publish\SideFlow-win-x64.zip`
- Upload that zip to a GitHub Release manually

If someone clones the repository instead, they can build their own copy by running the same script locally.

## What other people need

To build their own `SideFlow.exe`, other people only need:

- Windows
- The .NET 8 SDK
- This repository

Then they can run either:

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-sideflow.ps1
```

or the raw `dotnet publish` command above.

## Notes

- `publish/` is ignored by git, so compiled `.exe` files are not committed to the repository.
- Because the executable is unsigned, Windows SmartScreen may show a warning on some machines until you code-sign it.
