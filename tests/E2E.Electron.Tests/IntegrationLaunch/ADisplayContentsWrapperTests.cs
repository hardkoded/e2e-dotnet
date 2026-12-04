// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('a display: contents wrapper')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class ADisplayContentsWrapperTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Holds_the_controls_in_it_for_a_query_scoped_to_it()
    {
        // With no id or other attribute of note, Chromium's tree leaves the wrapper out.
        var page =
            "<body><span style=\"display:contents\"><button>Inside</button></span><button>Outside</button></body>";
        var launched = _apps.AppWith(Reading.HiddenWindow(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var devtools = new DevTools();
        var expression = LocatorExpression.ForRole("button", null, new RoleOptions()) with
        {
            Parent = new LocatorExpression { Kind = "selector", Selector = "span[style=\"display:contents\"]" },
        };
        var found = await Locate.LocateInAsync(
            devtools,
            await Locate.ReadWindowAsync(devtools, window),
            expression,
            Reading.Projection(window)
        );
        Assert.Equal(["Inside"], found.Select(node => node.Name));
    }

    [Fact]
    public async Task Takes_the_controls_it_holds_from_beside_it_so_each_is_read_once()
    {
        var page =
            "<body><span style=\"display:contents\" data-testid=\"wrapper\"><button>Inside</button></span><button>Outside</button></body>";
        var launched = _apps.AppWith(Reading.HiddenWindow(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var nodes = Reading
            .Walk(
                Locate
                    .ProjectRead(
                        await Locate.ReadWindowAsync(new DevTools(), window),
                        ProjectionMode.Node,
                        Reading.Projection(window)
                    )
                    .Root
            )
            .ToList();
        Assert.Equal(["Inside", "Outside"], nodes.Where(node => node.Role == "button").Select(node => node.Name));
        Assert.Equal(["Inside"], nodes.First(node => node.TestId == "wrapper").Children?.Select(child => child.Name));
    }

    [Fact]
    public async Task Keeps_the_text_of_hidden_content_in_it_beside_the_controls_it_holds()
    {
        var page =
            "<body><span style=\"display:contents\" data-testid=\"wrapper\"><button>Go</button><span aria-hidden=\"true\">Note</span></span></body>";
        var launched = _apps.AppWith(Reading.HiddenWindow(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var nodes = Reading
            .Walk(
                Locate
                    .ProjectRead(
                        await Locate.ReadWindowAsync(new DevTools(), window),
                        ProjectionMode.Node,
                        Reading.Projection(window)
                    )
                    .Root
            )
            .ToList();
        var wrapper = nodes.FirstOrDefault(node => node.TestId == "wrapper");
        Assert.True(wrapper?.Children?.Any(child => child.Role == "button"));
        Assert.Contains("Note", wrapper?.Text);
    }
}
