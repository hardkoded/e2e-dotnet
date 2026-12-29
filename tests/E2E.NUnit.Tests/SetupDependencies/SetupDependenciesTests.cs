// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.NUnit.Tests.EngineContract;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.SetupDependencies;

/// <summary>
/// .NET-only: upstream's runner schedules a <c>test.setup</c> before each test that declares <c>{ session }</c> (#1244). Here the first test that restores
/// a session nobody saved runs the setup test that declares it, once per run, in NUnit and in xUnit alike.
/// </summary>
public sealed class SetupDependenciesTests
{
    [OneTimeTearDown]
    public void RemoveSessions() => SessionRun.Cleanup();

    [SetUp]
    public void Reset()
    {
        SessionRun.Cleanup();
        SessionFixtureBase.Spy = new StateSpyEngine();
        DependencySetupFixture.Runs = 0;
        BrokenSetupFixture.Runs = 0;
        AConsumerFixture.Seen = null;
    }

    [Test]
    public void A_test_that_restores_a_session_runs_the_setup_test_that_saves_it_once()
    {
        var results = NestedSessionRun.Run(
            nameof(AConsumerFixture.Consumes_the_dependency_session),
            nameof(AConsumerFixture.Consumes_the_dependency_session_again)
        );

        Assert.That(
            results[nameof(AConsumerFixture.Consumes_the_dependency_session)].ResultState.Status,
            Is.EqualTo(TestStatus.Passed),
            results[nameof(AConsumerFixture.Consumes_the_dependency_session)].Message
        );
        Assert.That(
            results[nameof(AConsumerFixture.Consumes_the_dependency_session_again)].ResultState.Status,
            Is.EqualTo(TestStatus.Passed),
            results[nameof(AConsumerFixture.Consumes_the_dependency_session_again)].Message
        );
        Assert.That(AConsumerFixture.Seen, Is.EqualTo("dependent"));
        Assert.That(DependencySetupFixture.Runs, Is.EqualTo(1));
    }

    [Test]
    public void A_test_that_restores_a_session_runs_the_setup_test_of_a_generic_class()
    {
        var results = NestedSessionRun.Run(nameof(GenericConsumerFixture.Consumes_the_generic_session));

        var result = results[nameof(GenericConsumerFixture.Consumes_the_generic_session)];
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Passed), result.Message);
        Assert.That(GenericConsumerFixture.Seen, Is.EqualTo(nameof(Int32)));
    }

    [Test]
    public void A_setup_test_of_a_class_closed_with_two_types_is_not_run_for_a_dependent()
    {
        var results = NestedSessionRun.Run(nameof(TwiceClosedConsumerFixture.Consumes_the_twice_closed_session));

        var result = results[nameof(TwiceClosedConsumerFixture.Consumes_the_twice_closed_session)];
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed), result.Message);
        Assert.That(result.Message, Does.Contain("session \"twice-closed\" was not produced"));
    }

    [Test]
    public void The_setup_test_does_not_run_again_when_the_run_reaches_it()
    {
        var results = NestedSessionRun.Run(
            nameof(AConsumerFixture.Consumes_the_dependency_session),
            "save the dependency session"
        );

        Assert.That(
            results[nameof(AConsumerFixture.Consumes_the_dependency_session)].ResultState.Status,
            Is.EqualTo(TestStatus.Passed),
            results[nameof(AConsumerFixture.Consumes_the_dependency_session)].Message
        );
        Assert.That(DependencySetupFixture.Runs, Is.EqualTo(1));
    }

    [Test]
    public void A_failed_setup_test_skips_each_dependent_without_running_again()
    {
        var results = NestedSessionRun.Run(
            nameof(BrokenSetupFixture.Consumes_the_broken_session),
            nameof(BrokenSetupFixture.Consumes_the_broken_session_again)
        );

        foreach (
            var name in new[]
            {
                nameof(BrokenSetupFixture.Consumes_the_broken_session),
                nameof(BrokenSetupFixture.Consumes_the_broken_session_again),
            }
        )
        {
            Assert.That(results[name].ResultState.Status, Is.EqualTo(TestStatus.Skipped));
            Assert.That(results[name].Message, Does.Contain("setup for session \"broken\" failed"));
        }

        Assert.That(BrokenSetupFixture.Runs, Is.EqualTo(1));
    }

    [Test]
    public void A_setup_test_whose_dispose_throws_skips_each_dependent_with_setup_failed()
    {
        var results = NestedSessionRun.Run(nameof(ThrowingDisposeSetupFixture.Consumes_the_throwing_dispose_session));

        var result = results[nameof(ThrowingDisposeSetupFixture.Consumes_the_throwing_dispose_session)];
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Skipped));
        Assert.That(result.Message, Does.Contain("setup for session \"throwing-dispose\" failed"));
        Assert.That(result.Message, Does.Not.Contain("dispose is down"));
    }
}
