// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Tests.DomConformance;

/// <summary>Serves each fixture page at <c>/&lt;index&gt;</c>, so every intake loads the same document from the same URL (upstream's <c>server.ts</c>).</summary>
public sealed class FixtureServer : IDisposable
{
    private readonly TinySite _site;

    private FixtureServer(TinySite site)
    {
        _site = site;
        Origin = site.Url.TrimEnd('/');
    }

    public string Origin { get; }

    public static async Task<FixtureServer> ServeAsync(IReadOnlyList<ConformancePage> pages) =>
        new(
            await TinySite.StartAsync(async context =>
            {
                var path = (context.Request.Url?.AbsolutePath ?? "").TrimStart('/');
                if (
                    !int.TryParse(
                        path,
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var index
                    )
                    || index < 0
                    || index >= pages.Count
                )
                {
                    context.Response.StatusCode = 404;
                    context.Response.Close();
                    return;
                }

                await TinySite.RespondAsync(
                    context,
                    $"""<!doctype html><html lang="en"><body>{pages[index].Html}</body></html>"""
                );
            })
        );

    public string UrlOf(int index) => $"{Origin}/{index}";

    public void Dispose() => _site.Dispose();
}
