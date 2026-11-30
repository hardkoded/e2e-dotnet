// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Revyl;
using E2E.Revyl.Mobile;

namespace E2E.Revyl.Mobile.Tests.Entries;

/// <summary>
/// Ports <c>packages/revyl/tests/unit/entries.test.ts</c>. Each entry references only its own engine: upstream's <c>./web</c> entry is
/// <c>E2E.Revyl</c> and its root entry is <c>E2E.Revyl.Mobile</c>, so a project with one engine installed restores the package it uses.
/// Upstream follows the relative imports of <c>src</c> and reads the packages named in them; the port reads the assembly references.
/// </summary>
public sealed class EntriesTests
{
    private static HashSet<string> ReferencedBy(Type type) =>
        type.Assembly.GetReferencedAssemblies().Select(static name => name.Name!).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Partial_Keeps_the_root_entry_off_E2E_Web()
    {
        // The port has no E2E.Web assembly: the web engine is part of E2E, which every package references. Only the engine is checked.
        var referenced = ReferencedBy(typeof(RevylDevices));

        Assert.Contains("E2E.Mobile", referenced);
    }

    [Fact]
    public void Keeps_the_web_entry_off_E2E_Mobile_and_agent_device()
    {
        var referenced = ReferencedBy(typeof(RevylBrowsers));

        Assert.Contains("E2E", referenced);
        Assert.DoesNotContain("E2E.Mobile", referenced);
        Assert.DoesNotContain(referenced, static name =>
            name.Contains("agent-device", StringComparison.OrdinalIgnoreCase)
        );
    }
}
