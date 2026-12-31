// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cache;
using E2E.Engine;

namespace E2E.Tests.LoneSurrogate;

/// <summary>
/// .NET-only: no upstream it. An instruction built from page text may hold a lone surrogate, which JavaScript's <c>normalize</c>
/// leaves in place and <see cref="string.Normalize()"/> refuses.
/// </summary>
public sealed class LoneSurrogateInstructionTests
{
    [Fact]
    public void Normalizes_an_instruction_around_a_lone_surrogate() =>
        Assert.Equal("é\ud800é\udc00", Identity.NormalizeInstruction(" e\u0301\ud800e\u0301\udc00 "));

    [Fact]
    public void Normalizes_an_instruction_around_a_noncharacter() =>
        Assert.Equal("é\ufffeé", Identity.NormalizeInstruction("e\u0301\ufffee\u0301"));

    [Fact]
    public async Task Acts_on_an_instruction_holding_a_lone_surrogate_and_caches_it()
    {
        var directory = ConfigTests.TempCache();
        var world = new DocumentWorld().Map("/", page => page.Heading("Billing"));
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = DocumentEngine.Create(world),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "looked")),
                BaseUrl = "https://app.test",
                Cache = new FileStepCache(directory),
                CacheEnabled = true,
                TestTitle = "lone surrogate",
                Attempt = 1,
            }
        );
        await session.Screen.NavigateAsync("/");

        await session.Agent.ActAsync("open the row named a\ud800");

        session.Complete();
    }
}
