// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E;

/// <summary>
/// .NET-only: the public form of the port's internal step records. The recorder keeps its own records (<see cref="StepProgress"/>,
/// <see cref="StepRecord"/>), and a hosted session hands out the report's types, read from the JSON <see cref="ReportWire"/> writes, as
/// <see cref="ReportSerializer"/> does for <see cref="Reports.Report"/>.
/// </summary>
internal static class StepProgressWire
{
    /// <summary>The public shape of a source line.</summary>
    public static Reports.ReportSource? SourceOf(E2E.Internal.SourceLocation? source) =>
        source is null
            ? null
            : new Reports.ReportSource
            {
                File = source.File,
                Line = source.Line,
                Column = source.Column,
            };

    public static Reports.StepProgress Public(StepProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return new Reports.StepProgress
        {
            Phase = Enum.Parse<Reports.StepProgressPhase>(progress.Phase.ToString()),
            Identity = progress.Identity is { } id
                ? new Reports.StepProgressIdentity(
                    id.AttemptId,
                    id.AttemptIndex,
                    id.StepId,
                    id.StepIndex,
                    id.Actor,
                    id.ParentStepId
                )
                : null,
            Api = progress.Api,
            Kind = progress.Kind is { } kind ? Enum.Parse<Reports.StepKind>(kind.ToString()) : null,
            Label = progress.Label,
            Status = progress.Status is { } status ? Enum.Parse<Reports.StepStatus>(status.ToString()) : null,
            DurationMs = progress.DurationMs,
            ModelCalls = progress.ModelCalls,
            Cache = progress.Cache is { } cache
                ? new Reports.StepProgressCache(
                    Enum.Parse<Reports.CacheMode>(Pascal(cache.Mode)),
                    cache.Reason is { } reason ? Enum.Parse<Reports.CacheMissReason>(Pascal(reason)) : null
                )
                : null,
            Error = progress.Error is { } error
                ? Read<Reports.ReportError>(ReportWire.Error(ReportError.Of(error)))
                : null,
            Explanation = progress.Explanation,
            Source = SourceOf(progress.Source),
            Event = progress.Event is { } stepEvent ? Read<Reports.StepEvent>(ReportWire.Event(stepEvent)) : null,
            Activity = progress.Activity is { } activity ? Enum.Parse<Reports.StepActivity>(activity.ToString()) : null,
            Active = progress.Active,
        };
    }

    /// <summary>The step as the report tells it.</summary>
    public static Reports.ReportStep Public(StepRecord step) => Read<Reports.ReportStep>(ReportWire.Step(step));

    // "agent-concluded" -> "AgentConcluded": the schema spells an enum value in kebab case.
    private static string Pascal(string kebab) =>
        string.Concat(
            kebab.Split('-').Select(part => string.Concat(char.ToUpperInvariant(part[0]).ToString(), part.AsSpan(1)))
        );

    private static T Read<T>(JsonObject node) =>
        node.Deserialize<T>(ReportSerializer.Options)
        ?? throw new InvalidOperationException("The report document is empty.");
}
