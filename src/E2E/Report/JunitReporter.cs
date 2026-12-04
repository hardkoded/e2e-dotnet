// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E.Reports;

/// <summary>Options of the built-in <c>junit</c> reporter (upstream's <c>JunitReporterOptions</c>).</summary>
public sealed record JunitReporterOptions
{
    /// <summary>Where the XML goes, from the project root; <c>junit.xml</c> in the output directory by default.</summary>
    public string? OutputFile { get; init; }
}

/// <summary>
/// The built-in <c>junit</c> reporter: the report as JUnit XML in <c>junit.xml</c> beside <c>report.json</c>, for CI test summaries. Writes nothing when the report itself was not written. Upstream's <c>junit()</c> (<c>report/junit.ts</c>); list it in <c>reporters</c> as
/// <c>junit</c> (upstream's built-in id) or by its type name, with <c>{ "outputFile": "..." }</c> as its options.
/// </summary>
public sealed class JunitReporter : Reporter, IConfigurableReporter
{
    private JunitReporterOptions _options;

    /// <summary>The reporter with the default options.</summary>
    public JunitReporter()
        : this(new JunitReporterOptions()) { }

    /// <summary>The reporter with <paramref name="options"/>.</summary>
    public JunitReporter(JunitReporterOptions options) => _options = options;

    /// <inheritdoc />
    public override string Name => "junit";

    /// <inheritdoc />
    public override Task<IReadOnlyList<ReportFileRequest>> ReportFilesAsync(
        FinishedRun run,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<IReadOnlyList<ReportFileRequest>>(
            string.IsNullOrEmpty(run.ReportPath)
                ? []
                :
                [
                    new ReportFileRequest(
                        _options.OutputFile ?? Path.Combine(run.OutputDir, "junit.xml"),
                        JunitReport.RenderJunitReport(
                            run.Report,
                            new JunitReportOptions { ArtifactsDir = JunitReport.AttachmentBase(run) }
                        ),
                        "JUnit"
                    ),
                ]
        );

    /// <inheritdoc />
    public void Configure(JsonElement options)
    {
        if (options.ValueKind != JsonValueKind.Object)
        {
            throw new ConfigurationException("INVALID_CONFIG", "the options of the junit reporter must be an object");
        }

        string? outputFile = null;
        foreach (var property in options.EnumerateObject())
        {
            if (property.Name != "outputFile")
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"the junit reporter has no option \"{property.Name}\"; it takes outputFile"
                );
            }

            if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { Length: > 0 })
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "the outputFile option of the junit reporter must be a non-empty string"
                );
            }

            outputFile = property.Value.GetString();
        }

        _options = new JunitReporterOptions { OutputFile = outputFile };
    }
}
