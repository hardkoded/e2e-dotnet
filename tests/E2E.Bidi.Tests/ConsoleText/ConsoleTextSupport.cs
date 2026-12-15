// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Bidi.Tests.ConsoleText;

/// <summary>
/// The shared helpers of upstream's <c>console-text.test.ts</c>. The arguments have the shape Chromium sent for each call through the mapper's
/// <c>goog:cdp.Runtime.consoleAPICalled</c>, captured from a real run. Each expected string is the text a <c>web()</c> target logged for the same call.
/// </summary>
internal static class ConsoleTextSupport
{
    /// <summary>A string argument. Upstream's <c>text</c>.</summary>
    public static RemoteObject Text(string value) =>
        new() { Type = "string", Value = JsonSerializer.SerializeToElement(value) };

    /// <summary>A plain object argument whose preview lists <paramref name="properties"/>. Upstream's <c>object</c>.</summary>
    public static RemoteObject Object(IReadOnlyList<PropertyPreview> properties, bool overflow = false) =>
        new()
        {
            Type = "object",
            ClassName = "Object",
            Description = "Object",
            ObjectId = "1",
            Preview = new ObjectPreview
            {
                Type = "object",
                Description = "Object",
                Overflow = overflow,
                Properties = properties,
            },
        };

    /// <summary>A property of a preview.</summary>
    public static PropertyPreview Property(string name, string type, string? value, string? subtype = null) =>
        new()
        {
            Name = name,
            Type = type,
            Subtype = subtype,
            Value = value,
        };

    /// <summary>An array argument whose preview lists <paramref name="items"/> by index. A missing index is a hole. Upstream's <c>array</c>.</summary>
    public static RemoteObject Array(int length, IReadOnlyDictionary<int, string> items) =>
        new()
        {
            Type = "object",
            Subtype = "array",
            ClassName = "Array",
            Description = $"Array({length})",
            ObjectId = "1",
            Preview = new ObjectPreview
            {
                Type = "object",
                Subtype = "array",
                Description = $"Array({length})",
                Overflow = false,
                Properties = [.. items.Select(item => Property(item.Key.ToString(), "number", item.Value))],
            },
        };

    /// <summary>An uncaught error as V8 describes it. Upstream's <c>error</c>.</summary>
    public static RemoteObject Error { get; } =
        new()
        {
            Type = "object",
            Subtype = "error",
            ClassName = "Error",
            Description = "Error: page boom\n    at http://localhost:56251/:13:26",
            ObjectId = "1",
            Preview = new ObjectPreview
            {
                Type = "object",
                Subtype = "error",
                Description = "Error: page boom\n    at http://localhost:56251/:13:26",
                Overflow = false,
                Properties =
                [
                    Property("stack", "string", "Error: page boom\n    at http://localhost:56251/:13:26"),
                    Property("message", "string", "page boom"),
                ],
            },
        };

    /// <summary>An <c>Error</c> thrown with <paramref name="message"/>, as V8 describes it: its name and message, then its stack. Upstream's <c>thrown</c>.</summary>
    public static RemoteObject Thrown(string message) =>
        new()
        {
            Type = "object",
            Subtype = "error",
            ClassName = "Error",
            Description =
                $"Error: {message}\n    at http://localhost:63939/:1:20\n    at run (http://localhost:63939/:2:3)",
            ObjectId = "1",
            Preview = new ObjectPreview
            {
                Type = "object",
                Subtype = "error",
                Description = "Error",
                Overflow = false,
                Properties = [Property("message", "string", message)],
            },
        };

    /// <summary>An error whose preview holds <paramref name="name"/> as its own <c>name</c>.</summary>
    public static RemoteObject Named(RemoteObject error, string description, string name) =>
        error with
        {
            Description = description,
            Preview = new ObjectPreview
            {
                Type = "object",
                Subtype = "error",
                Overflow = false,
                Properties = [Property("name", "string", name)],
            },
        };

    /// <summary>A console call with <paramref name="args"/>, logged from <paramref name="url"/> when one is given, as <c>goog:cdp.Runtime.consoleAPICalled</c> sends it. Upstream's <c>call</c>.</summary>
    public static ConsoleApiCalledEvent Call(IReadOnlyList<RemoteObject> args, string? url = null) =>
        new()
        {
            Type = "log",
            Args = args,
            ExecutionContextId = 2,
            StackTrace = url is null
                ? null
                : new StackTrace
                {
                    CallFrames =
                    [
                        new CallFrame
                        {
                            FunctionName = "",
                            ScriptId = "1",
                            Url = url,
                            LineNumber = 12,
                            ColumnNumber = 25,
                        },
                    ],
                },
        };

    /// <summary>An uncaught error's details, as <c>goog:cdp.Runtime.exceptionThrown</c> sends them. Upstream's <c>uncaught</c>.</summary>
    public static ExceptionDetails Uncaught(RemoteObject? exception, string message = "Uncaught") =>
        new()
        {
            ExceptionId = 1,
            Text = message,
            LineNumber = 12,
            ColumnNumber = 25,
            ExecutionContextId = 2,
            Exception = exception,
        };
}
