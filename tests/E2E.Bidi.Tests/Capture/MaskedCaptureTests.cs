// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Bidi.Tests.Capture;

/// <summary>Ported from <c>describe('masked capture')</c> in upstream's <c>packages/bidi/tests/unit/capture.test.ts</c>.</summary>
public sealed class MaskedCaptureTests
{
    /// <summary>A 1x1 PNG.</summary>
    private static readonly byte[] s_png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="
    );

    private static readonly MaskState s_clean = new()
    {
        Count = 0,
        Boxes = "",
        Placed = true,
    };

    private static readonly MaskState s_password = new()
    {
        Count = 1,
        Boxes = "10,10,100,20",
        Placed = true,
    };

    private static Task<byte[]> Shoot(E2E.Bidi.Tab tab) => E2E.Bidi.Capture.ScreenshotPngAsync(tab);

    private static async Task<(FakeBrowser Browser, E2E.Bidi.Tab Tab)> FakeTabAsync(
        Dictionary<string, Scripted> scripted,
        string[] before,
        string[]? after
    )
    {
        var trees = 0;
        var browser = await FakeBrowser.StartAsync(command =>
        {
            if (command.Method == "browsingContext.getTree")
            {
                var tree = Interlocked.Increment(ref trees) == 1 ? before : after;
                if (tree is null)
                {
                    return FakeAnswer.Error("unknown error", "the tree is gone");
                }

                var children = string.Join(",", tree.Select(context => Info(context, "")));
                return FakeAnswer.Success($$"""{"contexts":[{{Info("top", children)}}]}""");
            }

            if (command.Method == "browsingContext.captureScreenshot")
            {
                return FakeAnswer.Success($$"""{"data":"{{Convert.ToBase64String(s_png)}}"}""");
            }

            var name =
                command.Params.TryGetProperty("arguments", out var arguments) && arguments.GetArrayLength() > 0
                    ? arguments[0].GetProperty("value").GetString()
                    : null;
            var context = command.Params.GetProperty("target").GetProperty("context").GetString()!;

            // The library's install takes no arguments, and answers no handle: each call then sends the whole library.
            if (name is null)
            {
                return FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"null"}}""");
            }

            MaskState? state = name switch
            {
                "metrics" => null,
                "placeMasks" => scripted.GetValueOrDefault(context)?.Place,
                _ => scripted.GetValueOrDefault(context)?.Remove,
            };
            if (name == "metrics")
            {
                const string metrics =
                    """{"width":1,"height":1,"scrollX":0,"scrollY":0,"pageWidth":1,"pageHeight":1,"devicePixelRatio":1}""";
                return FakeAnswer.Success(Value(metrics));
            }

            return state is null
                ? FakeAnswer.Success(
                    """{"type":"exception","realm":"r","exceptionDetails":{"text":"the document is gone","lineNumber":0,"columnNumber":0,"exception":{"type":"error"},"stackTrace":{"callFrames":[]}}}"""
                )
                : FakeAnswer.Success(Value(JsonSerializer.Serialize(state)));
        });
        return (browser, new E2E.Bidi.Tab(browser.Driver, "top"));
    }

    private static string Info(string context, string children) =>
        $$"""{"context":"{{context}}","children":[{{children}}],"url":"about:blank","userContext":"default","originalOpener":null,"clientWindow":"w","parent":null}""";

    private static string Value(string json) =>
        """{"type":"success","realm":"r","result":{"type":"string","value":""" + JsonSerializer.Serialize(json) + "}}";

    /// <summary>What one browsing context answers to the mask calls; null throws in the page, as a document that is gone does.</summary>
    private sealed record Scripted(MaskState? Place, MaskState? Remove);

    [Fact]
    public async Task Keeps_a_capture_whose_masks_held_in_every_document()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["frame"] = new(s_clean, s_clean) },
            ["frame"],
            ["frame"]
        );
        await using var _ = browser;
        Assert.Equal(s_png, await Shoot(tab));
    }

    [Fact]
    public async Task Withholds_a_capture_of_a_password_free_document_that_another_one_replaced_under_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new()
            {
                ["top"] = new(
                    s_clean,
                    new MaskState
                    {
                        Count = 0,
                        Boxes = "",
                        Placed = false,
                    }
                ),
            },
            [],
            []
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
    }

    [Fact]
    public async Task Withholds_a_capture_when_a_password_free_frame_still_on_the_page_cannot_be_read_after_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["frame"] = new(s_clean, null) },
            ["frame"],
            ["frame"]
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
    }

    [Fact]
    public async Task Withholds_a_capture_whose_mask_did_not_cover_its_password_field()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_password with { Placed = false }, s_password) },
            [],
            []
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("did not cover", failure.Message);
    }

    [Fact]
    public async Task Withholds_a_capture_when_the_tabs_frames_cannot_be_read_after_it()
    {
        var (browser, tab) = await FakeTabAsync(new() { ["top"] = new(s_clean, s_clean) }, [], null);
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("frames could not be read", failure.Message);
    }

    [Fact]
    public async Task Withholds_a_capture_while_a_frame_that_took_no_masks_is_still_on_the_page()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["frame"] = new(null, s_clean) },
            ["frame"],
            ["frame"]
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("could not be masked", failure.Message);
    }

    [Fact]
    public async Task Withholds_a_capture_when_a_frame_with_a_password_field_appeared_under_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["late"] = new(s_clean, s_password) },
            [],
            ["late"]
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("frame appeared", failure.Message);
    }

    [Fact]
    public async Task Keeps_a_capture_when_a_frame_with_no_password_field_appeared_under_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["late"] = new(s_clean, s_clean) },
            [],
            ["late"]
        );
        await using var _ = browser;
        Assert.Equal(s_png, await Shoot(tab));
    }

    [Fact]
    public async Task Withholds_a_capture_when_a_document_with_a_masked_password_field_cannot_be_read_after_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["frame"] = new(s_password, null) },
            ["frame"],
            []
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("masked password field could not be read", failure.Message);
    }

    [Fact]
    public async Task Withholds_a_capture_when_a_password_field_appeared_after_its_masks_were_placed()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_password, s_password with { Count = 2 }) },
            [],
            []
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("password field appeared", failure.Message);
    }

    [Fact]
    public async Task Withholds_a_capture_when_a_password_field_moved_out_from_under_its_mask()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_password, s_password with { Boxes = "10,300,100,20" }) },
            [],
            []
        );
        await using var _ = browser;
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => Shoot(tab));
        Assert.Equal("POLICY_DENIED", failure.Code);
        Assert.Matches("password field moved", failure.Message);
    }

    [Fact]
    public async Task Keeps_a_capture_whose_password_field_stayed_under_its_mask()
    {
        var (browser, tab) = await FakeTabAsync(new() { ["top"] = new(s_password, s_password) }, [], []);
        await using var _ = browser;
        Assert.Equal(s_png, await Shoot(tab));
    }

    [Fact]
    public async Task Keeps_a_capture_when_a_password_free_frame_went_away_under_it()
    {
        var (browser, tab) = await FakeTabAsync(
            new() { ["top"] = new(s_clean, s_clean), ["frame"] = new(s_clean, null) },
            ["frame"],
            []
        );
        await using var _ = browser;
        Assert.Equal(s_png, await Shoot(tab));
    }

    [Fact]
    public async Task Waits_for_in_flight_place_masks_calls_to_settle_before_running_remove_masks_when_metrics_rejects()
    {
        List<string> events = [];
        var framePlace = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Record(string name)
        {
            lock (events)
            {
                events.Add(name);
            }
        }

        List<string> Seen()
        {
            lock (events)
            {
                return [.. events];
            }
        }

        await using var browser = await FakeBrowser.StartAsync(command =>
        {
            if (command.Method == "browsingContext.getTree")
            {
                return Task.FromResult(FakeAnswer.Success($$"""{"contexts":[{{Info("top", Info("frame", ""))}}]}"""));
            }

            var name =
                command.Params.TryGetProperty("arguments", out var arguments) && arguments.GetArrayLength() > 0
                    ? arguments[0].GetProperty("value").GetString()
                    : null;
            var context = command.Params.GetProperty("target").GetProperty("context").GetString()!;
            if (name is null)
            {
                return Task.FromResult(
                    FakeAnswer.Success("""{"type":"success","realm":"r","result":{"type":"null"}}""")
                );
            }

            if (name == "metrics")
            {
                Record("metrics:reject");
                return Task.FromResult(
                    FakeAnswer.Success(
                        """{"type":"exception","realm":"r","exceptionDetails":{"text":"metrics failed","lineNumber":0,"columnNumber":0,"exception":{"type":"error"},"stackTrace":{"callFrames":[]}}}"""
                    )
                );
            }

            if (name == "placeMasks" && context == "frame")
            {
                Record("place:frame:start");
                return framePlace.Task;
            }

            if (name == "removeMasks")
            {
                Record($"remove:{context}");
            }

            return Task.FromResult(FakeAnswer.Success(Value(JsonSerializer.Serialize(s_clean))));
        });
        var tab = new E2E.Bidi.Tab(browser.Driver, "top");
        var pending = CatchAsync(Shoot(tab));
        await FakeBrowserSession.WaitForAsync(() =>
            Seen().Contains("metrics:reject") && Seen().Contains("place:frame:start")
        );
        await Task.Delay(20);
        Assert.DoesNotContain(Seen(), entry => entry.StartsWith("remove:", StringComparison.Ordinal));
        Record("place:frame:done");
        framePlace.SetResult(FakeAnswer.Success(Value(JsonSerializer.Serialize(s_password))));
        var error = await pending;
        Assert.NotNull(error);
        var order = Seen();
        Assert.True(order.IndexOf("place:frame:done") < order.IndexOf("remove:frame"));
    }

    private static async Task<Exception?> CatchAsync(Task work)
    {
        try
        {
            await work;
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }
}
