// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E.Reports;

/// <summary>Options of the built-in <c>ctrf</c> reporter (upstream's <c>CtrfReporterOptions</c>).</summary>
public sealed record CtrfReporterOptions
{
    /// <summary>Where the JSON goes, from the project root; <c>ctrf.json</c> in the output directory by default.</summary>
    public string? OutputFile { get; init; }
}

/// <summary>
/// The built-in <c>ctrf</c> reporter: the report in the Common Test Report Format in <c>ctrf.json</c> beside <c>report.json</c>, for any CTRF
/// consumer. Writes nothing when the report itself was not written. Upstream's <c>ctrf()</c> (<c>report/ctrf.ts</c>); list it in <c>reporters</c> as
/// <c>ctrf</c> (upstream's built-in id) or by its type name, with <c>{ "outputFile": "..." }</c> as its options.
/// </summary>
public sealed class CtrfReporter : Reporter, IConfigurableReporter
{
    private CtrfReporterOptions _options;

    /// <summary>The reporter with the default options.</summary>
    public CtrfReporter()
        : this(new CtrfReporterOptions()) { }

    /// <summary>The reporter with <paramref name="options"/>.</summary>
    public CtrfReporter(CtrfReporterOptions options) => _options = options;

    /// <inheritdoc />
    public override string Name => "ctrf";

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
                        _options.OutputFile ?? Path.Combine(run.OutputDir, "ctrf.json"),
                        CtrfReport.RenderCtrfReport(
                            run.Report,
                            new CtrfReportOptions
                            {
                                ArtifactsDir = JunitReport.AttachmentBase(run),
                                Redact = run.Redact,
                            }
                        ),
                        "CTRF"
                    ),
                ]
        );

    /// <inheritdoc />
    public void Configure(JsonElement options)
    {
        if (options.ValueKind != JsonValueKind.Object)
        {
            throw new ConfigurationException("INVALID_CONFIG", "the options of the ctrf reporter must be an object");
        }

        string? outputFile = null;
        foreach (var property in options.EnumerateObject())
        {
            if (property.Name != "outputFile")
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"the ctrf reporter has no option \"{property.Name}\"; it takes outputFile"
                );
            }

            if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { Length: > 0 })
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "the outputFile option of the ctrf reporter must be a non-empty string"
                );
            }

            outputFile = property.Value.GetString();
        }

        _options = new CtrfReporterOptions { OutputFile = outputFile };
    }
}
