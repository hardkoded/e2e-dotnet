// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.Windows;

/// <summary>Ported from <c>describe('inDocument')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.</summary>
public sealed class InDocumentTests
{
    /// <summary>A window over a page; upstream casts <c>{ page, serial: 1 }</c>.</summary>
    private static AppWindow WindowAt(PageTarget page) => new(page, 1);

    /// <summary>A page at generation 3: upstream's <c>{ generation: 3 }</c>, reached through the document changes that count it.</summary>
    private static PageTarget PageAtGeneration3()
    {
        var page = new FakePage().Page;
        for (var documents = 0; documents < 3; documents++)
        {
            page.DocumentChanged();
        }

        return page;
    }

    [Fact]
    public async Task Answers_a_read_the_document_stayed_under_and_passes_on_its_own_failure()
    {
        var page = PageAtGeneration3();
        Assert.Equal("read", await Locate.InDocumentAsync(WindowAt(page), 3, () => Task.FromResult("read")));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Locate.InDocumentAsync<string>(WindowAt(page), 3, () =>
                Task.FromException<string>(new InvalidOperationException("its own"))
            )
        );
        Assert.Equal("its own", failure.Message);
    }

    [Fact]
    public async Task Makes_a_read_stale_when_the_document_changed_under_it_whether_it_answered_or_failed()
    {
        var page = PageAtGeneration3();
        Func<Task<T>> Navigate<T>(Func<Task<T>> outcome) =>
            () =>
            {
                page.DocumentChanged();
                return outcome();
            };
        var answered = await Assert.ThrowsAsync<EngineException>(() =>
            Locate.InDocumentAsync(WindowAt(page), 3, Navigate(() => Task.FromResult("mixed")))
        );
        Assert.Equal(EngineErrorCodes.NodeStale, answered.Code);
        Assert.True(answered.Retryable);
        var failed = await Assert.ThrowsAsync<EngineException>(() =>
            Locate.InDocumentAsync(
                WindowAt(page),
                4,
                Navigate(() =>
                    Task.FromException<string>(new InvalidOperationException("Cannot find context with specified id"))
                )
            )
        );
        Assert.Equal(EngineErrorCodes.NodeStale, failed.Code);
    }
}
