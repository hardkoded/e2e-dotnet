// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Decision.Tests.Text;

/// <summary><c>describe('withoutSentenceStop')</c> of <c>text.test.ts</c>.</summary>
public sealed class WithoutSentenceStopTests
{
    private static string WithoutSentenceStop(string instruction, string? parameters, string text) =>
        global::E2E.Decision.Text.WithoutSentenceStop(
            new ExecutorStep
            {
                Kind = ExecutorStepKind.Act,
                Instruction = instruction,
                Params = parameters is null
                    ? null
                    : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(parameters),
            },
            text
        );

    [Theory]
    [InlineData("the full stop that ends the goal", "Add a todo named Buy coffee.", "Buy coffee.", "Buy coffee")]
    [InlineData(
        "the full stop of a sentence inside the goal",
        "Add a todo named Buy coffee. Then open it.",
        "Buy coffee.",
        "Buy coffee"
    )]
    [InlineData("the full stop after a value that ends in a symbol", "Set the discount to 20%.", "20%.", "20%")]
    [InlineData(
        "the full stop after a value a longer one starts with",
        "Enter the username alex. Enter the email alex.smith@example.com.",
        "alex.",
        "alex"
    )]
    [InlineData(
        "a full stop the goal leaves outside the quotes",
        "Set the company name to \"Acme Inc\".",
        "Acme Inc.",
        "Acme Inc"
    )]
    [InlineData("the full stop after a domain with a one-letter name", "Set the website to X.com.", "X.com.", "X.com")]
    [InlineData("the full stop after a dotted name", "Log in as John.Doe.", "John.Doe.", "John.Doe")]
    [InlineData(
        "the full stop after an initial and a five-letter surname",
        "Log in as J.Smith.",
        "J.Smith.",
        "J.Smith"
    )]
    [InlineData(
        "the full stop after a value that contains the word dots",
        "Add a todo named Connect the dots.",
        "Connect the dots.",
        "Connect the dots"
    )]
    [InlineData(
        "the full stop after a value later in a sentence with a colon",
        "Fill the form: Name is Ada, City is Oslo.",
        "Oslo.",
        "Oslo"
    )]
    [InlineData("the full stop after the minutes of a time", "Set the time to 10:30.", "30.", "30")]
    [InlineData("the full stop after the minutes of a time with a full-width colon", "把时间设为10：30.", "30.", "30")]
    [InlineData(
        "the full stop after a value joined to another by a colon",
        "Log in with alice:secret.",
        "secret.",
        "secret"
    )]
    public void Drops_the_full_stop(string name, string instruction, string answer, string typed)
    {
        _ = name;
        Assert.Equal(typed, WithoutSentenceStop(instruction, null, answer));
    }

    [Theory]
    [InlineData(
        "a value quoted with it",
        "Type \"Done.\" into the note field, then check the note says Done.",
        null,
        "Done."
    )]
    [InlineData("a value the sentence goes on after", "Type approx. into the notes field.", null, "approx.")]
    [InlineData("an abbreviation", "Set the street to 123 Main St.", null, "123 Main St.")]
    [InlineData("spaced initials", "Set the initials to J. D.", null, "J. D.")]
    [InlineData("a dotted abbreviation that ends in an initial", "Set the degree field to Ph.D.", null, "Ph.D.")]
    [InlineData(
        "a dotted abbreviation that starts with an initial",
        "Set the degree field to D.Phil.",
        null,
        "D.Phil."
    )]
    [InlineData(
        "a sentence the goal gives after a colon",
        "Type the following sentence exactly: Your order has shipped.",
        null,
        "Your order has shipped."
    )]
    [InlineData("a value after a full-width colon, which takes no space", "在备注中输入：Done.", null, "Done.")]
    [InlineData("a value after a numbered label with a full-width colon", "在备注1：Done.", null, "Done.")]
    [InlineData("a number after a full-width colon", "在备注中输入：42.", null, "42.")]
    [InlineData("a full-width time the goal gives after a colon", "Type exactly: 10：30.", null, "10：30.")]
    [InlineData(
        "a domain the goal asks to end with a dot",
        "Set the domain to example.com. Keep the trailing dot.",
        null,
        "example.com."
    )]
    [InlineData(
        "the word period when the goal asks to keep the period",
        "Set the answer to period. Keep the period.",
        null,
        "period."
    )]
    [InlineData("a value the goal does not spell out", "Reply with a short greeting.", null, "Hello there.")]
    [InlineData(
        "a word the goal uses without a full stop",
        "Reply to the Thanks message with a short thank you",
        null,
        "Thanks."
    )]
    [InlineData(
        "a value a param supplies",
        "Fill the note from {form} and click Done.",
        """{"form":{"note":"Done."}}""",
        "Done."
    )]
    [InlineData("an ellipsis", "Set the status to Loading...", null, "Loading...")]
    public void Keeps_the_full_stop(string name, string instruction, string? parameters, string answer)
    {
        _ = name;
        Assert.Equal(answer, WithoutSentenceStop(instruction, parameters, answer));
    }
}
