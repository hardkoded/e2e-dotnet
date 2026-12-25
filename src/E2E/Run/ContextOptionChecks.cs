// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The checks on what <c>context.create()</c> is given before a context reserves its name or opens an engine handle:
/// its name (upstream's <c>checkContextName</c>) and its cancellation (upstream's <c>checkSignal</c>), from
/// <c>run/context-options.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class ContextOptionChecks
{
    /// <summary>1 through 64 characters of the filename alphabet, and never only dots: the name is a video's file name.</summary>
    private static readonly Regex ContextNamePattern = new(
        @"^(?!\.+\z)[A-Za-z0-9_.-]{1,64}\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// The names a context may not take, each with why: a context's files are named after it beside the test's own, on a
    /// disk that may not tell case apart. A later part of a video needs none: it is <c>&lt;key&gt;~part&lt;n&gt;</c>, and <c>~</c> is in no name.
    /// </summary>
    private static readonly (Regex Pattern, string Why)[] TakenNames =
    [
        (
            new Regex(
                "^" + Regex.Escape(Context.DefaultName) + @"\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1)
            ),
            "that is the test's own"
        ),
        (
            new Regex(@"^video\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
            "the test's own video is called that"
        ),
    ];

    /// <summary>
    /// Refuses a name <c>context.create()</c> cannot give a context: one outside the filename alphabet, or one the report already uses. Returns the name it
    /// checked (upstream's <c>checkContextName</c>, whose assertion narrows the <c>unknown</c> it is handed to a string).
    /// </summary>
    public static string CheckContextName(string? name, string api = "context.create()")
    {
        if (name is null || !SafeMatch(ContextNamePattern, name))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} needs a name of 1 through 64 ASCII letters, numbers, \"_\", \"-\", or \".\", got {JsonSerializer.Serialize(name)}: it names the context's steps, video, and recordings"
            );
        }

        foreach (var (pattern, why) in TakenNames)
        {
            if (SafeMatch(pattern, name))
            {
                throw new TestException("INVALID_ARGUMENT", $"{api} cannot name a context \"{name}\": {why}");
            }
        }

        return name;
    }

    /// <summary>
    /// Validates cancellation before a context reserves its name or starts an engine (upstream's <c>checkSignal</c>). Upstream's signal is an
    /// <c>unknown</c> beside <c>undefined</c>; here it is an <see cref="object"/> beside null, and a <see cref="CancellationToken"/> stands for the
    /// <c>AbortSignal</c>, so a <see cref="ContextOptions.Signal"/> handed over typed always passes: the refusal stands for a signal handed over untyped.
    /// </summary>
    public static void CheckSignal(string api, object? signal)
    {
        if (signal is not null and not CancellationToken)
        {
            throw new TestException("INVALID_ARGUMENT", $"{api} signal must be an AbortSignal");
        }
    }

    /// <summary>
    /// Accepts only storage Blobs at the public API boundary (upstream's <c>checkStorage</c>). A <see cref="ContextOptions.Storage"/>
    /// handed over typed always passes, as <see cref="CheckSignal"/> does; the refusal stands for a storage handed over untyped.
    /// </summary>
    public static Blob? CheckStorage(string api, object? storage)
    {
        if (storage is null)
        {
            return null;
        }

        return storage is Blob blob
            ? blob
            : throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} storage must be the Blob context.storage.get() returned"
            );
    }

    /// <summary>
    /// Reads the storage and signal of <paramref name="options"/> before a context reserves a name or opens an engine handle
    /// (upstream's <c>contextState</c>): both checked, and a signal already cancelled refused with <c>CANCELLED</c>.
    /// </summary>
    /// <param name="api">The call opening the context, as its refusals name it.</param>
    /// <param name="options">What <c>context.create()</c> was given.</param>
    public static (Blob? Storage, CancellationToken? Signal) ContextState(string api, ContextOptions? options)
    {
        if (options is null)
        {
            return (null, null);
        }

        var storage = CheckStorage(api, options.Storage);
        CheckSignal(api, options.Signal);
        if (options.Signal is { IsCancellationRequested: true })
        {
            throw new InfrastructureException("CANCELLED", $"{api} was cancelled before it started");
        }

        return (storage, options.Signal);
    }

    /// <summary>
    /// Checks the engine-specific settings a client asks for, as upstream's <c>checkOverrides</c> does: they must be an object (not a
    /// primitive, string, enumeration, or array) and JSON-safe, and must not contain a <see cref="Secret"/>. A typed C# options record is an
    /// object too, so its public properties are walked.
    /// </summary>
    /// <param name="api">The call the settings belong to, as its refusals name it.</param>
    /// <param name="value">The settings given, or null for the engine defaults.</param>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: not an object, or not JSON-safe.</exception>
    /// <exception cref="ConfigurationException"><c>POLICY_DENIED</c>: contains a <see cref="Secret"/>.</exception>
    public static object? CheckOverrides(string api, object? value)
    {
        if (value is null)
        {
            return null;
        }

        var label = $"{api} overrides";
        if (
            value
            is string
                or bool
                or Array
                or System.Text.Json.Nodes.JsonArray
                or System.Text.Json.Nodes.JsonValue
                or JsonElement { ValueKind: not JsonValueKind.Object }
        )
        {
            throw new TestException("INVALID_ARGUMENT", $"{label} must be an object");
        }

        if (
            value.GetType().IsPrimitive
            || value is decimal or Enum
            || (
                value
                is System.Collections.IEnumerable
                    and not System.Collections.IDictionary
                    and not System.Text.Json.Nodes.JsonObject
            )
        )
        {
            throw new TestException("INVALID_ARGUMENT", $"{label} must be an object");
        }

        ValidateOverridesValue(value, label, new HashSet<object>(ReferenceEqualityComparer.Instance));
        return value;
    }

    private static void ValidateOverridesValue(object? value, string label, HashSet<object> ancestors)
    {
        if (value is null)
        {
            return;
        }

        if (value is Secret)
        {
            throw new ConfigurationException("POLICY_DENIED", $"{label} must not contain a Secret");
        }

        switch (value)
        {
            case string or bool:
                return;
            case double number when !double.IsFinite(number):
            case float single when !float.IsFinite(single):
                throw new TestException("INVALID_ARGUMENT", $"{label} contains a non-finite number");
            case double or float or decimal or int or long or short or byte or sbyte or ushort or uint or ulong:
                return;
        }

        if (
            value
            is System.Text.Json.Nodes.JsonObject
                or System.Text.Json.Nodes.JsonArray
                or System.Text.Json.Nodes.JsonNode
                or System.Collections.IDictionary
                or System.Collections.IList
                or JsonElement
        )
        {
            JsonValueValidation.ValidateJsonValue(value, label);
            return;
        }

        if (!ancestors.Add(value))
        {
            throw new TestException("INVALID_ARGUMENT", $"{label} contains a cycle");
        }

        try
        {
            foreach (
                var property in value
                    .GetType()
                    .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            )
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                ValidateOverridesValue(property.GetValue(value), label, ancestors);
            }
        }
        finally
        {
            ancestors.Remove(value);
        }
    }

    private static bool SafeMatch(Regex pattern, string text)
    {
        try
        {
            return pattern.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
