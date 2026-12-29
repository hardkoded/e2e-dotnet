// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.ConsoleText;

/// <summary>The <c>frame</c> and <c>thrown</c> helpers at the top of upstream's <c>packages/dom/tests/unit/console-text.test.ts</c>.</summary>
internal static class ConsoleTextFrames
{
    /// <summary>One frame of a stack, its line and column counted from 0 as the protocol counts them. Upstream's <c>frame</c>.</summary>
    public static JsonObject Frame(int lineNumber, int columnNumber, string functionName = "load") =>
        new()
        {
            ["functionName"] = functionName,
            ["scriptId"] = "1",
            ["url"] = "file:///app/index.js",
            ["lineNumber"] = lineNumber,
            ["columnNumber"] = columnNumber,
        };

    /// <summary>A stack of these frames, as the protocol's <c>Runtime.StackTrace</c>.</summary>
    public static JsonObject Stack(params JsonObject[] frames) => new() { ["callFrames"] = new JsonArray(frames) };

    /// <summary>An exception's details as <c>Runtime.exceptionThrown</c> reports them. Upstream's <c>thrown</c>.</summary>
    public static JsonElement Thrown(
        string text = "Uncaught",
        JsonObject? exception = null,
        JsonObject? stackTrace = null,
        bool withUrl = false
    )
    {
        var details = new JsonObject
        {
            ["exceptionId"] = 1,
            ["text"] = text,
            ["lineNumber"] = withUrl ? 2 : 0,
            ["columnNumber"] = 0,
        };
        if (exception is not null)
        {
            details["exception"] = exception;
        }

        if (stackTrace is not null)
        {
            details["stackTrace"] = stackTrace;
        }

        if (withUrl)
        {
            details["url"] = "file:///app/index.js";
        }

        return JsonSerializer.SerializeToElement(details);
    }

    /// <summary>An <c>error</c> exception object with the given class name, description and preview properties.</summary>
    public static JsonObject Error(string className, string description, params (string Name, string Value)[] preview)
    {
        var error = new JsonObject
        {
            ["type"] = "object",
            ["subtype"] = "error",
            ["className"] = className,
            ["description"] = description,
        };
        if (preview.Length > 0)
        {
            error["preview"] = new JsonObject
            {
                ["type"] = "object",
                ["subtype"] = "error",
                ["overflow"] = false,
                ["properties"] = new JsonArray([
                    .. preview.Select(property =>
                        (JsonNode)
                            new JsonObject
                            {
                                ["name"] = property.Name,
                                ["type"] = "string",
                                ["value"] = property.Value,
                            }
                    ),
                ]),
            };
        }

        return error;
    }
}
