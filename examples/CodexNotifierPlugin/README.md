# Codex Notifier Plugin Example

This folder is a scaffold for a future Codex integration package.

## Intended behavior

- Detect when a Codex coding run finishes
- Show a Tasklist notification
- Offer a quick action like `Create follow-up task`

## Package contents

- `manifest.json`: plugin metadata and permissions
- `CodexNotifier.exe`: future plugin process that connects to the host named pipe

## Suggested first behavior

When Codex finishes work, the plugin should:

1. call `showNotification`
2. call `registerQuickAction`
3. optionally call `createTask` with a follow-up item tied to the current project
