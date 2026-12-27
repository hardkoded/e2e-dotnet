// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.AgentAct;

/// <summary>
/// A hand-rolled step executor for the tests, the C# shape of the object literals upstream's tests write:
/// <c>{ name, version, cache, model, judge, runStep }</c>.
/// </summary>
internal sealed class TestExecutor(string name, Func<StepExecutorContext, CancellationToken, Task<StepVerdict>> run)
    : IStepExecutor
{
    public string Name => name;

    public string? Version { get; init; }

    public ExecutorCache Cache { get; init; } = ExecutorCache.Inherit;

    public IAgentModel? Model { get; init; }

    public IAgentModel? Judge { get; init; }

    public bool Vision { get; init; }

    public bool Tools { get; init; }

    /// <summary>Upstream's <c>answer</c>: answers the judgment questions, when set.</summary>
    public Func<ExecutorQuestion, CancellationToken, Task<ExecutorAnswer>>? Answer { get; init; }

    /// <summary>Upstream's <c>extend</c>: the executor that follows an extension, when set.</summary>
    public Func<ExecutorExtension, IStepExecutor>? Extension { get; init; }

    public bool Answers => Answer is not null;

    public Task<ExecutorAnswer> AnswerAsync(ExecutorQuestion question, CancellationToken cancellationToken) =>
        (Answer ?? throw new NotSupportedException())(question, cancellationToken);

    public IStepExecutor? Extend(ExecutorExtension extension) => Extension?.Invoke(extension);

    public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken) =>
        run(context, cancellationToken);
}

internal static class ExecutorKit
{
    /// <summary>
    /// The home page of upstream's fixture app that the secret tests use: the counter, an Email and a Focus target field, and a
    /// Password field the engine masks. <paramref name="typed"/> reads what was typed into the password field.
    /// </summary>
    public static DocumentWorld WorldWithAPassword(Action<string> typed)
    {
        return new DocumentWorld().Map("/", page =>
        {
            var count = 0;
            var counter = page.Status("Counter");
            counter.Text = "0";
            page.Button("Increment", () =>
                counter.Text = (++count).ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            page.Textbox("Email");
            page.Textbox("Focus target");
            page.Roots.Add(
                new DocumentElement
                {
                    Role = "textbox",
                    Name = "Password",
                    Secure = true,
                    InputPurpose = "password",
                    OnFill = typed,
                }
            );
        });
    }

    /// <summary>A passed verdict, with the replay checks it proposes when recording (upstream's <c>verify</c>).</summary>
    public static StepVerdict Passed(string summary, params ReplayCheck[] verify) =>
        new(StepVerdictStatus.Passed, summary, Verify: verify.Length == 0 ? null : verify);

    /// <summary>Upstream's <c>{ role: 'status', name, check, expected }</c> check, the form most tests record.</summary>
    public static ReplayCheck StatusExact(string name, string expected) =>
        new()
        {
            Role = "status",
            Name = name,
            Check = "exact",
            Expected = expected,
        };

    /// <summary>Upstream's <c>{ role, name, check: 'visible' }</c> check.</summary>
    public static ReplayCheck StatusVisible(string name) =>
        new()
        {
            Role = "status",
            Name = name,
            Check = "visible",
        };

    public static StepVerdict Failed(string summary, string? code = null) =>
        new(StepVerdictStatus.Failed, summary, code);

    public static StepVerdict Blocked(string summary, string code) => new(StepVerdictStatus.Blocked, summary, code);

    /// <summary>
    /// Upstream's <c>nodeIdFor</c>: the id of the first node whose line reads as <paramref name="description"/>, such as
    /// <c>button "Increment"</c>. The id is the one the line starts with, after its <c>#</c>.
    /// </summary>
    public static ExecutorTarget TargetFor(string text, string description)
    {
        var match = Regex.Match(text, @"^\s*#(?<id>\S+) " + Regex.Escape(description), RegexOptions.Multiline);
        Assert.True(match.Success, "the screen lists no node reading " + description + ":\n" + text);
        return new ExecutorTarget(match.Groups["id"].Value);
    }
}
