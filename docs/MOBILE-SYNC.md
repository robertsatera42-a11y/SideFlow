# SideFlow Mobile Sync

SideFlow sync is local-first and no-cloud. The Windows app hosts a private HTTPS endpoint on the same LAN while the desktop app is running. The Android app stores its own SQLite database and exchanges whole task/project records with the desktop endpoint.

## Desktop

1. Build and run the desktop app.
2. Open settings from the tray menu.
3. Enable same-network sync.
4. Click **Create pairing code**.
5. Copy the pairing payload into the Android app.

The desktop endpoint exposes:

- `GET /sync/info`
- `POST /pair/complete`
- `POST /sync/exchange`

Pairing creates a per-device secret, and sync requests are rejected after a device is revoked in Settings.

## Android

The Android app lives in `src/Tasklist.Mobile`. It is a .NET MAUI Android app and is intentionally not added to the root solution until the MAUI Android workload is installed, so the desktop build remains usable on machines without mobile tooling.

Required tooling:

```powershell
dotnet workload install maui-android
```

Then build:

```powershell
dotnet build src\Tasklist.Mobile\Tasklist.Mobile.csproj
```

## Conflict Behavior

Sync uses latest-edit-wins at the whole task/project record level. Deletes are tombstones with `DeletedAt`, so a delete made while one device is offline still syncs later.
