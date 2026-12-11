// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.AgentNavigateVerb;

/// <summary>
/// The credential refusals of upstream's <c>agent-navigate-verb.test.ts</c> its 'refuses a URL with credentials before the engine, so
/// they never reach the step log or the cache' and 'refuses scheme-relative credentials too, whatever base the app has': the check the
/// dispatcher runs before the engine sees the URL. The file's other its (the URL handed over as written, the recording without the app's
/// origin, the engine's refusal reported as a failed navigate, the tool being offered) are covered by the device fixture, trace-cache,
/// loop-guard, and grammar-tool tests. .NET-only seam: the check is upstream's inline probe in <c>navigate</c>, tested here directly
/// because the port has no fake-time agent-loop harness of that file's kind.
/// </summary>
public sealed class NavigateCredentialsTests
{
    [Theory]
    [InlineData("https://user:hunter22@shop.example.com/a")]
    [InlineData("http://user:hunter22@127.0.0.1:9/a")]
    [InlineData("https://user@shop.example.com/a")]
    public void Refuses_a_URL_with_credentials_before_the_engine(string url)
    {
        var error = Assert.Throws<TestException>(() => ActionDispatcher.RefuseNavigateCredentials(url));
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Equal("navigate refuses a URL with credentials; configure app.basicAuth instead", error.Message);
        Assert.DoesNotContain("hunter22", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_scheme_relative_credentials_whatever_the_base()
    {
        var error = Assert.Throws<TestException>(() =>
            ActionDispatcher.RefuseNavigateCredentials("//user:hunter22@shop.example.com/a")
        );
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.DoesNotContain("hunter22", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://shop.example.com/a")]
    [InlineData("/orders/42")]
    [InlineData("orders")]
    [InlineData("myapp://orders/42")]
    [InlineData("file:///tmp/site/index.html")]
    public void Admits_a_URL_without_credentials(string url) => ActionDispatcher.RefuseNavigateCredentials(url);
}
