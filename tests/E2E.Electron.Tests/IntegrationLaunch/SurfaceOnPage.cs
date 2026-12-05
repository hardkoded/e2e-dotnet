// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using AppWindows = E2E.Electron.Windows;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>
/// Upstream's <c>surfaceOn</c> in <c>launch.test.ts</c>: a surface on an app whose one hidden window shows a page, with a way to find a node
/// by role and name. .NET-only name and form: C# has no free functions, and the surface takes the app through a constructor.
/// </summary>
internal sealed class SurfaceOnPage
{
    private SurfaceOnPage(ElectronSurface surface, AppWindows windows, OperationContext operation)
    {
        Surface = surface;
        Windows = windows;
        Operation = operation;
    }

    public ElectronSurface Surface { get; }

    public AppWindows Windows { get; }

    public OperationContext Operation { get; }

    public static async Task<SurfaceOnPage> OpenAsync(LaunchApp apps, string page)
    {
        var launched = apps.AppWith(Reading.HiddenWindow(page));
        await launched.LaunchAsync();
        var surface = new ElectronSurface(
            ElectronOptionsResolver.Resolve(null),
            launched.App,
            launched.Windows,
            launched.Dialogs
        );
        return new SurfaceOnPage(surface, launched.Windows, Reading.Operation(TimeSpan.FromSeconds(3)));
    }

    public async Task<SemanticNode> NamedAsync(string role, string name) =>
        (
            await Surface.LocateAsync(
                LocatorExpression.ForRole(role, TextMatch.FromString(name), new RoleOptions()),
                Operation
            )
        )[0];

    public async Task<SemanticNode> TextAsync(string value) =>
        (
            await Surface.LocateAsync(
                LocatorExpression.For("text", TextMatch.FromString(value), new TextMatchOptions(), "value"),
                Operation
            )
        )[0];

    public async Task<SemanticNode> ByTestIdAsync(string value) =>
        (
            await Surface.LocateAsync(
                LocatorExpression.For("testid", TextMatch.FromString(value), new TextMatchOptions(), "value"),
                Operation
            )
        )[0];

    public Task PerformAsync(SemanticNode node, LocatorAction action) =>
        Surface.PerformAsync(node.Ref, action, Operation);

    /// <summary>Upstream's <c>.rejects.toMatchObject({ code, message: expect.stringMatching(...) })</c>.</summary>
    public async Task RejectsAsync(SemanticNode node, LocatorAction action, string code, string messagePattern)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => PerformAsync(node, action));
        Assert.Equal(code, error.Code);
        Assert.Matches(messagePattern, error.Message);
    }
}
