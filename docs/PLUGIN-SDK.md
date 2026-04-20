# Plugin SDK v1

Plugins are curated packages installed manually by the host app. Each package is extracted into the local plugin directory and must contain a `manifest.json`.

## Manifest

```json
{
  "id": "codex-notifier",
  "name": "Codex Notifier",
  "version": "1.0.0",
  "targetApp": "codex",
  "permissions": [
    "tasks.write",
    "notifications.send",
    "actions.register"
  ],
  "entrypoint": "CodexNotifier.exe",
  "minHostVersion": "1.0.0"
}
```

## Supported permissions

- `tasks.read`
- `tasks.write`
- `notifications.send`
- `actions.register`

## Transport

- Host creates a named pipe for each plugin process.
- Host starts the plugin entrypoint with `--tasklist-pipe <pipe-name>`.
- Messages use JSON-RPC 2.0 style payloads over the pipe.

## Host methods exposed to plugins

- `createTask`
- `updateTask`
- `completeTask`
- `showNotification`
- `registerQuickAction`
- `emitStatusEvent`

## Host lifecycle events sent to plugins

- `app.started`
- `app.shuttingDown`
- `quickActionInvoked`

## Example request

```json
{
  "jsonrpc": "2.0",
  "id": "1",
  "method": "showNotification",
  "params": {
    "title": "Codex",
    "message": "Coding finished",
    "payload": {
      "kind": "codex.complete"
    }
  }
}
```

## Example quick action registration

```json
{
  "jsonrpc": "2.0",
  "id": "2",
  "method": "registerQuickAction",
  "params": {
    "id": "create-follow-up",
    "title": "Create follow-up task",
    "payload": {
      "source": "codex"
    }
  }
}
```
