// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.Windows;

/// <summary>Ported from <c>describe('inDocument')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.</summary>
public sealed class InDocumentTests
{
    private static AppWindow WindowAt(FakePage page) => new(page.Page, 1);

    private static async Task<EngineException> StaleAsync(Task read) =>
        await Assert.ThrowsAsync<EngineException>(() => read);

    [Fact]
    public async Task Answers_a_read_the_document_stayed_under_and_passes_on_its_own_failure()
    {
        var page = new FakePage();
        var generation = page.Page.Generation;
        Assert.Equal(
            "read",
            await ElectronLocate.InDocumentAsync(WindowAt(page), generation, () => Task.FromResult("read"))
        );
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ElectronLocate.InDocumentAsync<string>(WindowAt(page), generation, () =>
                Task.FromException<string>(new InvalidOperationException("its own"))
            )
        );
        Assert.Equal("its own", failure.Message);
    }

    [Fact]
    public async Task Makes_a_read_stale_when_the_document_changed_under_it_whether_it_answered_or_failed()
    {
        var page = new FakePage();
        Func<Task<T>> Navigate<T>(Func<Task<T>> outcome) =>
            () =>
            {
                page.Page.DocumentChanged();
                return outcome();
            };

        var answered = await StaleAsync(
            ElectronLocate.InDocumentAsync(
                WindowAt(page),
                page.Page.Generation,
                Navigate(() => Task.FromResult("mixed"))
            )
        );
        Assert.Equal(EngineErrorCodes.NodeStale, answered.Code);
        Assert.True(answered.Retryable);

        var failed = await StaleAsync(
            ElectronLocate.InDocumentAsync(
                WindowAt(page),
                page.Page.Generation,
                Navigate(() =>
                    Task.FromException<string>(new InvalidOperationException("Cannot find context with specified id"))
                )
            )
        );
        Assert.Equal(EngineErrorCodes.NodeStale, failed.Code);
    }
}
