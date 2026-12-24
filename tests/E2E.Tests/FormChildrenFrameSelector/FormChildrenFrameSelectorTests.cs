// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.FormChildrenFrameSelector;

/// <summary>
/// Ported from <c>it('builds the iframe frame selector from the form element children, not its named control')</c> in upstream's
/// <c>packages/web/tests/integration/form-children-frame-selector.test.ts</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FormChildrenFrameSelectorTests : IAsyncLifetime
{
    private const string Document = """
        <form>
          <input name="children">
          <iframe srcdoc="<!doctype html><button>Go</button>"></iframe>
        </form>
        """;

    private IEngineSession _session = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions(),
            CancellationToken.None
        );
        try
        {
            await _session.OpenAsync("about:blank", CancellationToken.None);
            _page = WebEngineAdapter.SurfaceOf(_session)!.Page();
            await _page.SetContentAsync(Document);
        }
        catch
        {
            // xUnit does not call DisposeAsync when InitializeAsync throws.
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync() => await _session.DisposeAsync();

    [Fact]
    public async Task Builds_the_iframe_frame_selector_from_the_form_element_children_not_its_named_control()
    {
        var observation = await _session.ObserveAsync(CancellationToken.None);
        var nodes = Flatten(observation.Roots).ToList();

        var button = nodes.Single(node => node.Role == "button" && node.Name == "Go");
        Assert.NotNull(button.FramePath);
        Assert.Single(button.FramePath);
        Assert.Matches(new Regex(@"iframe:nth-child\(2\)$"), button.FramePath[0]);
    }

    private static IEnumerable<SemanticNode> Flatten(IEnumerable<SemanticNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var descendant in Flatten(node.Children ?? []))
            {
                yield return descendant;
            }
        }
    }
}
