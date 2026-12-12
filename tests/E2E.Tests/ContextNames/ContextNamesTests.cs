// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ContextNames;

/// <summary>Upstream: packages/core/tests/unit/context-names.test.ts, describe('ContextNames').</summary>
public sealed class ContextNamesTests
{
    [Fact]
    public void GivesAFailedOpeningsCountBackSoTheNextContextOfTheNameTakesItsKey()
    {
        var names = new E2E.ContextNames();
        names.Take("buyer").Release();
        names.Take("buyer").GiveBack();
        Assert.Equal("buyer~2", names.Take("buyer").Key);
    }

    [Fact]
    public void KeepsARetrysKeyItsOwnWhenTheFailedOpeningItReplacedGivesItsCountBackAfterIt()
    {
        var names = new E2E.ContextNames();
        names.Take("buyer").Release();
        var failed = names.Take("buyer");

        // A failed opening frees the name before it gives the count back: a retry takes it in between.
        failed.Release();
        var retry = names.Take("buyer");
        failed.GiveBack();
        retry.Release();
        Assert.Equal("buyer~3", retry.Key);
        Assert.Equal("buyer~4", names.Take("buyer").Key);
    }

    [Fact]
    public void RefusesANameAnOpenContextHoldsWhateverItsCaseAndKeysItApartOnceThatOneClosed()
    {
        var names = new E2E.ContextNames();
        var open = names.Take("buyer");
        var refused = Assert.Throws<TestException>(() => names.Take("Buyer"));
        Assert.Matches("still open", refused.Message);
        open.Release();
        Assert.Equal("Buyer~2", names.Take("Buyer").Key);
    }
}
