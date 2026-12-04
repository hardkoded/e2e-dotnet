// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.TUnit;

/// <summary>
/// Makes the tests of an <see cref="E2ETest"/> class a serial group, as upstream's <c>test.describe(..., { serial: true })</c>: the members
/// share one session, so the page state of one member is still there in the next. .NET-only shape (the port has no serial groups, the runner owns them):
/// TUnit builds one class instance for each test, so the session is kept for the class, and TUnit runs the members, so give them <c>[NotInParallel]</c>
/// and <c>[DependsOn]</c> to fix their sequence. After a member fails, the later members are skipped. The session starts with the first member,
/// commits the replay cache at the end of the group (TUnit's <c>[After(Class)]</c> hook), and is the first member's, so its title applies to all.
/// A member with data rows, a <c>[Retry]</c> member, and a <c>[Fixme]</c> member are refused (<c>COLLECTION_ERROR</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class SerialAttribute : Attribute;
