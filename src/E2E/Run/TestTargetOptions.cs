// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace E2E;

/// <summary>The <c>platforms</c> and <c>targets</c> of a test once resolved, or why they are refused at collection.</summary>
/// <param name="Platforms">The platforms the test declares; null runs it on any.</param>
/// <param name="Targets">The target names the test declares; null runs it on every target.</param>
/// <param name="Sessions">The saved sessions the test starts more contexts from (<see cref="E2ESessionsAttribute"/>): the innermost list, or none.</param>
/// <param name="Error">Why the attributes are refused (a <c>COLLECTION_ERROR</c>); null when they are fine.</param>
internal sealed record TestTargetOptions(
    IReadOnlyList<string>? Platforms = null,
    IReadOnlyList<string>? Targets = null,
    string? Error = null,
    IReadOnlyList<string>? Sessions = null
)
{
    /// <summary>The test's <c>failOnAppError</c> option (upstream's <c>failOnAppError</c>): the innermost layer that sets it, or null to leave it to the target.</summary>
    public bool? FailOnAppError { get; init; }

    /// <summary>The closest <see cref="FailOnAppErrorAttribute"/> on the test or a class around it, or null when none sets it.</summary>
    public static bool? FailOnAppErrorOf(Type type, MethodBase? method)
    {
        ArgumentNullException.ThrowIfNull(type);
        bool? value = null;
        foreach (var layer in TestAgentOptions.Layers(type, method))
        {
            if (layer.GetCustomAttribute<FailOnAppErrorAttribute>(false) is { } option)
            {
                value = option.Value;
            }
        }

        return value;
    }

    /// <summary>
    /// Resolves <see cref="PlatformsAttribute"/> and <see cref="TargetsAttribute"/> from the method, its class, and the classes around it, the closest
    /// winning (upstream's <c>resolveOptions</c> merge), and checks them as upstream's registry does (<c>validateTargetsOption</c>, and the serial rule of
    /// <c>validateTestOptions</c> and <c>validateDescribeOptions</c>).
    /// </summary>
    public static TestTargetOptions Of(Type type, MethodBase? method, Func<Type, bool> isSerial)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(isSerial);
        IReadOnlyList<string>? platforms = null;
        IReadOnlyList<string>? targets = null;
        IReadOnlyList<string> sessions = [];
        bool? failOnAppError = null;
        var insideSerial = false;
        foreach (var layer in TestAgentOptions.Layers(type, method))
        {
            var isTest = layer is MethodBase;
            var label = isTest ? "test options" : "describe options";
            var layerPlatforms = layer.GetCustomAttribute<PlatformsAttribute>(false)?.Names;
            var layerTargets = layer.GetCustomAttribute<TargetsAttribute>(false)?.Names;
            if (layer.GetCustomAttribute<FailOnAppErrorAttribute>(false) is { } layerAppError)
            {
                // A member of a serial group keeps its own, as upstream's failOnAppError does.
                failOnAppError = layerAppError.Value;
            }
            if (layerTargets is not null)
            {
                if (layerTargets.Count == 0)
                {
                    return new(
                        Error: label
                            + ": targets must be a non-empty list of target names, e.g. [Targets(\"chromium\")]"
                    );
                }

                if (layerTargets.Any(string.IsNullOrEmpty))
                {
                    return new(Error: label + ": every entry of targets must be the name of a configured target");
                }

                if (layerTargets.Distinct(StringComparer.Ordinal).Count() != layerTargets.Count)
                {
                    return new(Error: label + ": targets lists each name once");
                }

                targets = layerTargets;
            }

            if (layerPlatforms is not null)
            {
                if (layerPlatforms.Count == 0 || layerPlatforms.Any(string.IsNullOrEmpty))
                {
                    return new(
                        Error: label
                            + ": platforms must be a non-empty list of platform names, e.g. [Platforms(\"web\")]"
                    );
                }

                platforms = layerPlatforms;
            }

            if (layer.GetCustomAttribute<E2ESessionsAttribute>(false) is { } layerSessions)
            {
                if (SessionAttributes.InvalidSessions(layerSessions.Names, label) is { } invalid)
                {
                    return new(Error: invalid);
                }

                // A setup test takes only its own method's list; a serial group's unit owns its members' (a setup that fails skips the group as one unit).
                if (insideSerial)
                {
                    return new(
                        Error: isTest
                            ? "test option \"sessions\" cannot be overridden inside a serial group; it belongs to the unit"
                            : "describe option \"sessions\" cannot be set inside a serial group, which runs as one unit; set it on the serial group or a group around it"
                    );
                }

                sessions = layerSessions.Names;
            }

            if (insideSerial)
            {
                if (layerTargets is not null || layerPlatforms is not null)
                {
                    var key = layerTargets is not null ? "targets" : "platforms";
                    return new(
                        Error: isTest
                            ? $"test option \"{key}\" cannot be overridden inside a serial group; it belongs to the unit"
                            : $"describe option \"{key}\" cannot be set inside a serial group, which runs as one unit; set it on the serial group or a group around it"
                    );
                }
            }

            if (layer is Type layerType && isSerial(layerType))
            {
                insideSerial = true;
            }
        }

        // A setup test starts clean unless its own method lists sessions: a class's list is for the tests that use what setup saved.
        if (
            method is not null
            && method.GetCustomAttribute<E2ESessionsAttribute>(false) is null
            && method.GetCustomAttributes(true).OfType<ISessionSetup>().Any()
        )
        {
            sessions = [];
        }

        return new(platforms, targets, Sessions: sessions) { FailOnAppError = failOnAppError };
    }
}
