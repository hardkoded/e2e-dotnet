// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.AgentPhases;

/// <summary>
/// .NET-only (<c>AgentException.Translated</c>, no upstream counterpart): <c>AttemptScope.Track</c> reads a closed app through the
/// agent error a phase made from the engine's <c>INVALID_STATE</c>, and leaves an agent error thrown as it is alone.
/// </summary>
public sealed class AttemptScopeTrackTests
{
    private static AttemptScope Scope() =>
        new()
        {
            Target = null!,
            Agents = new Dictionary<string, ResolvedAgent>(),
            Cache = null,
            CacheEnabled = false,
            TestTitle = "track",
            EnginePlatform = "web",
        };

    private static async Task<AgentException> ThrownByTrackAsync(Exception error, bool generic)
    {
        var scope = Scope();
        return await Assert.ThrowsAsync<AgentException>(() =>
            generic ? scope.Track(Task.FromException<int>(error)) : scope.Track((Task)Task.FromException(error))
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reads_the_agent_error_a_phase_made_from_a_closed_app_as_a_blocked_APP_NOT_OPEN(bool generic)
    {
        var engine = new EngineException(EngineErrorCodes.InvalidState, "no page is open");
        var translated = AgentError.ToAgentError(engine);

        var thrown = await ThrownByTrackAsync(translated, generic);

        Assert.Equal("APP_NOT_OPEN", thrown.Code);
        Assert.True(thrown.Blocked);
        Assert.Same(engine, thrown.InnerException);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keeps_an_explicit_APP_NOT_OPEN_agent_error_that_carries_the_engine_message(bool generic)
    {
        var engine = new EngineException(EngineErrorCodes.InvalidState, "no page is open");
        var explicitError = new AgentException("APP_NOT_OPEN", "no page is open", engine);

        var thrown = await ThrownByTrackAsync(explicitError, generic);

        Assert.Same(explicitError, thrown);
        Assert.False(thrown.Blocked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reads_a_redacted_translated_agent_error_as_a_blocked_APP_NOT_OPEN(bool generic)
    {
        var engine = new EngineException(EngineErrorCodes.InvalidState, "no page is open for tok-123");
        var redacted = ErrorRedaction.Cause(AgentError.ToAgentError(engine), text =>
            text.Replace("tok-123", "<secret>")
        )!;

        var thrown = await ThrownByTrackAsync(redacted, generic);

        Assert.Equal("APP_NOT_OPEN", thrown.Code);
        Assert.True(thrown.Blocked);
        Assert.DoesNotContain("tok-123", thrown.Message, StringComparison.Ordinal);
    }
}
