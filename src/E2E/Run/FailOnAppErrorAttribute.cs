// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Fails a test when the app threw an error nothing caught while it ran, in place of the config's and target's <c>failOnAppError</c>
/// (upstream's <c>failOnAppError</c> option of <c>test</c> and <c>describe</c>). The innermost one wins, and each member of a
/// <c>[Serial]</c> group keeps its own. With no argument it is on; <c>[FailOnAppError(false)]</c> turns it off for the test or class.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class FailOnAppErrorAttribute(bool value = true) : Attribute
{
    /// <summary>Whether the test fails on the app's uncaught errors.</summary>
    public bool Value { get; } = value;
}
