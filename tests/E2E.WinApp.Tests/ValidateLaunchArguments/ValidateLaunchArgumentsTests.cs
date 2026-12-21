// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.WinApp.Tests.ValidateLaunchArguments;

/// <summary>.NET-only: the list-content check core used to run for every engine, which upstream moved into its desktop and mobile engines; WinApp keeps it for the list it takes.</summary>
public sealed class ValidateLaunchArgumentsTests
{
    [Fact]
    public void Refuses_a_null_item_and_a_NUL_character_and_takes_an_ordinary_list()
    {
        Assert.NotNull(
            WinAppEngineAdapter.Validate(
                new WinAppApp { AppPath = "bin/App.exe", LaunchArguments = ["--profile", "test"] },
                null,
                false
            )
        );
        Assert.Equal(
            "app.launchArguments must be an array of strings; item 1 is null",
            Assert
                .Throws<ConfigurationException>(() =>
                    WinAppEngineAdapter.Validate(
                        new WinAppApp { AppPath = "bin/App.exe", LaunchArguments = ["-a", null!] },
                        null,
                        false
                    )
                )
                .Message
        );
        Assert.Equal(
            "app.launchArguments item 0 holds a NUL character",
            Assert
                .Throws<ConfigurationException>(() =>
                    WinAppEngineAdapter.Validate(
                        new WinAppApp { AppPath = "bin/App.exe", LaunchArguments = ["a\0b"] },
                        null,
                        false
                    )
                )
                .Message
        );
    }
}
