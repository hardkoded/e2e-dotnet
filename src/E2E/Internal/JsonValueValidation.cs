// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Reflection;
using System.Runtime.ConstrainedExecution;
using System.Text.Json;

namespace E2E.Internal;

/// <summary>Upstream's <c>JsonValueRules</c> (<c>internal/json-value.ts</c>): what the JSON-safety walk refuses beyond the defaults.</summary>
public sealed record JsonValueRules
{
    /// <summary>
    /// Raised on a <see cref="Secret"/> value, with the label of the value. The default throws <c>POLICY_DENIED</c>.
    /// </summary>
    public Action<string>? OnSecret { get; init; }

    /// <summary>Maximum object or array nesting depth; unlimited when unset.</summary>
    public int? MaxDepth { get; init; }
}

/// <summary>
/// The one JSON-safety walker (upstream's <c>validateJsonValue</c> in <c>internal/json-value.ts</c>). Anything crossing a boundary that demands
/// plain JSON validates here, so cycle detection, plain-container checks, and secret rejection cannot drift between call sites. .NET-only
/// holder name: C# has no free functions.
/// </summary>
public static class JsonValueValidation
{
    private static readonly MethodInfo s_memberwiseClone = typeof(object).GetMethod(
        "MemberwiseClone",
        BindingFlags.Instance | BindingFlags.NonPublic
    )!;

    /// <summary>
    /// Validates that <paramref name="value"/> is JSON-safe, throwing a labeled error otherwise: a non-finite number, a cycle, a container
    /// that is not a plain dictionary or list, a value of any other type, or a <see cref="Secret"/>.
    /// </summary>
    public static void ValidateJsonValue(object? value, string label, JsonValueRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        if (value is null)
        {
            return;
        }

        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Visit(value, label, rules ?? new JsonValueRules(), ancestors, depth: 0);
    }

    /// <summary>
    /// Upstream's <c>snapshotJsonOptions</c>: validates an options object and returns a deep copy of it, which the caller's later changes do
    /// not reach. An engine reads its overrides by their C# type, so the copy keeps every object's type. A <see langword="null"/> member stays:
    /// it is what upstream's left-out <c>undefined</c> entry reads as.
    /// </summary>
    internal static object SnapshotJsonOptions(object value, string label)
    {
        ValidateOptionsValue(value, label, new HashSet<object>(ReferenceEqualityComparer.Instance));
        return Snapshot(value, new Dictionary<object, object>(ReferenceEqualityComparer.Instance))!;
    }

    private static void ValidateOptionsValue(object? value, string label, HashSet<object> ancestors)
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
            ValidateJsonValue(value, label);
            return;
        }

        // A framework value (a date, a URI, a token, a set) is no JSON object, as upstream refuses a class instance. Walking one can
        // also never end: every DateTime.Date is another DateTime.
        var type = value.GetType();
        if (value is Delegate || (IsFramework(type) && !type.IsPrimitive && !type.IsEnum))
        {
            throw new TestException("INVALID_ARGUMENT", $"{label} must be JSON-safe, found {type.Name}");
        }

        if (!ancestors.Add(value))
        {
            throw new TestException("INVALID_ARGUMENT", $"{label} contains a cycle");
        }

        try
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                ValidateOptionsValue(field.GetValue(value), label, ancestors);
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                ValidateOptionsValue(property.GetValue(value), label, ancestors);
            }
        }
        finally
        {
            ancestors.Remove(value);
        }
    }

    /// <summary>
    /// Copies <paramref name="value"/> and everything its fields and elements hold. <paramref name="copies"/> maps each object already copied
    /// to its copy, so what was one object stays one.
    /// </summary>
    private static object? Snapshot(object? value, Dictionary<object, object> copies)
    {
        switch (value)
        {
            // Immutable, or an identity that a copy would break.
            case null or string or Delegate or CriticalFinalizerObject:
                return value;
            case System.Text.Json.Nodes.JsonNode node:
                return node.DeepClone();
            case JsonElement element:
                return element.ValueKind == JsonValueKind.Undefined ? element : element.Clone();
        }

        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || IsComparer(type))
        {
            return value;
        }

        // What the framework holds behind a field (a token's source, a stream) is shared, never cloned; only its collections are options.
        if (
            value is not Array
            && IsFramework(type)
            && !type.Namespace!.StartsWith("System.Collections", StringComparison.Ordinal)
        )
        {
            return value;
        }

        if (copies.TryGetValue(value, out var made))
        {
            return made;
        }

        if (value is Array array)
        {
            var items = (Array)array.Clone();
            copies[value] = items;
            if (items.Rank == 1)
            {
                for (var index = items.GetLowerBound(0); index <= items.GetUpperBound(0); index++)
                {
                    items.SetValue(Snapshot(items.GetValue(index), copies), index);
                }
            }

            return items;
        }

        var copy = s_memberwiseClone.Invoke(value, null)!;
        copies[value] = copy;
        for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
        {
            foreach (
                var field in declaring.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
                )
            )
            {
                if (!field.FieldType.IsPrimitive && !field.FieldType.IsPointer)
                {
                    field.SetValue(copy, Snapshot(field.GetValue(value), copies));
                }
            }
        }

        return copy;
    }

    private static bool IsFramework(Type type) =>
        type.Namespace is { } space && (space == "System" || space.StartsWith("System.", StringComparison.Ordinal));

    /// <summary>A dictionary's or set's comparer is shared: it holds no options, and some are compared by identity.</summary>
    private static bool IsComparer(Type type) =>
        type.GetInterfaces()
            .Any(contract =>
                contract == typeof(IEqualityComparer)
                || contract == typeof(IComparer)
                || (
                    contract.IsGenericType
                    && (
                        contract.GetGenericTypeDefinition() == typeof(IEqualityComparer<>)
                        || contract.GetGenericTypeDefinition() == typeof(IComparer<>)
                    )
                )
            );

    // .NET-only: a parsed object with a lone surrogate in a property name cannot read its members, so its element is walked.
    private static IEnumerable<object?> MemberValues(System.Text.Json.Nodes.JsonObject json)
    {
        try
        {
            _ = json.Count;
        }
        catch (InvalidOperationException) when (LoneSurrogateJsonNodeConverter.BackingElement(json) is { } element)
        {
            return element.EnumerateObject().Select(property => (object?)property.Value);
        }

        return json.Select(pair => (object?)pair.Value);
    }

    private static void Visit(object item, string label, JsonValueRules rules, HashSet<object> ancestors, int depth)
    {
        if (rules.MaxDepth is { } maxDepth && depth > maxDepth)
        {
            throw new TestException("INVALID_ARGUMENT", label + " exceeds " + maxDepth + " levels of nesting");
        }

        switch (item)
        {
            case string or bool:
                return;
            case double number when !double.IsFinite(number):
            case float single when !float.IsFinite(single):
                throw new TestException("INVALID_ARGUMENT", label + " contains a non-finite number");
            case double or float or decimal or int or long or short or byte or sbyte or ushort or uint or ulong:
                return;
            case Secret:
                if (rules.OnSecret is { } onSecret)
                {
                    onSecret(label);
                }

                throw new ConfigurationException("POLICY_DENIED", label + " must not contain a Secret");
        }

        IEnumerable<object?>? entries = item switch
        {
            System.Text.Json.Nodes.JsonObject json => MemberValues(json),
            System.Text.Json.Nodes.JsonArray array => array.Select(node => (object?)node),
            IDictionary dictionary => dictionary.Values.Cast<object?>(),
            IList list => list.Cast<object?>(),
            System.Text.Json.Nodes.JsonNode => [],
            // What an evaluate returns: parsed JSON, which holds only JSON values, so it goes back as an argument.
            JsonElement { ValueKind: JsonValueKind.Object } element => element
                .EnumerateObject()
                .Select(property => (object?)property.Value),
            JsonElement { ValueKind: JsonValueKind.Array } element => element
                .EnumerateArray()
                .Select(entry => (object?)entry),
            JsonElement { ValueKind: not JsonValueKind.Undefined } => [],
            _ => null,
        };
        if (entries is null)
        {
            throw new TestException("INVALID_ARGUMENT", label + " must be JSON-safe, found " + item.GetType().Name);
        }

        if (
            item
            is System.Text.Json.Nodes.JsonNode
                and not System.Text.Json.Nodes.JsonObject
                and not System.Text.Json.Nodes.JsonArray
        )
        {
            return;
        }

        if (!ancestors.Add(item))
        {
            throw new TestException("INVALID_ARGUMENT", label + " contains a cycle");
        }

        foreach (var entry in entries)
        {
            if (entry is not null)
            {
                Visit(entry, label, rules, ancestors, depth + 1);
            }
        }

        ancestors.Remove(item);
    }
}
