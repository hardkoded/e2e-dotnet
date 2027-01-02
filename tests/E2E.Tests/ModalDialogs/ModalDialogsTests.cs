// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ModalDialogs;

/// <summary>
/// The test of upstream's <c>modal-dialogs.test.ts</c> outside any describe (e2e-inc/e2e#3954): dialogs opened while the page was
/// paused keep the order they opened in, and later openings rank above them, also before the replay.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ModalDialogsTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Numbers_dialogs_opened_while_the_page_was_paused_in_the_order_they_opened_and_later_openings_above_them_before_the_replay()
    {
        var numbers = await ModalDialogsHarness.RunAsync<int?[]>(
            chromium,
            """
            ({ KEY, newDialogClass, isolatedReader }) => {
              const Dialog = newDialogClass();
              const { isolated, visualViewport, install, replay } = isolatedReader({ HTMLDialogElement: Dialog });
              visualViewport.paused = true;
              install();
              const first = new Dialog();
              const second = new Dialog();
              first.showModal();
              second.showModal();
              first.showModal();
              visualViewport.paused = false;
              const third = new Dialog();
              third.showModal();
              replay();
              const order = Reflect.get(isolated, KEY);
              const opened = [order.get(first), order.get(second), order.get(third)];
              first.close();
              first.openByCommand();
              return [...opened, order.get(first)];
            }
            """
        );
        Assert.Equal([1, 2, 3, 4], numbers);
    }
}
