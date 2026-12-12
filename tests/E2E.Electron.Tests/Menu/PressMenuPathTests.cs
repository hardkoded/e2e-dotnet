// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.Menu;

/// <summary>Ported from <c>describe('pressMenuPath')</c> in upstream's <c>packages/electron/tests/unit/menu.test.ts</c>.</summary>
public sealed class PressMenuPathTests
{
    private static readonly RawMenuItem[] NoAutosave =
    [
        new(
            "File",
            true,
            false,
            Submenu:
            [
                new RawMenuItem("Open…", true, false, "Meta+O"),
                new RawMenuItem("Open Recent", true, false, Submenu: [new RawMenuItem("notes.txt", true, false)]),
                new RawMenuItem("Save", false, false, "Meta+S"),
            ]
        ),
    ];

    private sealed record Pressed(IReadOnlyList<string> Path, IReadOnlyList<IReadOnlyList<string>> Titles);

    /// <summary>
    /// A driver that answers each poll's menu reads from the next scripted menu bar and each press from a script, recording the
    /// presses. Port of upstream's <c>scripted</c> fake driver.
    /// </summary>
    private static FakeDesktopDriver Scripted(
        IReadOnlyList<IReadOnlyList<RawMenuItem>> reads,
        IReadOnlyList<Envelope<Nothing>> presses,
        List<Pressed> pressed,
        List<IReadOnlyList<string>> opened
    )
    {
        var read = 0;
        var driver = new FakeDesktopDriver();
        driver.MenuLevelHandler = request =>
        {
            opened.Add(request.Path);
            // A read of the menu bar's own items starts a new poll, on the next scripted tree.
            if (request.Path.Count == 0)
            {
                read++;
            }

            var tree = reads[Math.Max(0, Math.Min(read - 1, reads.Count - 1))];
            var level = MatchMenuPathTests.LevelOf(tree, request.Path);
            return Task.FromResult(
                level is null
                    ? Envelope<IReadOnlyList<RawMenuLevelItem>>.Failure(
                        new DriverError(
                            "ELEMENT_NOT_FOUND",
                            "no such menu",
                            new global::E2E.Desktop.Disposition("not_delivered")
                        )
                    )
                    : Envelope<IReadOnlyList<RawMenuLevelItem>>.Success(level)
            );
        };
        driver.MenuClickHandler = request =>
        {
            pressed.Add(new Pressed(request.Path, request.Titles));
            return Task.FromResult(
                presses.ElementAtOrDefault(pressed.Count - 1) ?? Envelope<Nothing>.Success(Nothing.Value)
            );
        };
        return driver;
    }

    private static global::E2E.Electron.Budget Budget(int timeoutMs = 2_000) =>
        new(
            OperationContext.Test with
            {
                Timeout = TimeSpan.FromMilliseconds(timeoutMs),
                RunId = "run",
                AttemptId = "attempt",
            },
            "menu.click"
        );

    private static Envelope<Nothing> Refused(string delivery) =>
        Envelope<Nothing>.Failure(
            new DriverError(
                "ACTION_FAILED",
                "\"File\" changed since it was read",
                new global::E2E.Desktop.Disposition(delivery)
            )
        );

    private static async Task<E2EException?> Failure(Func<Task> work)
    {
        try
        {
            await work();
            return null;
        }
        catch (E2EException error)
        {
            return error;
        }
    }

    [Fact]
    public async Task Reads_again_until_the_path_names_an_item_then_presses_it_with_the_titles_it_was_matched_on()
    {
        var pressed = new List<Pressed>();
        var opened = new List<IReadOnlyList<string>>();
        var driver = Scripted([NoAutosave, MenuItemsTests.Bar], [], pressed, opened);
        await global::E2E.Electron.Menu.PressMenuPathAsync(driver, Budget(), 1, ["File", new Regex("^Auto")]);
        var press = Assert.Single(pressed);
        Assert.Equal(["File", "Autosave"], press.Path);
        Assert.Equal(["Electron", "File"], press.Titles[0]);
        Assert.Equal(["Open…", "Open Recent", "Save", "Autosave"], press.Titles[1]);
        // Only the menus on the path are read, never Electron's or Open Recent's.
        Assert.Equal(4, opened.Count);
        Assert.Empty(opened[0]);
        Assert.Equal(["File"], opened[1]);
        Assert.Empty(opened[2]);
        Assert.Equal(["File"], opened[3]);
    }

    [Fact]
    public async Task Matches_the_path_again_on_a_new_read_when_the_driver_pressed_nothing_because_the_menu_changed()
    {
        var pressed = new List<Pressed>();
        var opened = new List<IReadOnlyList<string>>();
        var driver = Scripted([MenuItemsTests.Bar], [Refused("not_delivered")], pressed, opened);
        await global::E2E.Electron.Menu.PressMenuPathAsync(driver, Budget(), 1, ["File", "Autosave"]);
        Assert.Equal(2, pressed.Count);
    }

    [Fact]
    public async Task Stops_on_a_press_that_may_have_reached_the_app_a_path_one_read_matches_twice_and_one_that_never_matches()
    {
        var noPresses = new List<Pressed>();
        var noOpened = new List<IReadOnlyList<string>>();
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            (
                await Failure(() =>
                    global::E2E.Electron.Menu.PressMenuPathAsync(
                        Scripted([MenuItemsTests.Bar], [Refused("delivered_unverified")], noPresses, noOpened),
                        Budget(),
                        1,
                        ["File", "Autosave"]
                    )
                )
            )?.Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (
                await Failure(() =>
                    global::E2E.Electron.Menu.PressMenuPathAsync(
                        Scripted([MenuItemsTests.Bar], [], noPresses, noOpened),
                        Budget(),
                        1,
                        ["File", new Regex("^Open")]
                    )
                )
            )?.Code
        );
        var never = await Failure(() =>
            global::E2E.Electron.Menu.PressMenuPathAsync(
                Scripted([NoAutosave], [], noPresses, noOpened),
                Budget(300),
                1,
                ["File", "Autosave"]
            )
        );
        Assert.Equal("NOT_ACTIONABLE", never?.Code);
        Assert.Contains("has no item", never!.Message, StringComparison.Ordinal);
    }
}
