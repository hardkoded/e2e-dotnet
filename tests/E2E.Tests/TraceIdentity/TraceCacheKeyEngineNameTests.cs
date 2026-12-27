// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TraceIdentity;

/// <summary>
/// .NET-only: upstream keys on <c>target.engine.name</c> in <c>cache/identity.ts</c>, which its tests reach only through whole runs.
/// This runs a session over an engine whose name differs from its platform, as the <c>mobile</c> engine does.
/// </summary>
public sealed class TraceCacheKeyEngineNameTests
{
    private sealed class NamedEngine
    {
        public NamedEngine(Engine<object> inner) => Engine = inner with { Name = "mobile", Platform = "ios" };

        /// <summary>The engine, over the inner engine's but under another name.</summary>
        public Engine<object> Engine { get; }
    }

    [Fact]
    public async Task Keys_a_recording_on_the_engine_name_and_not_its_platform()
    {
        var directory = ConfigTests.TempCache();
        var world = new DocumentWorld().Map("/", page =>
        {
            page.Heading("Billing");
            var status = page.Status("Pro", hidden: true);
            var invoice = page.Paragraph("Invoice preview");
            page.Button("Upgrade to Pro", () =>
            {
                status.Hidden = false;
                invoice.Text = "Prorated amount: $12";
            });
        });
        await using (
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = new NamedEngine(DocumentEngine.Create(world)).Engine,
                    Model = BillingSession.UpgradeModel(() => { }),
                    BaseUrl = "https://app.test",
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    TestTitle = "keys > engine",
                    Attempt = 1,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    ReplayTimeout = TimeSpan.FromMilliseconds(300),
                }
            )
        )
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
            await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
            session.Complete();
        }

        // The file keeps the key context as one 8-character hash per field: the platform is the fourth, the engine name the fifth.
        var keyedBy = RecordingFiles.Entry(directory).KeyedByFingerprint!;
        Assert.Equal(E2E.Internal.Ids.Sha256Hex("ios")[..8], keyedBy.Substring(24, 8));
        Assert.Equal(E2E.Internal.Ids.Sha256Hex("mobile")[..8], keyedBy.Substring(32, 8));
    }
}
