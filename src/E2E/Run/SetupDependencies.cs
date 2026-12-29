// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Reflection;

namespace E2E;

/// <summary>
/// Runs the setup test that saves a session before the test that restores it, once per run. Upstream's runner schedules a
/// <c>test.setup(title, { sessions }, fn)</c> ahead of every test that declares <c>{ session: name }</c>, even when only the dependent is
/// selected. .NET-only: NUnit and xUnit own the test order and the selection, so the first test that needs a session nobody saved yet
/// runs the setup test itself, here, in the test framework's place. It builds the declaring class with its parameterless constructor and runs
/// the setup method inside a session of its own (the fixture's start, the method, the settle and the commit), not the framework's
/// <c>[SetUp]</c> and <c>[TearDown]</c> of the derived class. The setup test then does not run again when the framework reaches it. A
/// setup that failed ends each dependent with a <see cref="SetupFailedException"/> without running again: each adapter skips it
/// with <c>setup-failed</c> as upstream does.
/// </summary>
internal static class SetupDependencies
{
    private static readonly ConcurrentDictionary<string, Lazy<Task<bool>>> Runs = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, bool> Ran = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes sure the session <paramref name="name"/> is saved when the test class <paramref name="dependent"/> restores it, by running the
    /// one setup test of its assembly that declares it. Does nothing when the session is saved, or when no setup test, or more than one,
    /// declares it: the restore then fails with <c>SESSION_UNAVAILABLE</c> as before.
    /// </summary>
    public static async Task EnsureAsync(
        AttemptSessions plan,
        string name,
        Type dependent,
        Func<Type, IReadOnlyList<Type>> close,
        Func<E2EFixture, MethodInfo, CancellationToken, Task> run,
        CancellationToken cancellationToken
    )
    {
        if (plan.Store.Exists(name, plan.Identity))
        {
            return;
        }

        var declaring = Find(dependent.Assembly, name);
        if (declaring is not { } setup)
        {
            return;
        }

        // Discovery by reflection finds a generic class open. Only one the framework closes with a single type says which setup saves
        // the session; with several, or none, the restore fails as it does for two setup tests.
        if (setup.Type.IsGenericTypeDefinition)
        {
            if (close(setup.Type) is not [var closed])
            {
                return;
            }

            setup = (closed, (MethodInfo)closed.GetMemberWithSameMetadataDefinitionAs(setup.Method));
        }

        var key = plan.Identity.TargetId + "\0" + name;
        var lazy = Runs.GetOrAdd(key, _ => new Lazy<Task<bool>>(
            () => RunAsync(setup, run),
            LazyThreadSafetyMode.ExecutionAndPublication
        ));
        // A caller that is cancelled stops waiting; the run goes on for the others.
        var passed = await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);

        if (!passed)
        {
            throw new SetupFailedException(
                name,
                E2E.Internal.Ids.TestId(setup.Type.FullName!, [setup.Method.Name]),
                $"session \"{name}\" was not produced: its setup test {setup.Type.FullName}.{setup.Method.Name} failed"
            );
        }
    }

    /// <summary>Whether the setup test <paramref name="method"/> of <paramref name="type"/> already ran for a test that restores its session.</summary>
    public static bool HasRun(Type type, string? method) => method is not null && Ran.ContainsKey(KeyOf(type, method));

    /// <summary>Forgets what ran, when the run's sessions go.</summary>
    public static void Reset()
    {
        Runs.Clear();
        Ran.Clear();
    }

    private static string KeyOf(Type type, string method) => type.FullName + "." + method;

    private static (Type Type, MethodInfo Method)? Find(Assembly assembly, string name)
    {
        (Type, MethodInfo)? found = null;
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = [.. ex.Types.OfType<Type>()];
        }

        foreach (
            var type in types.Where(type =>
                type is { IsAbstract: false, IsClass: true } && typeof(E2EFixture).IsAssignableFrom(type)
            )
        )
        {
            foreach (
                var method in type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                if (SessionAttributes.Saves(method) is { } saves && saves.Contains(name, StringComparer.Ordinal))
                {
                    if (found is not null)
                    {
                        return null;
                    }

                    found = (type, method);
                }
            }
        }

        return found;
    }

    private static async Task<bool> RunAsync(
        (Type Type, MethodInfo Method) setup,
        Func<E2EFixture, MethodInfo, CancellationToken, Task> run
    )
    {
        if (setup.Type.GetConstructor(Type.EmptyTypes) is null)
        {
            return false;
        }

        // The run belongs to every dependent, so no one test's token drives it: the setup is bounded by its own timeouts.
        var fixture = (E2EFixture)Activator.CreateInstance(setup.Type)!;
        var passed = false;
        OffTargetException? offTarget = null;
#pragma warning disable CA1031 // The setup's failure is reported when the framework runs it; each dependent fails with SESSION_UNAVAILABLE.
        try
        {
            await run(fixture, setup.Method, CancellationToken.None).ConfigureAwait(false);
            passed = true;
        }
        catch (OffTargetException ex)
        {
            offTarget = ex;
        }
        catch (Exception)
        {
            passed = false;
        }

        // A dispose that throws folds into the unsuccessful setup, so a dependent fails with SESSION_UNAVAILABLE and not the dispose error.
        try
        {
            switch (fixture)
            {
                case IAsyncDisposable asyncDisposable:
                    await asyncDisposable.DisposeAsync().ConfigureAwait(false);
                    break;
                case IDisposable disposable:
                    disposable.Dispose();
                    break;
            }
        }
        catch (Exception)
        {
            passed = false;
        }
#pragma warning restore CA1031

        // Upstream refuses a setup test a session consumer needs on a target it cannot run on.
        if (offTarget is not null)
        {
            var id = E2E.Internal.Ids.TestId(E2EFixture.TestFileOf(setup.Type)!, [setup.Method.Name]);
            throw new ConfigurationException(
                "COLLECTION_ERROR",
                $"setup test {id} is required by a session consumer but cannot run on target \"{offTarget.TargetName}\": {offTarget.Skip.Reason}"
            );
        }

        // Only a setup that saved and cleaned up is skipped later; a failed one runs again when the framework reaches it, so its failure is reported.
        if (passed)
        {
            Ran[KeyOf(setup.Type, setup.Method.Name)] = true;
        }

        return passed;
    }
}
