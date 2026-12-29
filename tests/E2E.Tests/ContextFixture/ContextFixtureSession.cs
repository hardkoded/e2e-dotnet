// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>The context of an attempt on a fake engine that declares <c>screens</c>, with everything a test reads back (upstream's <c>windowed</c>).</summary>
internal sealed class Windowed : IAsyncDisposable
{
    private Windowed(FakeScreensEngine fake, E2ESession session)
    {
        Fake = fake;
        Session = session;
    }

    public FakeScreensEngine Fake { get; }

    public E2ESession Session { get; }

    public FakeScreens Windows => Fake.Windows!;

    public WindowContext Context => Session.Windows();

    public static async Task<Windowed> StartAsync(FakeEngineBehavior? behavior = null)
    {
        var fake = new FakeScreensEngine((behavior ?? new FakeEngineBehavior()) with { Screens = true });
        var session = await ScreenPinningSession.StartAsync(fake.Engine);
        // The extension is built on first read; the legacy fixture factory ran eagerly, so read it to capture the context alike.
        if (behavior?.Fixtures == true)
        {
            _ = session.Context.Context!.Metadata;
        }

        return new Windowed(fake, session);
    }

    public ValueTask DisposeAsync() => Session.DisposeAsync();

    /// <summary>The titles of <paramref name="screens"/>, as each reads its own.</summary>
    public static async Task<string[]> Titles(IEnumerable<WindowScreen> screens)
    {
        var titles = new List<string>();
        foreach (var screen in screens)
        {
            titles.Add(await screen.TitleAsync());
        }

        return [.. titles];
    }

    /// <summary>The steps the attempt recorded, as <c>api:status</c>.</summary>
    public string[] Apis() =>
        [.. Session.StepRecords.Select(step => $"{step.Api}:{step.Status.ToString().ToLowerInvariant()}")];
}
