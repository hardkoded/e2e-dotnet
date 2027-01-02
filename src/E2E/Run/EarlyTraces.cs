// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;

namespace E2E;

/// <summary>
/// The trace pages a run writes while it is still going (upstream's <c>earlyTraces</c> in <c>run/runner.ts</c>). A test's page is on disk
/// when its session is released, and a serial group's when the group finishes; each says the run was still going until the run ends and
/// <see cref="RewriteAsync"/> writes it again. The first page that cannot be written is one warning notice.
/// </summary>
internal sealed class EarlyTraces(Action<string> warn)
{
    private readonly Dictionary<string, (string Page, Action? Written)> _pages = new(StringComparer.Ordinal);
    private bool _failed;

    /// <summary>
    /// Keeps the page written at <paramref name="file"/>, as it was redacted then: a value only its session knew is gone from the redactor
    /// once the session ends, so the page is not rendered again. A retry's replaces its attempt's.
    /// </summary>
    public void Add(string file, string page, Action? written = null) => _pages[file] = (page, written);

    /// <summary>A page could not be written while the run was going.</summary>
    public void Failed(string message)
    {
        if (_failed)
        {
            return;
        }

        _failed = true;
        warn("a trace page could not be written while the run was going: " + message);
    }

    /// <summary>Writes the pages again, as the run has ended.</summary>
    public async Task RewriteAsync()
    {
        foreach (var (file, (page, written)) in _pages)
        {
            await WriteReport
                .WriteTextReportAsync(file, FailureText.Ended(page), CancellationToken.None)
                .ConfigureAwait(false);
            written?.Invoke();
        }
    }
}
