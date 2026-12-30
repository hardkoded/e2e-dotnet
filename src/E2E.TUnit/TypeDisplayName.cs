// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.TUnit;

/// <summary>
/// The display name of a type, as NUnit writes it: a generic type's full name lists each argument
/// with its assembly, so a new assembly version would change the name; the display name writes
/// each argument by simple name, so the name only depends on the type arguments.
/// </summary>
internal static class TypeDisplayName
{
    /// <summary>
    /// Returns <paramref name="type"/>'s display name: its full name, or its full name with each
    /// generic argument written without its namespace.
    /// </summary>
    internal static string GetDisplayName(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return DisplayName(type, includeNamespace: true);
    }

    // A non-generic type is written by its full name when a namespace is wanted, by its last name
    // segment otherwise; a generic type is written as its name with each argument in angle
    // brackets, each argument written the same way.
    private static string DisplayName(Type type, bool includeNamespace)
    {
        if (!type.IsGenericType)
        {
            var typeFullName = type.FullName;
            if (typeFullName is null)
            {
                return type.Name;
            }

            return includeNamespace ? typeFullName : LastNameSegment(typeFullName);
        }

        // A generic type's full name lists every argument with its assembly: cut it at the
        // first '[', which leaves the name with its arity marker.
        var genericFullName = type.FullName ?? type.Name;
        var open = genericFullName;
        var bracket = open.IndexOf('[');
        if (bracket >= 0)
        {
            open = open[..bracket];
        }

        var tick = open.LastIndexOf('`');
        if (tick < 0)
        {
            return open;
        }

        var name = open[..tick];
        if (!includeNamespace)
        {
            var dot = name.LastIndexOf('.');
            if (dot >= 0)
            {
                name = name[(dot + 1)..];
            }
        }

        var arguments = type.GetGenericArguments();
        var builder = new StringBuilder();
        builder.Append(name);
        builder.Append('<');
        for (var index = 0; index < arguments.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(DisplayName(arguments[index], includeNamespace: false));
        }

        builder.Append('>');
        return builder.ToString();
    }

    // The last segment of a full name: the name without its namespace.
    private static string LastNameSegment(string fullName)
    {
        var dot = fullName.LastIndexOf('.');
        return dot >= 0 ? fullName[(dot + 1)..] : fullName;
    }
}
