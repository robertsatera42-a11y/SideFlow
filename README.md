# Tasklist

Tasklist is a Windows-first desktop task app with a persistent edge bar. The bar stays visible on the left or right side of the primary monitor, and clicking or hovering it opens a slide-out task panel over your current work.

## What is implemented

- Borderless WPF edge bar that stays on top
- Slide-out task panel with projects, task creation, editing, completion, deletion, and reorder controls
- Local SQLite persistence for tasks, projects, settings, and installed plugins
- System tray fallback with open, settings, and exit actions
- Settings for edge side, bar width, launch on startup, open mode, and notifications
- Curated plugin installation flow with `manifest.json`
- Named-pipe JSON-RPC host for plugins to create/update/complete tasks, show notifications, and register quick actions

## Project structure

- [Tasklist.sln](Tasklist.sln)
- [src/Tasklist.App](src/Tasklist.App)
- [docs/BUILDING-SIDEFLOW.md](docs/BUILDING-SIDEFLOW.md)
- [docs/PLUGIN-SDK.md](docs/PLUGIN-SDK.md)
- [examples/CodexNotifierPlugin](examples/CodexNotifierPlugin)

## Building and Running the Project

1.  **Install the .NET 8 SDK:**
    Download and install the .NET 8 SDK from [the official .NET website](https://dotnet.microsoft.com/download/dotnet/8.0).

2.  **Navigate to the project directory:**
    Open a terminal or command prompt and navigate to the root directory of the project.

3.  **Restore dependencies:**
    Run the following command to restore the necessary NuGet packages:
    ```bash
    dotnet restore
    ```

4.  **Build the project:**
    Run the following command to build the application:
    ```bash
    dotnet build
    ```

5.  **Run the project:**
    Run the following command to start the application:
    ```bash
    dotnet run --project src/Tasklist.App/Tasklist.App.csproj
    ```

6.  **Build a distributable `SideFlow.exe`:**
    Run the packaging script from the repository root:
    ```powershell
    powershell -ExecutionPolicy Bypass -File .\publish-sideflow.ps1
    ```
    This creates `publish\SideFlow-win-x64\SideFlow.exe` and `publish\SideFlow-win-x64.zip`.
    You can then upload the zip to GitHub Releases manually if you want other people to download a ready-made build.

## Next recommended steps

1. Install the .NET 8 SDK and restore packages.
2. Build and run the WPF app.
3. Replace the placeholder tray/app icon assets if you want custom branding.
4. Create the first real plugin package using the example manifest and SDK notes.
