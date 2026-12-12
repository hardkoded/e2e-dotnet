// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;
using E2E.Reports;

namespace E2E.Bidi.Tests.Options;

/// <summary>
/// Ported from <c>describe('resolveOptions')</c> in upstream's <c>packages/bidi/tests/unit/options.test.ts</c>. Not ported: the
/// <c>it.each</c> <c>refuses %s: null rather than taking the default</c>, since a C# option left out is null and null is the default (the
/// type has no <c>undefined</c> to tell them apart); and, inside <c>refuses %j</c>, the case <c>{ unknownOption: true }</c>, since
/// <see cref="BidiOptions"/> is a type with no key to misspell, and its <c>browser</c> case, where <c>webkit</c> is a <see cref="BrowserName"/>
/// no member names.
/// </summary>
public sealed class ResolveOptionsTests
{
    private static ConfigurationException Refused(BidiOptions options, bool? windows = null) =>
        Assert.Throws<ConfigurationException>(() => BidiOptionsResolver.ResolveOptions(options, windows));

    [Fact]
    public void Applies_the_defaults()
    {
        var resolved = BidiOptionsResolver.ResolveOptions(new BidiOptions());
        Assert.Equal(BrowserName.Chromium, resolved.Browser);
        Assert.Null(resolved.ExecutablePath);
        Assert.Empty(resolved.Args);
        Assert.Equal(1280, resolved.Viewport.Width);
        Assert.Equal(720, resolved.Viewport.Height);
        Assert.Equal("data-testid", resolved.TestIdAttribute);
        Assert.Equal(100, resolved.SettleMs);
    }

    [Fact]
    public void Keeps_given_values_and_reads_settle_false_as_no_wait()
    {
        var resolved = BidiOptionsResolver.ResolveOptions(
            new BidiOptions
            {
                Browser = BrowserName.Firefox,
                ExecutablePath = "/opt/firefox",
                Args = ["--lang=pl"],
                Viewport = new ViewportSize { Width = 800, Height = 600 },
                Settle = false,
                TestIdAttribute = "data-test",
            }
        );
        Assert.Equal(BrowserName.Firefox, resolved.Browser);
        Assert.Equal("/opt/firefox", resolved.ExecutablePath);
        Assert.Equal(["--lang=pl"], resolved.Args);
        Assert.Equal(800, resolved.Viewport.Width);
        Assert.Equal(600, resolved.Viewport.Height);
        Assert.Equal("data-test", resolved.TestIdAttribute);
        Assert.Equal(0, resolved.SettleMs);
    }

    [Fact]
    public void Accepts_undefined_for_every_option_as_read_from_the_environment()
    {
        var left = BidiOptionsResolver.ResolveOptions(
            new BidiOptions
            {
                Browser = null,
                ExecutablePath = null,
                Args = null,
                Viewport = null,
                TestIdAttribute = null,
                SettleMilliseconds = null,
            }
        );
        var defaults = BidiOptionsResolver.ResolveOptions(new BidiOptions());
        Assert.Equal(defaults.Browser, left.Browser);
        Assert.Equal(defaults.ExecutablePath, left.ExecutablePath);
        Assert.Equal(defaults.Args, left.Args);
        Assert.Equal(defaults.Viewport, left.Viewport);
        Assert.Equal(defaults.TestIdAttribute, left.TestIdAttribute);
        Assert.Equal(defaults.SettleMs, left.SettleMs);
    }

    [Theory]
    [InlineData("-user-data-dir=/tmp/x")]
    [InlineData(" --user-data-dir=/tmp/x")]
    [InlineData("--USER-DATA-DIR=/tmp/x")]
    [InlineData("--profile")]
    [InlineData("-PROFILE")]
    [InlineData("-remote-debugging-port=9222")]
    [InlineData("--Remote-Debugging-Pipe")]
    [InlineData("-headless")]
    public void Refuses_the_engine_owned_argument_in_any_spelling_both_browsers_read(string argument)
    {
        Assert.Equal("INVALID_CONFIG", Refused(new BidiOptions { Args = [argument] }).Code);
    }

    [Fact]
    public void Refuses_a_switch_with_the_slash_prefix_on_Windows_only_where_Chromium_reads_one()
    {
        foreach (var windows in new[] { true, false })
        {
            foreach (
                var argument in new[]
                {
                    "/user-data-dir=C:\\elsewhere",
                    "/REMOTE-DEBUGGING-PORT=9222",
                    "\u0085/headless",
                }
            )
            {
                var options = new BidiOptions { Args = [argument] };
                if (windows)
                {
                    Assert.Contains("must not set", Refused(options, windows).Message, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Equal([argument], BidiOptionsResolver.ResolveOptions(options, windows).Args);
                }
            }
        }
    }

    [Theory]
    [InlineData("executablePath", "executablePath")]
    [InlineData("viewport", "viewport")]
    [InlineData("testIdAttribute", "attribute name")]
    [InlineData("settle", "settle")]
    public void Partial_Refuses_the_option(string option, string message)
    {
        // Upstream's cases: { executablePath: ' ' }, { viewport: { width: 0, height: 10 } }, { testIdAttribute: 'data test' }, { settle: -1 }.
        var options = option switch
        {
            "executablePath" => new BidiOptions { ExecutablePath = " " },
            "viewport" => new BidiOptions
            {
                Viewport = new ViewportSize { Width = 0, Height = 10 },
            },
            "testIdAttribute" => new BidiOptions { TestIdAttribute = "data test" },
            _ => new BidiOptions { SettleMilliseconds = -1 },
        };
        Assert.Contains(message, Refused(options).Message, StringComparison.Ordinal);
    }
}
