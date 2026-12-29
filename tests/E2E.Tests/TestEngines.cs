// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// .NET-only test helper: a fake v2 engine around the handle a test declares, so a fake that drives only a surface writes just its
/// <see cref="EngineSessionHandle"/> members, as upstream's inline <c>defineEngine</c> fakes do.
/// </summary>
internal static class TestEngines
{
    /// <summary>
    /// An engine whose every open answers with what <paramref name="open"/> returns. A handle with no <c>Dispose</c> of its own gets one that
    /// releases nothing, which the contract requires and a fake has no use for.
    /// </summary>
    public static Engine<object> Of(
        string name,
        Func<EngineSessionHandle> open,
        string platform = "fake",
        string version = "1",
        Func<EngineAppDeclaration, string, string>? appIdentity = null,
        Action<EngineAppDeclaration, EngineValidateOptions>? validate = null
    ) => Of(name, _ => open(), platform, version, appIdentity, validate);

    /// <summary>
    /// <see cref="Of(string, Func{EngineSessionHandle}, string, string, Func{EngineAppDeclaration, string, string}?, Action{EngineAppDeclaration, EngineValidateOptions}?)"/> for a
    /// fake that reads the options the handle opened with, such as the events it reports.
    /// </summary>
    public static Engine<object> Of(
        string name,
        Func<EngineOpenOptions, EngineSessionHandle> open,
        string platform = "fake",
        string version = "1",
        Func<EngineAppDeclaration, string, string>? appIdentity = null,
        Action<EngineAppDeclaration, EngineValidateOptions>? validate = null
    ) =>
        new()
        {
            Name = name,
            Version = version,
            Platform = platform,
            AppIdentity = appIdentity ?? ((_, _) => "test-app"),
            Validate = validate,
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = options =>
                        {
                            var handle = open(options);
                            return Task.FromResult(
                                handle with
                                {
                                    Dispose = handle.Dispose ?? (_ => Task.CompletedTask),
                                }
                            );
                        },
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };
}
