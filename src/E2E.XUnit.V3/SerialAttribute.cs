// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.XUnit.V3;

/// <summary>
/// Makes the tests of an <see cref="E2ETest"/> class a serial group, as upstream's <c>test.describe(..., { serial: true })</c>: the members
/// share one session, so the page state of one member is still there in the next. .NET-only shape (the port has no serial groups, the runner owns them):
/// xUnit builds one class instance for each test, so the session is kept for the class and the members run one after another in the class's method
/// order (give the class a <c>[TestMethodOrderer]</c> to fix it). After a member fails, the later members are skipped. The session starts with the first member,
/// commits the replay cache at the end of the group (after the last member), and is the first member's,
/// so its title and <c>[Agent]</c> apply to all. The members are the <c>[Fact]</c> methods of the class: a <c>[Theory]</c> or
/// <c>[Fixme]</c> member is refused (<c>COLLECTION_ERROR</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class SerialAttribute : Attribute;
