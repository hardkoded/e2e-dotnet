// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

namespace E2E.NUnit;

/// <summary>
/// Defers a test's NUnit <c>[TearDown]</c> methods (its <c>afterEach</c>) to the close of a session the host keeps open
/// (<c>open_session {test}</c>), as upstream's standalone test does: the test opens on the screen its body ended on, and its teardown runs
/// at <c>close_session</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class SessionTeardownAttribute : Attribute, IWrapSetUpTearDown
{
    public TestCommand Wrap(TestCommand command) => new DeferredTeardownCommand(command);
}

/// <summary>The teardown one test deferred to its session's close (.NET-only: NUnit runs the test's own teardown chain).</summary>
internal sealed class DeferredTeardownState(
    object fixture,
    TestExecutionContext context,
    MethodInfo? testMethod,
    IReadOnlyList<IReadOnlyList<IMethodInfo>> levels
)
{
    public object Fixture { get; set; } = fixture;

    public TestExecutionContext Context { get; } = context;

    public MethodInfo? TestMethod { get; } = testMethod;

    /// <summary>The host binding the deferred teardown reads, captured while the test's turn was active.</summary>
    public E2EConfig? HostConfig { get; init; }

    public TargetConfig? HostTarget { get; init; }

    public ServiceValues? HostServices { get; init; }

    /// <summary>The teardown methods to run, level by level in their normal order (derived first); within a level, in execution order.</summary>
    public IReadOnlyList<IReadOnlyList<IMethodInfo>> Levels { get; } = levels;
}

/// <summary>The test whose teardown the host's session keeps for its close (.NET-only).</summary>
internal static class SessionTeardown
{
    private static readonly AsyncLocal<DeferredTeardownState?> CurrentState = new();

    public static DeferredTeardownState? Current
    {
        get => CurrentState.Value;
        set => CurrentState.Value = value;
    }
}

/// <summary>Wraps the whole test's command chain, replacing the teardown of the user's levels for the host to run at close.</summary>
internal sealed class DeferredTeardownCommand(TestCommand inner) : DelegatingTestCommand(inner)
{
    private static readonly FieldInfo InnerCommand = typeof(DelegatingTestCommand).GetField(
        "innerCommand",
        BindingFlags.Instance | BindingFlags.NonPublic
    ) ?? throw new MissingFieldException(typeof(DelegatingTestCommand).FullName, "innerCommand");

    private static readonly FieldInfo AfterTest = typeof(BeforeAndAfterTestCommand).GetField(
        "AfterTest",
        BindingFlags.Instance | BindingFlags.NonPublic
    ) ?? throw new MissingFieldException(typeof(BeforeAndAfterTestCommand).FullName, "AfterTest");

    private static readonly FieldInfo TearDownMethods = typeof(SetUpTearDownItem).GetField(
        "_tearDownMethods",
        BindingFlags.Instance | BindingFlags.NonPublic
    ) ?? throw new MissingFieldException(typeof(SetUpTearDownItem).FullName, "_tearDownMethods");

    private static readonly Action<TestExecutionContext> NoTeardown = _ => { };

    public override TestResult Execute(TestExecutionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var fixture = context.TestObject ?? context.CurrentTest.Fixture;
        if (fixture is not E2ETest)
        {
            return innerCommand.Execute(context);
        }

        var active = SessionHandover.IsActive;

        // Find the user levels' teardown items (everything but E2ETest's own [TearDown]). A host keeps the session open, so its teardown is
        // replaced with a no-op and run at close; otherwise each level runs in a poll scope of its own, as upstream's runHook does.
        var deferred = new List<(TestCommand Command, SetUpTearDownItem Item, object? Value)>();
        var wrapped = new List<(TestCommand Command, object? Value)>();
        for (
            TestCommand? command = innerCommand;
            command is not null;
            command = command is DelegatingTestCommand delegating
                    ? InnerCommand.GetValue(delegating) as TestCommand
                    : null
        )
        {
            if (command is not SetUpTearDownCommand || AfterTest.GetValue(command) is not Delegate after)
            {
                continue;
            }

            if (after.Target is not SetUpTearDownItem item)
            {
                continue;
            }

            var methods = (TearDownMethods.GetValue(item) as System.Collections.IList)?.Cast<IMethodInfo>().ToList()
                ?? [];
            if (methods.Count == 0 || IsFrameworkLevel(methods))
            {
                continue;
            }

            if (active)
            {
                deferred.Add((command, item, after));
                AfterTest.SetValue(command, NoTeardown);
            }
            else
            {
                wrapped.Add((command, after));
                AfterTest.SetValue(
                    command,
                    new Action<TestExecutionContext>(teardownContext =>
                    {
                        var polls = new PollScope("the afterEach hook");
                        try
                        {
                            PollScopes.RunInPollScope(polls, () =>
                            {
                                item.RunTearDown(teardownContext);
                                return 0;
                            });
                        }
                        catch
                        {
                            _ = polls.Close();
                            polls.SettleAsync().GetAwaiter().GetResult();
                            throw;
                        }

                        var notAwaited = polls.Close();
                        polls.SettleAsync().GetAwaiter().GetResult();
                        if (notAwaited is not null)
                        {
                            throw notAwaited;
                        }
                    })
                );
            }
        }

        if (!active)
        {
            try
            {
                return innerCommand.Execute(context);
            }
            finally
            {
                foreach (var (command, value) in wrapped)
                {
                    AfterTest.SetValue(command, value);
                }
            }
        }

        // Executed inner to outer: the levels derived to base, each level's methods in NUnit's reverse order.
        // A test with no derived [TearDown] has no levels: the state still lets the host's close check its app errors.
        var levels = deferred
            .AsEnumerable()
            .Reverse()
            .Select(pair =>
                (IReadOnlyList<IMethodInfo>)(
                    (TearDownMethods.GetValue(pair.Item) as System.Collections.IList)
                        ?.Cast<IMethodInfo>()
                        .Reverse()
                        .ToList()
                    ?? []
                )
            )
            .ToList();
        var previous = SessionTeardown.Current;
        SessionTeardown.Current = new DeferredTeardownState(
            fixture,
            context,
            context.CurrentTest.Method?.MethodInfo,
            levels
        )
        {
            HostConfig = SessionHandover.HostConfig,
            HostTarget = SessionHandover.HostTarget,
            HostServices = SessionHandover.HostServices,
        };
        try
        {
            return innerCommand.Execute(context);
        }
        finally
        {
            SessionTeardown.Current = previous;
            foreach (var (command, _, value) in deferred)
            {
                AfterTest.SetValue(command, value);
            }
        }
    }

    private static bool IsFrameworkLevel(IReadOnlyList<IMethodInfo> methods) =>
        methods.Any(method =>
            method.MethodInfo.DeclaringType == typeof(E2ETest)
            && string.Equals(method.Name, nameof(E2ETest.FinishE2ESessionAsync), StringComparison.Ordinal)
        );
}
