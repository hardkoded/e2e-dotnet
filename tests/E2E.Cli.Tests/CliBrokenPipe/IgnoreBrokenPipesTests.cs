// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Cli.Tests.CliBrokenPipe;

/// <summary>Upstream's <c>describe('ignoreBrokenPipes')</c> of <c>tests/unit/cli-broken-pipe.test.ts</c>.</summary>
public sealed class IgnoreBrokenPipesTests
{
    [Fact(DisplayName = "drops EPIPE, and EIO from a terminal that closed")]
    public async Task Drops_EPIPE_and_EIO_from_a_terminal_that_closed()
    {
        foreach (var code in new[] { 32, 5 })
        {
            await using var stream = BrokenPipe.IgnoreBrokenPipes(new FailingWriter(Errno(code)), isTty: true);
            stream.Write("text");
            stream.WriteLine("text");
            await stream.WriteLineAsync("text");
            await stream.FlushAsync(CancellationToken.None);
        }
    }

    [Fact(DisplayName = "throws any other error nothing else handles")]
    public void Throws_any_other_error_nothing_else_handles()
    {
        using var stream = BrokenPipe.IgnoreBrokenPipes(new FailingWriter(Errno(5)), isTty: false);
        var error = Assert.Throws<IOException>(() => stream.Write("text"));
        Assert.Equal("write EIO", error.Message);
    }

    // Partial: upstream adds a second `error` listener, which stops the rethrow. A .NET writer has no listeners; the error
    // reaches the caller that catches it, which is all this checks.
    [Fact(DisplayName = "leaves any other error to a listener of its own, as the MCP server has")]
    public void Partial_Leaves_any_other_error_to_a_listener_of_its_own_as_the_MCP_server_has()
    {
        var error = Errno(5);
        using var stream = BrokenPipe.IgnoreBrokenPipes(new FailingWriter(error), isTty: false);
        var seen = new List<Exception>();
        try
        {
            stream.Write("text");
        }
        catch (IOException ex)
        {
            seen.Add(ex);
        }

        Assert.Same(error, Assert.Single(seen));
    }

    private static IOException Errno(int code) => new(code == 5 ? "write EIO" : "write EPIPE", code);

    private sealed class FailingWriter(IOException error) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => throw error;

        public override void Write(string? value) => throw error;

        public override void WriteLine(string? value) => throw error;

        public override void Flush() => throw error;
    }
}
