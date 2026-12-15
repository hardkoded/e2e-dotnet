// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace E2E.Bidi;

/// <summary>A DevTools <c>Runtime.RemoteObject</c>, as far as the console text reads it. The port's stand-in for upstream's <c>Protocol.Runtime.RemoteObject</c> from <c>devtools-protocol</c>.</summary>
internal sealed record RemoteObject
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("subtype")]
    public string? Subtype { get; init; }

    [JsonPropertyName("className")]
    public string? ClassName { get; init; }

    /// <summary>The value, absent when the object has none. A JSON <c>null</c> reads as <see cref="JsonValueKind.Null"/>.</summary>
    [JsonPropertyName("value")]
    public JsonElement? Value { get; init; }

    [JsonPropertyName("unserializableValue")]
    public string? UnserializableValue { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("objectId")]
    public string? ObjectId { get; init; }

    [JsonPropertyName("preview")]
    public ObjectPreview? Preview { get; init; }
}

/// <summary>A DevTools <c>Runtime.ObjectPreview</c>.</summary>
internal sealed record ObjectPreview
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("subtype")]
    public string? Subtype { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("overflow")]
    public bool Overflow { get; init; }

    [JsonPropertyName("properties")]
    public IReadOnlyList<PropertyPreview> Properties { get; init; } = [];
}

/// <summary>A DevTools <c>Runtime.PropertyPreview</c>.</summary>
internal sealed record PropertyPreview
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("subtype")]
    public string? Subtype { get; init; }

    [JsonPropertyName("value")]
    public string? Value { get; init; }
}

/// <summary>A DevTools <c>Runtime.CallFrame</c>.</summary>
internal sealed record CallFrame
{
    [JsonPropertyName("functionName")]
    public string FunctionName { get; init; } = "";

    [JsonPropertyName("scriptId")]
    public string ScriptId { get; init; } = "";

    [JsonPropertyName("url")]
    public string Url { get; init; } = "";

    [JsonPropertyName("lineNumber")]
    public int LineNumber { get; init; }

    [JsonPropertyName("columnNumber")]
    public int ColumnNumber { get; init; }
}

/// <summary>A DevTools <c>Runtime.StackTrace</c>.</summary>
internal sealed record StackTrace
{
    [JsonPropertyName("callFrames")]
    public IReadOnlyList<CallFrame> CallFrames { get; init; } = [];
}

/// <summary>A DevTools <c>Runtime.ExceptionDetails</c>.</summary>
internal sealed record ExceptionDetails
{
    [JsonPropertyName("exceptionId")]
    public int ExceptionId { get; init; }

    [JsonPropertyName("text")]
    public string Text { get; init; } = "";

    [JsonPropertyName("lineNumber")]
    public int LineNumber { get; init; }

    [JsonPropertyName("columnNumber")]
    public int ColumnNumber { get; init; }

    [JsonPropertyName("executionContextId")]
    public int? ExecutionContextId { get; init; }

    [JsonPropertyName("stackTrace")]
    public StackTrace? StackTrace { get; init; }

    [JsonPropertyName("exception")]
    public RemoteObject? Exception { get; init; }
}

/// <summary>A DevTools <c>Runtime.consoleAPICalled</c> event.</summary>
internal sealed record ConsoleApiCalledEvent
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("args")]
    public IReadOnlyList<RemoteObject> Args { get; init; } = [];

    [JsonPropertyName("executionContextId")]
    public int ExecutionContextId { get; init; }

    [JsonPropertyName("stackTrace")]
    public StackTrace? StackTrace { get; init; }
}

/// <summary>A DevTools <c>Runtime.exceptionThrown</c> event.</summary>
internal sealed record ExceptionThrownEvent
{
    [JsonPropertyName("exceptionDetails")]
    public ExceptionDetails ExceptionDetails { get; init; } = new();
}

/// <summary>A DevTools <c>Runtime.ExecutionContextDescription</c>: the id of an execution context, and the frame its <c>auxData</c> names.</summary>
internal sealed record ExecutionContextDescription
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("auxData")]
    public JsonElement? AuxData { get; init; }

    /// <summary>The frame the context belongs to, when <c>auxData.frameId</c> is a string.</summary>
    public string? FrameId =>
        AuxData is { ValueKind: JsonValueKind.Object } aux
        && aux.TryGetProperty("frameId", out var frame)
        && frame.ValueKind == JsonValueKind.String
            ? frame.GetString()
            : null;
}

/// <summary>A DevTools <c>Runtime.executionContextCreated</c> event.</summary>
internal sealed record ExecutionContextCreatedEvent
{
    [JsonPropertyName("context")]
    public ExecutionContextDescription Context { get; init; } = new();
}

/// <summary>A DevTools <c>Runtime.executionContextDestroyed</c> event.</summary>
internal sealed record ExecutionContextDestroyedEvent
{
    [JsonPropertyName("executionContextId")]
    public int ExecutionContextId { get; init; }
}

/// <summary>A DevTools <c>Runtime.executionContextsCleared</c> event, which has no parameters.</summary>
internal sealed record ExecutionContextsClearedEvent;

/// <summary>A DevTools <c>Target.TargetInfo</c>, as far as the worker reads it.</summary>
internal sealed record TargetInfo
{
    [JsonPropertyName("targetId")]
    public string TargetId { get; init; } = "";

    [JsonPropertyName("type")]
    public string Type { get; init; } = "";

    [JsonPropertyName("parentFrameId")]
    public string? ParentFrameId { get; init; }
}

/// <summary>A DevTools <c>Target.attachedToTarget</c> event.</summary>
internal sealed record AttachedToTargetEvent
{
    [JsonPropertyName("sessionId")]
    public string SessionId { get; init; } = "";

    [JsonPropertyName("targetInfo")]
    public TargetInfo TargetInfo { get; init; } = new();
}

/// <summary>A DevTools <c>Target.detachedFromTarget</c> event.</summary>
internal sealed record DetachedFromTargetEvent
{
    [JsonPropertyName("sessionId")]
    public string SessionId { get; init; } = "";
}

/// <summary>
/// A DevTools event as the chromium-bidi mapper sends it, as <c>goog:cdp.&lt;event&gt;</c>: the event's parameters, and the DevTools session it came from.
/// Upstream's <c>CdpEvent</c> in <c>protocol/connection.ts</c>.
/// </summary>
/// <typeparam name="T">The event's parameters.</typeparam>
internal sealed record CdpEvent<T>
{
    [JsonPropertyName("event")]
    public string Event { get; init; } = "";

    [JsonPropertyName("params")]
    public T? Params { get; init; }

    [JsonPropertyName("session")]
    public string? Session { get; init; }
}

/// <summary>
/// The DevTools events the engine follows on Chromium, which the chromium-bidi mapper sends as <c>goog:cdp.&lt;event&gt;</c>. .NET-only: upstream's
/// <c>BidiConnection.on</c> takes any such name, while the library's driver needs each event registered before it starts. <see cref="Attach"/> does
/// that, and each event is raised to the handlers added to it.
/// </summary>
internal sealed class CdpEvents
{
    private CdpEvents() { }

    /// <summary>A console call.</summary>
    public event Action<CdpEvent<ConsoleApiCalledEvent>>? ConsoleApiCalled;

    /// <summary>An error nothing caught.</summary>
    public event Action<CdpEvent<ExceptionThrownEvent>>? ExceptionThrown;

    /// <summary>An execution context was created.</summary>
    public event Action<CdpEvent<ExecutionContextCreatedEvent>>? ExecutionContextCreated;

    /// <summary>An execution context was destroyed.</summary>
    public event Action<CdpEvent<ExecutionContextDestroyedEvent>>? ExecutionContextDestroyed;

    /// <summary>Every execution context of a session was cleared.</summary>
    public event Action<CdpEvent<ExecutionContextsClearedEvent>>? ExecutionContextsCleared;

    /// <summary>A target was attached to a session.</summary>
    public event Action<CdpEvent<AttachedToTargetEvent>>? AttachedToTarget;

    /// <summary>A target was detached from a session.</summary>
    public event Action<CdpEvent<DetachedFromTargetEvent>>? DetachedFromTarget;

    /// <summary>Registers the DevTools events on a driver that has not started yet.</summary>
    public static CdpEvents Attach(BiDiDriver driver)
    {
        ArgumentNullException.ThrowIfNull(driver);
        var events = new CdpEvents();
        Register<ConsoleApiCalledEvent>(driver, "Runtime.consoleAPICalled", e => events.ConsoleApiCalled?.Invoke(e));
        Register<ExceptionThrownEvent>(driver, "Runtime.exceptionThrown", e => events.ExceptionThrown?.Invoke(e));
        Register<ExecutionContextCreatedEvent>(driver, "Runtime.executionContextCreated", e =>
            events.ExecutionContextCreated?.Invoke(e)
        );
        Register<ExecutionContextDestroyedEvent>(driver, "Runtime.executionContextDestroyed", e =>
            events.ExecutionContextDestroyed?.Invoke(e)
        );
        Register<ExecutionContextsClearedEvent>(driver, "Runtime.executionContextsCleared", e =>
            events.ExecutionContextsCleared?.Invoke(e)
        );
        Register<AttachedToTargetEvent>(driver, "Target.attachedToTarget", e => events.AttachedToTarget?.Invoke(e));
        Register<DetachedFromTargetEvent>(driver, "Target.detachedFromTarget", e =>
            events.DetachedFromTarget?.Invoke(e)
        );
        return events;
    }

    private static void Register<T>(BiDiDriver driver, string name, Action<CdpEvent<T>> raise) =>
        driver.RegisterEvent<CdpEvent<T>>($"goog:cdp.{name}", info =>
        {
            raise(info.EventData);
            return Task.CompletedTask;
        });
}
