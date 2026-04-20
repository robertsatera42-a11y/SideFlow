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

- [Tasklist.sln](/C:/Users/rober/OneDrive/Plocha/Tasklist/Tasklist.sln)
- [src/Tasklist.App](/C:/Users/rober/OneDrive/Plocha/Tasklist/src/Tasklist.App)
- [docs/PLUGIN-SDK.md](/C:/Users/rober/OneDrive/Plocha/Tasklist/docs/PLUGIN-SDK.md)
- [examples/CodexNotifierPlugin](/C:/Users/rober/OneDrive/Plocha/Tasklist/examples/CodexNotifierPlugin)

## Build notes

This repo is set up for `.NET 8` + `WPF` on Windows. The current machine does not have the `dotnet` SDK available on `PATH`, so the app structure and source have been implemented but not compiled in this environment yet.

## Next recommended steps

1. Install the .NET 8 SDK and restore packages.
2. Build and run the WPF app.
3. Replace the placeholder tray/app icon assets if you want custom branding.
4. Create the first real plugin package using the example manifest and SDK notes.
