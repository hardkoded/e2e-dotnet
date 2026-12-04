// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Realm;

/// <summary>
/// Stands for upstream's <c>collectModule</c> and the <c>test</c> registry in the realm tests (.NET-only: an assembly has no module to evaluate, so a test declares its groups,
/// hooks and tests here and gets the <see cref="ModuleRegistration"/> the collector would have produced).
/// </summary>
internal sealed class CollectedModule
{
    private readonly List<RegisteredTest> _tests = [];
    private readonly List<RegisteredHook> _hooks = [];
    private GroupNode? _group;

    /// <summary>The registration of what <paramref name="declare"/> registers.</summary>
    public static ModuleRegistration Collect(Action<CollectedModule> declare)
    {
        var module = new CollectedModule();
        declare(module);
        return new ModuleRegistration { Tests = module._tests, Hooks = module._hooks };
    }

    /// <summary><c>test.describe</c>.</summary>
    public void Describe(string title, Action body)
    {
        var outer = _group;
        _group = new GroupNode(title) { Parent = outer };
        try
        {
            body();
        }
        finally
        {
            _group = outer;
        }
    }

    /// <summary><c>test</c>.</summary>
    public void Test(string title, Func<Task>? body = null) =>
        _tests.Add(
            new RegisteredTest
            {
                Kind = "test",
                Title = title,
                TitlePath = [.. Registry.GroupTitles(_group), title],
                DeclarationIndex = _tests.Count + _hooks.Count,
                Group = _group,
                Fn = _ => body?.Invoke() ?? Task.CompletedTask,
            }
        );

    /// <summary><c>test.beforeAll</c>.</summary>
    public void BeforeAll(Func<Task> run) =>
        _hooks.Add(
            new SuiteHook
            {
                Kind = "beforeAll",
                Fn = _ => run(),
                Group = _group,
                DeclarationIndex = _tests.Count + _hooks.Count,
            }
        );

    /// <summary><c>test.afterAll</c>.</summary>
    public void AfterAll(Func<Task> run) =>
        _hooks.Add(
            new SuiteHook
            {
                Kind = "afterAll",
                Fn = _ => run(),
                Group = _group,
                DeclarationIndex = _tests.Count + _hooks.Count,
            }
        );

    /// <summary><c>test.beforeEach</c>.</summary>
    public void BeforeEach(Func<Task> run) =>
        _hooks.Add(
            new TestHook
            {
                Kind = "beforeEach",
                Fn = _ => run(),
                Group = _group,
                DeclarationIndex = _tests.Count + _hooks.Count,
            }
        );

    /// <summary><c>test.afterEach</c>.</summary>
    public void AfterEach(Func<Task> run) =>
        _hooks.Add(
            new TestHook
            {
                Kind = "afterEach",
                Fn = _ => run(),
                Group = _group,
                DeclarationIndex = _tests.Count + _hooks.Count,
            }
        );
}
