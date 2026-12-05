// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Runs a test, or every test in a class, only on the config's targets of these names (upstream's <c>targets</c> option of <c>test</c> and
/// <c>describe</c>). On any other target the test is skipped with the cause <c>target-unavailable</c>. The closest one wins: the method, then the
/// class, then an enclosing or base class. An empty or repeated list, or a name the config does not declare, is a <c>COLLECTION_ERROR</c>, and so is
/// one on a test, or on a class, inside a <c>[Serial]</c> class: set it on the serial class or a class around it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class TargetsAttribute(params string[] names) : Attribute
{
    /// <summary>The target names as written; checked at collection, not here, so a bad list is a <c>COLLECTION_ERROR</c> of the run.</summary>
    public IReadOnlyList<string> Names { get; } = names ?? [];
}
