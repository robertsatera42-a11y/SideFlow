using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Tasklist.App.Models;
using Tasklist.App.Plugins;

namespace Tasklist.App.Services;

public sealed class PluginHostService : IAsyncDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginCatalog _pluginCatalog;
    private readonly ITaskRepository _taskRepository;
    private readonly INotificationService _notificationService;
    private readonly IAppEventHub _eventHub;
    private readonly ConcurrentDictionary<string, PluginRuntime> _runtimes = new();

    public PluginHostService(
        IPluginCatalog pluginCatalog,
        ITaskRepository taskRepository,
        INotificationService notificationService,
        IAppEventHub eventHub)
    {
        _pluginCatalog = pluginCatalog;
        _taskRepository = taskRepository;
        _notificationService = notificationService;
        _eventHub = eventHub;

        _eventHub.QuickActionInvoked += async (_, action) => await HandleQuickActionAsync(action);
    }

    public async Task StartAsync()
    {
        var plugins = await _pluginCatalog.GetInstalledPluginsAsync();

        foreach (var plugin in plugins.Where(item => item.IsEnabled))
        {
            await StartPluginAsync(plugin);
        }
    }

    public Task StartInstalledPluginAsync(InstalledPlugin plugin)
    {
        return StartPluginAsync(plugin);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var runtime in _runtimes.Values)
        {
            await runtime.DisposeAsync();
        }

        _runtimes.Clear();
    }

    private async Task StartPluginAsync(InstalledPlugin plugin)
    {
        var manifestPath = Path.Combine(plugin.InstallPath, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            return;
        }

        var manifest = JsonSerializer.Deserialize<PluginManifest>(await File.ReadAllTextAsync(manifestPath), SerializerOptions);
        if (manifest is null)
        {
            return;
        }

        var pipeName = $"tasklist-{manifest.Id}-{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Message,
            PipeOptions.Asynchronous);

        var entrypoint = Path.Combine(plugin.InstallPath, manifest.Entrypoint);
        if (!File.Exists(entrypoint))
        {
            server.Dispose();
            return;
        }

        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = entrypoint,
                Arguments = $"--tasklist-pipe {pipeName}",
                WorkingDirectory = plugin.InstallPath,
                UseShellExecute = false
            },
            EnableRaisingEvents = true
        };

        process.Start();

        var runtime = new PluginRuntime(plugin, manifest, process, server, SendLifecycleEventAsync, DispatchRequestAsync);
        if (_runtimes.TryAdd(plugin.PluginId, runtime))
        {
            _ = runtime.RunAsync();
        }
        else
        {
            await runtime.DisposeAsync();
        }
    }

    private async Task<JsonRpcResponse> DispatchRequestAsync(InstalledPlugin plugin, JsonRpcRequest request)
    {
        try
        {
            return request.Method switch
            {
                "createTask" => await CreateTaskAsync(plugin, request),
                "updateTask" => await UpdateTaskAsync(plugin, request),
                "completeTask" => await DeleteTaskAsync(request),
                "deleteTask" => await DeleteTaskAsync(request),
                "showNotification" => await ShowNotificationAsync(plugin, request),
                "registerQuickAction" => await RegisterQuickActionAsync(plugin, request),
                "emitStatusEvent" => CreateSuccess(request.Id, new { accepted = true }),
                _ => CreateError(request.Id, -32601, $"Unsupported method '{request.Method}'.")
            };
        }
        catch (Exception exception)
        {
            return CreateError(request.Id, -32000, exception.Message);
        }
    }

    private async Task<JsonRpcResponse> CreateTaskAsync(InstalledPlugin plugin, JsonRpcRequest request)
    {
        EnsurePermission(plugin, "tasks.write");

        var title = request.Params.TryGetProperty("title", out var titleElement)
            ? titleElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(title))
        {
            return CreateError(request.Id, -32602, "title is required.");
        }

        var projects = await _taskRepository.GetProjectsAsync();
        var projectId = request.Params.TryGetProperty("projectId", out var projectIdElement)
            && Guid.TryParse(projectIdElement.GetString(), out var parsedProjectId)
                ? parsedProjectId
                : projects.First().Id;

        DateTimeOffset? dueAt = null;
        string? deadline = null;

        if (request.Params.TryGetProperty("deadline", out var deadlineElement))
        {
            deadline = deadlineElement.GetString();
        }
        else if (request.Params.TryGetProperty("dueAt", out var dueAtElement)
            && DateTimeOffset.TryParse(dueAtElement.GetString(), out var parsedDueAt))
        {
            dueAt = parsedDueAt;
        }

        var task = await _taskRepository.SaveTaskAsync(new GlobalTasklistItem
        {
            ProjectId = projectId,
            Title = title,
            Notes = request.Params.TryGetProperty("notes", out var notesElement) ? notesElement.GetString() ?? string.Empty : string.Empty,
            Priority = request.Params.TryGetProperty("priority", out var priorityElement)
                ? Enum.TryParse<TaskPriority>(priorityElement.GetString(), ignoreCase: true, out var priority)
                    ? priority
                    : TaskPriority.Medium
                : TaskPriority.Medium,
            DueAt = dueAt,
            Deadline = deadline,
            Status = TaskItemStatus.Active
        });

        return CreateSuccess(request.Id, new { taskId = task.Id });
    }

    private async Task<JsonRpcResponse> UpdateTaskAsync(InstalledPlugin plugin, JsonRpcRequest request)
    {
        EnsurePermission(plugin, "tasks.write");

        if (!request.Params.TryGetProperty("taskId", out var taskIdElement)
            || !Guid.TryParse(taskIdElement.GetString(), out var taskId))
        {
            return CreateError(request.Id, -32602, "taskId is required.");
        }

        var existing = await _taskRepository.GetTaskAsync(taskId);
        if (existing is null)
        {
            return CreateError(request.Id, -32602, "task not found.");
        }

        if (request.Params.TryGetProperty("title", out var titleElement))
        {
            existing.Title = titleElement.GetString() ?? existing.Title;
        }

        if (request.Params.TryGetProperty("notes", out var notesElement))
        {
            existing.Notes = notesElement.GetString() ?? string.Empty;
        }

        if (request.Params.TryGetProperty("priority", out var priorityElement)
            && Enum.TryParse<TaskPriority>(priorityElement.GetString(), ignoreCase: true, out var priority))
        {
            existing.Priority = priority;
        }

        if (request.Params.TryGetProperty("deadline", out var deadlineElement))
        {
            existing.Deadline = deadlineElement.GetString();
        }
        else if (request.Params.TryGetProperty("dueAt", out var dueAtElement))
        {
            existing.DueAt = DateTimeOffset.TryParse(dueAtElement.GetString(), out var dueAt) ? dueAt : null;
        }

        await _taskRepository.SaveTaskAsync(existing);
        return CreateSuccess(request.Id, new { updated = true });
    }

    private async Task<JsonRpcResponse> DeleteTaskAsync(JsonRpcRequest request)
    {
        if (!request.Params.TryGetProperty("taskId", out var taskIdElement)
            || !Guid.TryParse(taskIdElement.GetString(), out var taskId))
        {
            return CreateError(request.Id, -32602, "taskId is required.");
        }

        await _taskRepository.DeleteTaskAsync(taskId);
        return CreateSuccess(request.Id, new { deleted = true });
    }

    private Task<JsonRpcResponse> ShowNotificationAsync(InstalledPlugin plugin, JsonRpcRequest request)
    {
        EnsurePermission(plugin, "notifications.send");

        var title = request.Params.TryGetProperty("title", out var titleElement)
            ? titleElement.GetString()
            : plugin.Name;
        var message = request.Params.TryGetProperty("message", out var messageElement)
            ? messageElement.GetString()
            : $"{AppIdentity.Name} update";
        var payload = request.Params.TryGetProperty("payload", out var payloadElement)
            ? payloadElement.GetRawText()
            : null;

        _notificationService.ShowNotification(title ?? plugin.Name, message ?? string.Empty, payload);
        return Task.FromResult(CreateSuccess(request.Id, new { shown = true }));
    }

    private Task<JsonRpcResponse> RegisterQuickActionAsync(InstalledPlugin plugin, JsonRpcRequest request)
    {
        EnsurePermission(plugin, "actions.register");

        var actionId = request.Params.TryGetProperty("id", out var actionIdElement)
            ? actionIdElement.GetString()
            : null;
        var title = request.Params.TryGetProperty("title", out var titleElement)
            ? titleElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(actionId) || string.IsNullOrWhiteSpace(title))
        {
            return Task.FromResult(CreateError(request.Id, -32602, "id and title are required."));
        }

        var action = new QuickAction
        {
            Id = $"{plugin.PluginId}:{actionId}",
            PluginId = plugin.PluginId,
            Title = title,
            Payload = request.Params.TryGetProperty("payload", out var payloadElement) ? payloadElement.GetRawText() : null
        };

        _eventHub.PublishQuickActionRegistered(action);
        return Task.FromResult(CreateSuccess(request.Id, new { registered = true }));
    }

    private async Task HandleQuickActionAsync(QuickAction action)
    {
        if (!_runtimes.TryGetValue(action.PluginId, out var runtime))
        {
            return;
        }

        await runtime.SendEventAsync("quickActionInvoked", new
        {
            id = action.Id,
            title = action.Title,
            payload = action.Payload
        });
    }

    private Task SendLifecycleEventAsync(PluginRuntime runtime)
    {
        return runtime.SendEventAsync("app.started", new
        {
            hostVersion = "1.0.0",
            pluginId = runtime.Plugin.PluginId
        });
    }

    private static JsonRpcResponse CreateSuccess(string? id, object? result)
    {
        return new JsonRpcResponse
        {
            Id = id,
            Result = result
        };
    }

    private static JsonRpcResponse CreateError(string? id, int code, string message)
    {
        return new JsonRpcResponse
        {
            Id = id,
            Error = new JsonRpcError
            {
                Code = code,
                Message = message
            }
        };
    }

    private static void EnsurePermission(InstalledPlugin plugin, string requiredPermission)
    {
        var permissions = JsonSerializer.Deserialize<List<string>>(plugin.PermissionsJson, SerializerOptions) ?? new List<string>();
        if (!permissions.Contains(requiredPermission, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Plugin '{plugin.Name}' does not have '{requiredPermission}' permission.");
        }
    }

    private sealed class PluginRuntime : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly NamedPipeServerStream _server;
        private readonly Func<PluginRuntime, Task> _onConnected;
        private readonly Func<InstalledPlugin, JsonRpcRequest, Task<JsonRpcResponse>> _dispatch;
        private readonly SemaphoreSlim _writeLock = new(1, 1);

        private StreamReader? _reader;
        private StreamWriter? _writer;

        public PluginRuntime(
            InstalledPlugin plugin,
            PluginManifest manifest,
            Process process,
            NamedPipeServerStream server,
            Func<PluginRuntime, Task> onConnected,
            Func<InstalledPlugin, JsonRpcRequest, Task<JsonRpcResponse>> dispatch)
        {
            Plugin = plugin;
            Manifest = manifest;
            _process = process;
            _server = server;
            _onConnected = onConnected;
            _dispatch = dispatch;
        }

        public InstalledPlugin Plugin { get; }

        public PluginManifest Manifest { get; }

        public async Task RunAsync()
        {
            await _server.WaitForConnectionAsync();
            _reader = new StreamReader(_server, Encoding.UTF8);
            _writer = new StreamWriter(_server, Encoding.UTF8) { AutoFlush = true };

            await _onConnected(this);

            while (_server.IsConnected && _reader is not null)
            {
                var line = await _reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var request = JsonSerializer.Deserialize<JsonRpcRequest>(line, SerializerOptions);
                if (request is null)
                {
                    continue;
                }

                var response = await _dispatch(Plugin, request);
                if (!string.IsNullOrWhiteSpace(request.Id))
                {
                    await SendResponseAsync(response);
                }
            }
        }

        public async Task SendEventAsync(string method, object payload)
        {
            if (_writer is null)
            {
                return;
            }

            var message = new PluginEventMessage
            {
                Method = method,
                Params = payload
            };

            await _writeLock.WaitAsync();
            try
            {
                await _writer.WriteLineAsync(JsonSerializer.Serialize(message, SerializerOptions));
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_writer is not null)
            {
                await SendEventAsync("app.shuttingDown", new { pluginId = Plugin.PluginId });
            }

            _reader?.Dispose();
            _writer?.Dispose();
            _server.Dispose();
            _writeLock.Dispose();

            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }

            _process.Dispose();
        }

        private async Task SendResponseAsync(JsonRpcResponse response)
        {
            if (_writer is null)
            {
                return;
            }

            await _writeLock.WaitAsync();
            try
            {
                await _writer.WriteLineAsync(JsonSerializer.Serialize(response, SerializerOptions));
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }
}
