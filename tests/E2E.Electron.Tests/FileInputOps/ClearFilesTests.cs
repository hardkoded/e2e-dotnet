// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.FileInputOps;

/// <summary>Ported from <c>describe('clearFiles')</c> in upstream's <c>packages/electron/tests/unit/file-input-ops.test.ts</c>.</summary>
public sealed class ClearFilesTests
{
    [Fact]
    public void Refuses_a_named_input_when_it_is_no_longer_in_the_document_keeps_its_files_and_fires_no_change_event()
    {
        var outcome = FileInputOpsPage.Run(
            """
            const files = [{ name: 'note.txt' }];
            input.files = files;
            let thrown = null;
            try { run(input, 'clearFiles', [true]); } catch (error) { thrown = error.message; }
            return { thrown, kept: input.files === files, fired };
            """
        )!;

        Assert.Equal("Node is detached: it is no longer in the document", outcome["thrown"]!.GetValue<string>());
        Assert.True(outcome["kept"]!.GetValue<bool>());
        Assert.Empty(outcome["fired"]!.AsArray());
    }
}
