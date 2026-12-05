// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Runs a test, or every test in a class, only on targets of these platforms (upstream's <c>platforms</c> option of <c>test</c> and <c>describe</c>).
/// On any other target the test is skipped with the cause <c>platform-unavailable</c>. The closest one wins, and it is refused inside a
/// <c>[Serial]</c> class, as <see cref="TargetsAttribute"/> is.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class PlatformsAttribute(params string[] names) : Attribute
{
    /// <summary>The platform names as written; checked at collection.</summary>
    public IReadOnlyList<string> Names { get; } = names ?? [];
}
