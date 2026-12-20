// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.FileInputOps;

/// <summary>Ported from <c>describe('setFiles')</c> in upstream's <c>packages/electron/tests/unit/file-input-ops.test.ts</c>.</summary>
public sealed class SetFilesTests
{
    [Fact]
    public void Refuses_a_named_input_when_it_is_no_longer_in_the_document_gives_it_no_files_and_fires_no_change_event()
    {
        var outcome = FileInputOpsPage.Run(
            """
            const note = [{ name: 'note.txt', mimeType: 'text/plain', base64: btoa('note') }];
            let thrown = null;
            try { run(input, 'setFiles', [note, true]); } catch (error) { thrown = error.message; }
            return { thrown, files: input.files, fired };
            """
        )!;

        Assert.Equal("Node is detached: it is no longer in the document", outcome["thrown"]!.GetValue<string>());
        Assert.Null(outcome["files"]);
        Assert.Empty(outcome["fired"]!.AsArray());
    }
}
