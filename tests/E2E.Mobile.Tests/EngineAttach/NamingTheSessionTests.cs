// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.EngineAttach;

/// <summary>Upstream's <c>describe('naming the session')</c> of <c>engine-attach.test.ts</c>.</summary>
public sealed class NamingTheSessionTests
{
    private static async Task<string?> Bound(Harness h) => Bindings(await PrepareAsync(h))[0].DeviceId;

    [Fact]
    public async Task Takes_a_trimmed_AGENT_DEVICE_SESSION_over_the_session_option()
    {
        var h = Harness.Create(options => options with { Session = "from-option" });
        h.Environment["AGENT_DEVICE_SESSION"] = "  from-env  ";
        h.Fake.Respond(DeviceMethods.SessionsList, _ =>
            Listed(Open("from-env", id: "ENV"), Open("from-option", id: "OPTION"))
        );
        Assert.Equal("ENV", await Bound(h));
    }

    [Fact]
    public async Task Ignores_a_blank_AGENT_DEVICE_SESSION()
    {
        var h = Named(Listed(Open("mine")));
        h.Environment["AGENT_DEVICE_SESSION"] = "   ";
        Assert.Equal(Udid, await Bound(h));

        var own = Harness.Create(options => options with { Device = "iPhone 17" });
        own.Environment["AGENT_DEVICE_SESSION"] = "   ";
        await PrepareAsync(own);
        Assert.DoesNotContain("sessions.list", own.Fake.Methods());
        Assert.True(DaemonStarts(own) > 0);
    }

    [Fact]
    public async Task Ignores_AGENT_DEVICE_SESSION_and_session_on_a_device_providers_target_as_it_ignores_E2E_DEVICE()
    {
        var h = Harness.Create(options => options with { Provider = Farm(), Session = "mine" });
        h.Environment["AGENT_DEVICE_SESSION"] = "mine";
        Assert.Null(await MobileAttach.AttachTargetAsync(h.Engine.Runtime, CancellationToken.None));
        Assert.DoesNotContain("sessions.list", h.Fake.Methods());
    }
}
