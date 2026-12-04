// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using InputKeys = E2E.Electron.Cdp.Input;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('hasKey')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class HasKeyTests
{
    [Fact]
    public void Knows_the_named_keys_and_the_characters_of_a_US_layout_and_no_others()
    {
        foreach (var key in new[] { "Enter", "Space", "F12", "ArrowUp", "a", "A", "$", " ", "ControlOrMeta" })
        {
            Assert.True(InputKeys.HasKey(key), key);
        }

        foreach (var key in new[] { "é", "ß", "€", "Nope" })
        {
            Assert.False(InputKeys.HasKey(key), key);
        }
    }
}
