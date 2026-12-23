// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Electron.Tests.ConsoleText;

/// <summary>Ported from <c>describe('consoleText')</c> in upstream's <c>packages/electron/tests/unit/console-text.test.ts</c>.</summary>
public sealed class ConsoleTextTests
{
    [Fact]
    public void Prints_a_symbol_as_V8_describes_it_since_the_protocol_sends_it_with_no_value()
    {
        var args = JsonSerializer.Deserialize<JsonElement[]>(
            """[{"type":"string","value":"id"},{"type":"symbol","description":"Symbol(session)","objectId":"1"}]"""
        )!;

        Assert.Equal("id Symbol(session)", ConsoleTexts.ConsoleText(args));
    }
}
