// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>.NET-only: the list-content check core used to run for every engine, which upstream moved into its desktop and mobile engines; Electron keeps it for the list it takes.</summary>
public sealed class CheckLaunchArgumentsTests
{
    [Fact]
    public void Refuses_a_null_item_and_a_NUL_character_and_takes_an_ordinary_list()
    {
        ElectronOptionsResolver.CheckLaunchArguments(["--flag", "value"]);
        ElectronOptionsResolver.CheckLaunchArguments(null);
        Assert.Equal(
            "app.launchArguments must be an array of strings; item 1 is null",
            Assert
                .Throws<ConfigurationException>(() => ElectronOptionsResolver.CheckLaunchArguments(["-a", null!]))
                .Message
        );
        Assert.Equal(
            "app.launchArguments item 1 holds a NUL character",
            Assert
                .Throws<ConfigurationException>(() => ElectronOptionsResolver.CheckLaunchArguments(["-a", "b\0"]))
                .Message
        );
    }
}
