// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;
using static E2E.Tests.UploadActions.UploadPage;

namespace E2E.Tests.UploadActions;

/// <summary>
/// <c>setInputFiles</c> against a real page, ported from upstream <c>upload-actions.test.ts</c> (<c>describe.each</c> over the
/// <c>element</c> target), on the element an observation names, which the agent acts through. A file input and a label for one
/// take the files without a click, a button that opens a hidden input's chooser is clicked and the chooser takes them, and a
/// button that opens nothing fails. Upstream calls <c>dispatchLocatorAction</c> and <c>classifyActionError</c>; the port's
/// engine session carries both in <c>PerformAsync</c>. The file input carries an <c>aria-label</c>, so the observation names it, and the
/// label holds a <c>span</c> with a test id, since the observation lists no node for a label, and folds its text into the hidden input's name.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ThroughTheElementTargetTests
{
    [Fact]
    public async Task Sets_a_file_input_directly()
    {
        await RunAsync($"""<input id="avatar" type="file" aria-label="Avatar">{CountClicks}""", async session =>
        {
            await session.PerformAsync(
                await FindByNameAsync(session, "Avatar"),
                new LocatorAction.SetInputFiles([AvatarFile]),
                CancellationToken.None
            );
            Assert.Equal("avatar.png|0", await EvaluateAsync<string>(session, State));
        });
    }

    [Theory]
    [InlineData("input")]
    [InlineData("label")]
    [InlineData("chooser")]
    public async Task Partial_Preserves_in_memory_file_metadata_and_binary_contents_through_a(string kind)
    {
        await RunAsync(MetadataPage(kind), async session =>
        {
            var target = kind switch
            {
                "input" => await FindByNameAsync(session, "Avatar"),
                "label" => await FindByTestIdAsync(session, "pick"),
                _ => await FindByNameAsync(session, "Choose"),
            };
            await session.PerformAsync(
                target,
                new LocatorAction.SetInputFilePayloads(Payloads),
                CancellationToken.None
            );
            Assert.Equal(PayloadsExpected, await EvaluateAsync<string>(session, PayloadsHeld));
            await session.PerformAsync(target, new LocatorAction.SetInputFilePayloads([]), CancellationToken.None);
            Assert.Equal(0, await EvaluateAsync<int>(session, "() => document.querySelector('#avatar').files.length"));
        });
    }

    [Fact]
    public async Task Sets_the_input_a_label_names_without_clicking_the_label()
    {
        await RunAsync(
            $"""<label id="pick" for="avatar"><span data-testid="pick">Choose avatar</span></label><input id="avatar" type="file" hidden>{CountClicks}""",
            async session =>
            {
                await session.PerformAsync(
                    await FindByTestIdAsync(session, "pick"),
                    new LocatorAction.SetInputFiles([AvatarFile]),
                    CancellationToken.None
                );
                Assert.Equal("avatar.png|0", await EvaluateAsync<string>(session, State));
            }
        );
    }

    [Theory]
    [InlineData("""<input id="avatar" type="file" aria-label="Avatar" disabled>""", "it is disabled")]
    [InlineData("""<div inert><input id="avatar" type="file"></div>""", "it is inert")]
    public async Task Refuses_a_file_input_that_is_disabled_or_inert_and_leaves_it_empty(string html, string reason)
    {
        await RunAsync(html + CountClicks, async session =>
        {
            // An observation lists no inert node: the input is found by its selector, as upstream finds both.
            var target = Assert.Single(
                await session.LocateAsync(
                    WebLocators.SelectorNode("#avatar"),
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None
                )
            );
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(target, new LocatorAction.SetInputFiles([AvatarFile]), CancellationToken.None)
            );
            Assert.Equal("NOT_ACTIONABLE", error.Code);
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Equal("|0", await EvaluateAsync<string>(session, State));
        });
    }

    [Fact]
    public async Task Clicks_a_button_over_a_hidden_input_and_sets_the_files_through_its_chooser()
    {
        await RunAsync(
            $"""
            <button id="pick" type="button" onclick="document.getElementById('avatar').click()">Choose avatar</button>
            <input id="avatar" type="file" hidden>{CountClicks}
            """,
            async session =>
            {
                await session.PerformAsync(
                    await FindByNameAsync(session, "Choose avatar"),
                    new LocatorAction.SetInputFiles([AvatarFile]),
                    CancellationToken.None
                );
                Assert.Equal("avatar.png", await FilesAsync(session));
            }
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fails_a_path_that_does_not_exist_as_INVALID_ARGUMENT_before_it_touches_a_file_input_or_a_button_over_a_hidden_input(
        bool button
    )
    {
        await RunAsync(
            (
                button
                    ? """<button id="pick" type="button" onclick="document.getElementById('avatar').click()">Choose avatar</button><input id="avatar" type="file" hidden>"""
                    : """<input id="avatar" type="file" aria-label="Avatar">"""
            ) + CountClicks,
            async session =>
            {
                var target = await FindByNameAsync(session, button ? "Choose avatar" : "Avatar");
                foreach (var missing in MissingPaths())
                {
                    var error = await Assert.ThrowsAsync<TestException>(() =>
                        session.PerformAsync(
                            target,
                            new LocatorAction.SetInputFiles([AvatarFile, missing]),
                            CancellationToken.None
                        )
                    );
                    Assert.Equal("INVALID_ARGUMENT", error.Code);
                    Assert.Equal(MissingPathMessage + StatFailure(missing), error.Message);
                    Assert.Contains(missing, error.Message, StringComparison.Ordinal);
                }

                Assert.Equal("|0", await EvaluateAsync<string>(session, State));
            }
        );
    }

    [Fact]
    public async Task Fails_a_path_under_a_directory_it_may_not_search_as_INVALID_ARGUMENT()
    {
        // Permission bits do not stop a Windows or root process, so only a non-root POSIX runner sees the denial.
        if (!TryLockDirectory("locked-element", out var locked, out var hidden))
        {
            return;
        }

        try
        {
            await RunAsync($"""<input id="avatar" type="file" aria-label="Avatar">{CountClicks}""", async session =>
            {
                var error = await Assert.ThrowsAsync<TestException>(async () =>
                    await session.PerformAsync(
                        await FindByNameAsync(session, "Avatar"),
                        new LocatorAction.SetInputFiles([hidden]),
                        CancellationToken.None
                    )
                );
                Assert.Equal("INVALID_ARGUMENT", error.Code);
                Assert.Equal(MissingPathMessage + StatFailure(hidden), error.Message);
                Assert.Equal("|0", await EvaluateAsync<string>(session, State));
            });
        }
        finally
        {
            UnlockDirectory(locked);
        }
    }

    [Fact]
    public async Task Fails_when_the_button_opens_no_file_chooser()
    {
        await RunAsync(
            $"""<button id="pick" type="button">Choose avatar</button><input id="avatar" type="file" hidden>{CountClicks}""",
            async session =>
            {
                var pick = await FindByNameAsync(session, "Choose avatar");
                var error = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(pick, new LocatorAction.SetInputFiles([AvatarFile]), CancellationToken.None)
                );
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Contains("opened no file chooser", error.Message, StringComparison.Ordinal);
                Assert.Equal("", await FilesAsync(session));
            }
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clears_a_file_input_or_a_button_over_a_hidden_input_with_an_empty_list_and_fires_input_and_change(
        bool button
    )
    {
        await RunAsync(
            (
                button
                    ? """<button id="pick" type="button" onclick="document.getElementById('avatar').click()">Choose avatar</button><input id="avatar" type="file" hidden>"""
                    : """<input id="avatar" type="file" aria-label="Avatar">"""
            ) + CountClicks,
            async session =>
            {
                var target = await FindByNameAsync(session, button ? "Choose avatar" : "Avatar");
                await session.PerformAsync(
                    target,
                    new LocatorAction.SetInputFiles([AvatarFile]),
                    CancellationToken.None
                );
                await EvaluateAsync<string>(session, ListenForInputAndChange);
                await session.PerformAsync(target, new LocatorAction.SetInputFiles([]), CancellationToken.None);
                Assert.Equal("", await FilesAsync(session));
                Assert.Equal("input,change", await EvaluateAsync<string>(session, "() => window.events.join(',')"));
            }
        );
    }

    /// <summary>The names of the files the input holds.</summary>
    private static async Task<string> FilesAsync(IEngineSession session) =>
        (await EvaluateAsync<string>(session, State)).Split('|')[0];

    /// <summary>The element inside a label: the observation lists it as a node of its own, where the label is not one.</summary>
    private static async Task<SemanticNode> FindByTestIdAsync(IEngineSession session, string testId)
    {
        var observation = await session.ObserveAsync(CancellationToken.None);
        return Flatten(observation.Roots).First(node => node.TestId == testId);
    }

    private static async Task<SemanticNode> FindByNameAsync(IEngineSession session, string name)
    {
        var observation = await session.ObserveAsync(CancellationToken.None);
        return Flatten(observation.Roots).First(node => node.Name == name);
    }
}
