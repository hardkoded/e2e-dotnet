// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.Crosscheck;
using E2E.Tests.DomConformance;

namespace E2E.Tests.Goldens;

/// <summary>
/// One intake's session on the fixture pages, with each page's read and locator matches kept as the tests of an intake ask for them
/// (upstream's <c>describe(intake.name)</c> state of <c>goldens.test.ts</c>: <c>read</c>, <c>seen</c>, <c>pages</c>, <c>located</c>,
/// <c>locatedPages</c>). .NET-only: xUnit builds a test class per test and runs them in no order, so each page is read on first use,
/// and the reference's read of a page, which upstream takes from its earlier test, is read here by a fixture of the reference of its own.
/// </summary>
public abstract class IntakeFixture(IIntake intake) : IAsyncLifetime
{
    private readonly ConcurrentDictionary<int, Lazy<Task<Normalized>>> _read = new();
    private readonly ConcurrentDictionary<int, Lazy<Task<IReadOnlyList<string>>>> _matches = new();
    private FixtureServer? _server;
    private IIntakeSession? _session;
    private IntakeFixture? _reference;

    public IIntake Intake { get; } = intake;

    /// <summary>The first intake is the reference: its semantics are the golden files, and every other intake is compared with it.</summary>
    public bool IsReference => Intake == Intakes.Reference;

    /// <summary>Whether <c>E2E_DOM_INTAKES</c> leaves this intake's tests to run.</summary>
    public bool Selected => GoldenFiles.IsSelected(Intake);

    public string Origin => _server!.Origin;

    private IntakeFixture ReferenceSide => _reference ?? this;

    public async Task InitializeAsync()
    {
        GoldenFiles.CheckSelected();
        if (!Selected)
        {
            return;
        }

        try
        {
            // On Linux the boxes follow the host's fonts, so an intake reads its pages under the committed fontconfig that
            // resolves every family to DejaVu (DomConformance/fonts.conf, #3456): the boxes file is then the same on a
            // developer's host and in CI, whose fonts-dejavu-core package the file's one directory names. .NET-only:
            // upstream records its boxes on a Mac, where Chromium does not read fontconfig. An explicit
            // FONTCONFIG_FILE from the caller wins.
            if (
                OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FONTCONFIG_FILE"))
            )
            {
                var fonts = Path.Combine(GoldenFiles.Root, "fonts.conf");
                if (File.Exists(fonts))
                {
                    Environment.SetEnvironmentVariable("FONTCONFIG_FILE", fonts);
                }
            }

            await E2E.Engine.WebEngineAdapter.EnsureChromiumAsync(headed: false, CancellationToken.None);
            _server = await FixtureServer.ServeAsync(DomConformanceFixtures.Pages);
            _session = await Intake.OpenAsync(_server.Origin);
            if (!IsReference)
            {
                var reference = new ReferenceIntakeFixture();
                await reference.InitializeAsync();
                _reference = reference;
            }
        }
        catch
        {
            // xUnit does not call DisposeAsync when InitializeAsync throws.
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (_reference is not null)
            {
                await _reference.DisposeAsync();
            }
        }
        finally
        {
            try
            {
                if (_session is not null)
                {
                    await _session.DisposeAsync();
                }
            }
            finally
            {
                _server?.Dispose();
            }
        }
    }

    /// <summary>The page as the intake read it: the page is read twice, which must give the same numbers.</summary>
    public async Task<Normalized> ReadAsync(int index)
    {
        var read = _read.GetOrAdd(index, Read);
        try
        {
            return await read.Value;
        }
        catch
        {
            // A failed read is not kept: the next test of the page reads it again.
            _read.TryRemove(KeyValuePair.Create(index, read));
            throw;
        }
    }

    private Lazy<Task<Normalized>> Read(int index) =>
        new(async () =>
        {
            var page = DomConformanceFixtures.Pages[index];
            var first = Normalize.Run(await ObserveAsync(index), Origin);
            var again = Normalize.Run(await ObserveAsync(index), Origin);
            Assert.True(
                Normalize.Serialize(again.Semantics) == Normalize.Serialize(first.Semantics)
                    && Normalize.SerializePages([KeyValuePair.Create(page.Name, again.Boxes)])
                        == Normalize.SerializePages([KeyValuePair.Create(page.Name, first.Boxes)]),
                $"the page read differently the second time it loaded: {page.Name}"
            );
            return first;
        });

    private async Task<IntakeObservation> ObserveAsync(int index)
    {
        var observation = await _session!.ReadAsync(_server!.UrlOf(index));
        // Each intake listens for the engine's read at a private seam; a renamed call would otherwise look like a reader that answers nothing.
        if (observation.Documents.Count == 0)
        {
            throw new InvalidOperationException(
                $"the {Intake.Name} intake saw no document of the read: it no longer listens where the engine reads"
            );
        }

        return observation;
    }

    /// <summary>The reference's read of the page, which the other intakes are compared with.</summary>
    public Task<Normalized> ReferenceReadAsync(int index) => ReferenceSide.ReadAsync(index);

    /// <summary>Every page's read, by name, in fixture order.</summary>
    public async Task<List<KeyValuePair<string, Normalized>>> ReadAllAsync()
    {
        var all = new List<KeyValuePair<string, Normalized>>();
        for (var index = 0; index < DomConformanceFixtures.Pages.Count; index++)
        {
            all.Add(KeyValuePair.Create(DomConformanceFixtures.Pages[index].Name, await ReadAsync(index)));
        }

        return all;
    }

    /// <summary>
    /// The queries of the page and what each resolves to, in the order <see cref="Queries.QueriesOf"/> returns them. Keep the engine's
    /// match order because <c>first()</c> and <c>nth()</c> depend on it. A node with the same role and name as another is told apart by
    /// its test id, else by its place among them in the engine's own tree, found by its box: one engine reads a page's boxes the same every time.
    /// </summary>
    public async Task<IReadOnlyList<string>> MatchesAsync(int index)
    {
        var matches = _matches.GetOrAdd(index, Match);
        try
        {
            return await matches.Value;
        }
        catch
        {
            _matches.TryRemove(KeyValuePair.Create(index, matches));
            throw;
        }
    }

    /// <summary>The reference's matches of the page's queries, which the other intakes are compared with.</summary>
    public Task<IReadOnlyList<string>> ReferenceMatchesAsync(int index) => ReferenceSide.MatchesAsync(index);

    public async Task<List<Query>> QueriesAsync(int index) =>
        Queries.QueriesOf(
            (await ReferenceReadAsync(index)).Semantics,
            DomConformanceFixtures.Pages[index].Labels ?? []
        );

    private Lazy<Task<IReadOnlyList<string>>> Match(int index) =>
        new(async () =>
        {
            var queries = await QueriesAsync(index);
            var own = await ReadAsync(index);
            var resolved = await _session!.LocateAsync(
                _server!.UrlOf(index),
                [.. queries.Select(query => query.Expression)]
            );

            string Identify(SemanticNode node)
            {
                var label = Normalize.LabelOf(node);
                if (node.TestId is not null)
                {
                    return $"{label} #{node.TestId}";
                }

                var twins = own.Boxes.Tree.Where(boxes => boxes["node"]?.GetValue<string>() == label).ToList();
                if (twins.Count < 2)
                {
                    return label;
                }

                var rect = node.Rect is null ? "null" : Normalize.Stringify((object)node.Rect);
                var at = twins.FindIndex(boxes => Normalize.Stringify(boxes["rect"]) == rect);
                return $"{label} ({(at == -1 ? "?" : (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))} of {twins.Count})";
            }

            return (IReadOnlyList<string>)
                [
                    .. resolved.Select(nodes =>
                        nodes.Count == 0 ? "no match" : string.Join(", ", nodes.Select(Identify))
                    ),
                ];
        });

    private sealed class ReferenceIntakeFixture() : IntakeFixture(Intakes.Reference);
}

/// <summary>The reference intake's fixture (the web engine's).</summary>
public sealed class WebFixture() : IntakeFixture(Intakes.Reference);

/// <summary>The Electron intake's fixture.</summary>
public sealed class ElectronFixture() : IntakeFixture(Intakes.Electron);
