// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.ProcessOutput;

/// <summary>
/// Upstream's <c>it</c> of <c>process-output.test.ts</c> outside any <c>describe</c>. Not ported: the alternate screen's.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ProcessOutputTests
{
    private const string Token = "runner-output-token-1";

    /// <summary>
    /// Partial: the port claims only what is written in a scope of the claim (<see cref="RunnerOutput.PassingAs"/>), where upstream claims
    /// every write of the process.
    /// </summary>
    [Fact]
    public void Partial_Redacts_process_output_once_the_runner_claims_it()
    {
        var standard = Console.Out;
        using var printed = new StringWriter();
        Console.SetOut(printed);
        try
        {
            var shown = new List<string>();
            using (OutputCapture.Install())
            using (var claimed = RunnerOutput.ClaimProcessOutput([Secret.Create("apiToken", Token)], ownsStreams: true))
            {
                claimed.ShowThrough(new View((_, text) => shown.Add(text)));
                using (claimed.PassingAs(OutputPassing.Captured))
                {
                    Console.Write($"token: {Token}\n");
                }

                claimed.End();
            }

            Assert.Equal(["token: <secret:apiToken>\n"], shown);
            Assert.DoesNotContain(Token, printed.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(standard);
        }
    }

    private sealed class View(Action<OutputStream, string> show) : IOutputView
    {
        public void Show(OutputStream stream, string text) => show(stream, text);

        public void ShowHanded(OutputStream stream, string text) { }

        public void End() { }
    }
}
