// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace ArgentTestbed.Hello;

/// <summary>Ports <c>apps/argent-testbed/tests/hello.e2e.ts</c>, whose tests sit outside any <c>describe</c>. They run the SwiftUI HelloApp on an Argent Cloud simulator.</summary>
public sealed class HelloTests : ArgentTestbedTest
{
    [Test]
    public async Task Shows_the_greeting_form()
    {
        await Expect.That(Screen.GetByText("say hello")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("name")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Asks_for_a_name_when_the_field_is_empty()
    {
        await Screen.GetByTestId("greet").TapAsync();

        await Expect.That(Screen.GetByTestId("error")).ToHaveTextAsync("enter a name first.");
    }

    [Test]
    public async Task Greets_the_name_you_type()
    {
        await Screen.GetByTestId("name").FillAsync("Ada");
        await Screen.GetByTestId("greet").TapAsync();

        await Expect.That(Screen.GetByTestId("greeting")).ToHaveTextAsync("hello, Ada!");
    }
}
