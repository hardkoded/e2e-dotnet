// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>
/// What the integration tests of <c>launch.test.ts</c> read of a window and an image. .NET-only: upstream's tests repeat these as closures
/// inside each <c>it</c> and take PNGs apart with <c>@swc/anyformat-image</c>.
/// </summary>
internal static class Reading
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    /// <summary>The snapshot withheld pixels are asked of: a window that is the root and nothing else.</summary>
    public static EngineSnapshot WindowSnapshot { get; } =
        new(
            new SemanticNode(new NodeRef("window", "")) { Role = "document" },
            new ViewportSize { Width = 0, Height = 0 }
        );

    /// <summary>A page as a <c>data:</c> URL's text, the form <c>'data:text/html,' + JSON.stringify(encodeURIComponent(page))</c> gives a script.</summary>
    public static string DataUrl(string page) =>
        $"'data:text/html,' + {JsonSerializer.Serialize(Uri.EscapeDataString(page))}";

    /// <summary>An app whose one hidden window loads <paramref name="page"/>.</summary>
    public static string HiddenWindow(string page) =>
        $"app.whenReady().then(() => new BrowserWindow({{ show: false }}).loadURL({DataUrl(page)}));";

    public static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        yield return root;
        foreach (var child in root.Children ?? [])
        {
            foreach (var node in Walk(child))
            {
                yield return node;
            }
        }
    }

    public static ProjectionContext Projection(AppWindow window) => new("data-testid", [window]);

    public static OperationContext Operation(TimeSpan timeout) =>
        new(OperationOrigin.Test)
        {
            Timeout = timeout,
            RunId = "run",
            AttemptId = "attempt",
        };

    /// <summary>Upstream's <c>expect.poll(...).toBe(...)</c>: reads until it equals <paramref name="expected"/> or the timeout (5 s by default) ends.</summary>
    public static async Task PollAsync<T>(Func<Task<T>> read, T expected, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        T last = await read().ConfigureAwait(false);
        while (!EqualityComparer<T>.Default.Equals(last, expected) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50).ConfigureAwait(false);
            last = await read().ConfigureAwait(false);
        }

        Assert.Equal(expected, last);
    }

    /// <summary>A page function's JSON result as a <typeparamref name="T"/>.</summary>
    public static T? Json<T>(object? plain) =>
        plain is JsonElement element ? element.Deserialize<T>(s_json)
        : plain is T typed ? typed
        : default;

    /// <summary>A PNG's size, how many of its pixels are red, and the RGB at a point. Upstream's <c>inspect</c> and the red counts of its tests.</summary>
    public sealed class Image
    {
        private readonly RgbaImage _image;

        public Image(byte[] png) => _image = ImageOps.DecodePng(png);

        public int Width => _image.Width;

        public int Height => _image.Height;

        public int Red
        {
            get
            {
                var red = 0;
                for (var offset = 0; offset < _image.Data.Length; offset += 4)
                {
                    if (_image.Data[offset] > 200 && _image.Data[offset + 1] < 50)
                    {
                        red++;
                    }
                }

                return red;
            }
        }

        public int[] At(int x, int y)
        {
            var offset = (y * _image.Width + x) * 4;
            return [_image.Data[offset], _image.Data[offset + 1], _image.Data[offset + 2]];
        }
    }
}
