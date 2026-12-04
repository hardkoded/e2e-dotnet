// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.FileBound;

/// <summary>The directory tree <c>file-bound.test.ts</c> builds once at module load. Upstream's module-level fixture.</summary>
public sealed class BoundFixture : IDisposable
{
    public BoundFixture()
    {
        Root = Directory.CreateTempSubdirectory("e2e-electron-bound-").FullName;
        App = Path.Combine(Root, "app");
        Directory.CreateDirectory(Path.Combine(App, "renderer"));
        File.WriteAllText(Path.Combine(App, "main.js"), "");
        File.WriteAllText(Path.Combine(App, "package.json"), "{}");
        Directory.CreateDirectory(Path.Combine(App, "out", "main"));
        File.WriteAllText(Path.Combine(App, "out", "main", "index.js"), "");

        // What a build that emits CommonJS from a module project writes beside its output.
        File.WriteAllText(Path.Combine(App, "out", "main", "package.json"), "{\"type\":\"commonjs\"}");
        File.WriteAllText(Path.Combine(App, "renderer", "index.html"), "");
        File.WriteAllText(Path.Combine(Root, "secret.txt"), "");
        Page = new Uri(Path.Combine(App, "renderer", "index.html")).AbsoluteUri;
    }

    public string Root { get; }

    public string App { get; }

    public string Page { get; }

    public static string FileUrl(string path) => new Uri(path).AbsoluteUri;

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
