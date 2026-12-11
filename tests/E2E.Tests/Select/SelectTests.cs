// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using static E2E.Tests.Select.SelectKit;

namespace E2E.Tests.Select;

/// <summary>
/// The fixme <c>it</c>s of upstream's <c>describe('select')</c> (<c>tests/unit/select.test.ts</c>). The collection is the host's discovery
/// (<c>HostTestFilters.Collect</c>) of tests as the adapters find them, where upstream collects <c>test()</c> calls with <c>collectModule</c>:
/// <c>test.fixme(title, fn)</c> is a test marked <c>[Fixme]</c>, a skip option is <c>[Ignore]</c> (a <c>SkipReason</c>).
/// </summary>
public sealed class SelectTests
{
    private static DiscoveredTest Found(string title, string? skipReason = null, bool fixme = false) =>
        new(title, "E2E.Tests.Select", "Fixtures", title, [], skipReason, fixme);

    private static Collection Collected(params DiscoveredTest[] tests) => HostTestFilters.Collect(tests, [], [], out _);

    // Partial: the skipped group is a test whose reason is given as the host's discovery resolves it (a class [Ignore] is a SkipReason),
    // so the precedence of a group's skip over a fixme member is checked in NUnit's own discovery, not here.
    [Fact]
    public void Partial_Gives_a_test_fixme_registration_the_cause_fixme_and_a_skip_option_reading_fixme_the_cause_explicit()
    {
        var col = Collected(
            Found("runs"),
            Found("registered", "fixme", fixme: true),
            Found("by option", "fixme"),
            Found("inside a skipped group", "fixme", fixme: true),
            Found("plain member", "tracked in #42")
        );
        var skips = Selector
            .Select(col, ConfigOf(), new SelectionFilters())
            .Pairs.Select(pair => (pair.Test.Title, pair.Disposition, pair.Skip))
            .ToArray();
        Assert.Equal(
            [
                ("runs", Disposition.Run, null),
                ("registered", Disposition.Skip, new SkipInfo("fixme", "fixme")),
                ("by option", Disposition.Skip, new SkipInfo("explicit", "fixme")),
                ("inside a skipped group", Disposition.Skip, new SkipInfo("fixme", "fixme")),
                ("plain member", Disposition.Skip, new SkipInfo("explicit", "tracked in #42")),
            ],
            skips
        );
    }

    [Fact]
    public void Errors_on_zero_runnable_ordinary_pairs_unless_passWithNoTests()
    {
        var col = Collected(Found("skipped", "skipped"));
        var error = Assert.Throws<ConfigurationException>(() =>
            Selector.Select(col, ConfigOf(), new SelectionFilters())
        );
        Assert.Equal(
            "1 tests were collected but none is runnable: 1 skipped explicitly; pass --pass-with-no-tests to allow this",
            error.Message
        );
        Selector.Select(col, ConfigOf(), new SelectionFilters(), passWithNoTests: true);
        var fixme = Collected(Found("not yet", "fixme", fixme: true));
        error = Assert.Throws<ConfigurationException>(() => Selector.Select(fixme, ConfigOf(), new SelectionFilters()));
        Assert.Equal(
            "1 tests were collected but none is runnable: 1 marked fixme; pass --pass-with-no-tests to allow this",
            error.Message
        );
    }

    /// <summary>
    /// Partial: a <c>Decl</c> holds the resolved list, so the layers of a <c>describe</c> and the test (innermost wins) are not resolved here; the
    /// port has no collector to resolve them (tracked in #2883). A grep pattern prints as its source (<c>panel</c>), not as a JavaScript literal (<c>/panel/</c>).
    /// </summary>
    [Fact]
    public void Partial_Runs_a_test_only_on_the_targets_its_targets_option_names_innermost_winning()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("clean only") { Targets = ["clean"] },
            new Decl("panel") { Describe = ["devtools"], Targets = ["devtools"] },
            new Decl("both") { Describe = ["devtools"], Targets = ["devtools", "clean"] },
            new Decl("everywhere")
        );
        var cfg = ConfigOf(targets: [Web("devtools", StateEngine), Web("clean", StateEngine)]);
        var selection = Selector.Select(col, cfg, new SelectionFilters());
        Assert.Equal(
            [
                ("devtools", "clean only", Disposition.Filtered, "target-unavailable"),
                ("devtools", "panel", Disposition.Run, null),
                ("devtools", "both", Disposition.Run, null),
                ("devtools", "everywhere", Disposition.Run, null),
                ("clean", "clean only", Disposition.Run, null),
                ("clean", "panel", Disposition.Filtered, "target-unavailable"),
                ("clean", "both", Disposition.Run, null),
                ("clean", "everywhere", Disposition.Run, null),
            ],
            selection.Pairs.Select(pair => (pair.Target.Name, pair.Test.Title, pair.Disposition, pair.Skip?.Cause))
        );
        Assert.Equal("test declares targets [clean]", selection.Pairs[0].Skip?.Reason);

        // A test scoped to a target `--target` left out of the run is valid, and nothing runs.
        var error = Assert.Throws<ConfigurationException>(() =>
            Selector.Select(col, cfg, new SelectionFilters { TargetIds = ["clean"], Grep = [new Regex("panel")] })
        );
        Assert.Contains(
            "4 tests were collected but none is runnable: 3 have titles matching none of panel, 1 declare targets other than clean;",
            error.Message
        );
    }

    [Fact]
    public void Runs_a_test_with_targets_and_platforms_only_where_both_match()
    {
        var col = CollectionOf("tests/a.e2e.ts", new Decl("both") { Targets = ["web", "phone"], Platforms = ["ios"] });
        var cfg = ConfigOf(targets: [Web("web"), Web("phone", platform: "ios"), Web("tablet", platform: "ios")]);
        Assert.Equal(
            [
                ("web", Disposition.Filtered, "platform-unavailable"),
                ("phone", Disposition.Run, null),
                ("tablet", Disposition.Filtered, "target-unavailable"),
            ],
            Selector
                .Select(col, cfg, new SelectionFilters())
                .Pairs.Select(pair => (pair.Target.Name, pair.Disposition, pair.Skip?.Cause))
        );
    }

    [Fact]
    public void Keeps_the_reason_of_a_long_targets_list_inside_the_report_limit()
    {
        var names = Enumerable.Range(0, 400).Select(index => $"target-{index:D3}-{new string('x', 20)}").ToArray();
        var col = CollectionOf("tests/a.e2e.ts", new Decl("most") { Targets = [.. names.Skip(1)] });
        var cfg = ConfigOf(targets: [.. names.Select(name => Web(name))]);
        var reason = Selector.Select(col, cfg, new SelectionFilters()).Pairs[0].Skip!.Reason;
        Assert.StartsWith($"test declares targets [{names[1]}, {names[2]}", reason, StringComparison.Ordinal);
        Assert.Equal(8192, Encoding.UTF8.GetByteCount(reason));
    }

    // The collection is the host's discovery of tests as the adapters find them, so the targets option is a [Targets] attribute (TestTargetOptions.Of, which
    // every adapter calls) and a describe is a class. The file of the message is the one the host guesses for the class, not upstream's tests/a.e2e.ts.
    [Fact]
    public void Rejects_a_targets_option_naming_a_target_the_config_does_not_declare()
    {
        var found = Discover(typeof(TypoFixture), nameof(TypoFixture.Typo));
        var error = Assert.Throws<ConfigurationException>(() =>
            HostTestFilters.Collect([found], [], [], out _, ["web"])
        );
        Assert.Equal("COLLECTION_ERROR", error.Code);
        Assert.Matches(
            @"^test ""Typo"" in .+ names target ""wbe"", which targets does not define; configured: web; did you mean ""web""\?$",
            error.Message
        );
    }

    // Partial: a targets option that is not a list (targets: 'web') cannot be written: [Targets] takes a string array.
    [Fact]
    public void Partial_Rejects_a_targets_option_that_is_not_a_list_of_distinct_names()
    {
        static string Refused(Type fixture, string method)
        {
            var scope = TestTargetOptions.Of(fixture, fixture.GetMethod(method), type =>
                type.IsDefined(typeof(SerialMarkerAttribute), false)
            );
            return scope.Error ?? throw new InvalidOperationException("not refused: " + fixture.Name);
        }

        Assert.Contains("targets must be a non-empty list of target names", Refused(typeof(EmptyTargets), "X"));
        Assert.Contains("targets lists each name once", Refused(typeof(RepeatedTargets), "X"));
        Assert.Contains(
            "test option \"targets\" cannot be overridden inside a serial group",
            Refused(typeof(TargetsOnSerialTest), "X")
        );
        Assert.Contains(
            "describe option \"targets\" cannot be set inside a serial group",
            Refused(typeof(TargetsOnSerialTest.Inner), "X")
        );
        Assert.Contains(
            "describe option \"sessions\" cannot be set inside a serial group",
            Refused(typeof(SessionsOnSerialTest.Inner), "X")
        );
        Assert.Null(
            TestTargetOptions
                .Of(typeof(SessionsOnSerialTest), typeof(SessionsOnSerialTest).GetMethod("X"), IsSerial)
                .Error
        );
    }

    // Partial: a sessions option that is not a list (sessions: 'reviewer') cannot be written: [E2ESessions] takes a string array.
    [Fact]
    public void Partial_Rejects_a_sessions_option_that_is_not_a_list_of_distinct_session_names()
    {
        static string Refused(Type fixture) =>
            TestTargetOptions.Of(fixture, fixture.GetMethod("X"), IsSerial).Error
            ?? throw new InvalidOperationException("not refused: " + fixture.Name);

        Assert.Contains(
            "every entry of sessions must be the name of a session a setup test saves",
            Refused(typeof(SessionWithSpace))
        );
        Assert.Contains("sessions lists each name once", Refused(typeof(RepeatedSessions)));
        Assert.StartsWith("describe options: every entry of sessions", Refused(typeof(EmptySessionNameOnClass)));
    }

    private static bool IsSerial(Type type) => type.IsDefined(typeof(SerialMarkerAttribute), false);

    private sealed class SessionWithSpace
    {
        [E2ESessions("a b")]
        public void X() { }
    }

    private sealed class RepeatedSessions
    {
        [E2ESessions("a", "a")]
        public void X() { }
    }

    [E2ESessions("")]
    private sealed class EmptySessionNameOnClass
    {
        public void X() { }
    }

    [SerialMarker]
    [E2ESessions("reviewer")]
    private sealed class SessionsOnSerialTest
    {
        public void X() { }

        [E2ESessions("reviewer")]
        public sealed class Inner
        {
            public void X() { }
        }
    }

    private static DiscoveredTest Discover(Type fixture, string method) =>
        new(
            fixture.FullName!,
            "E2E.Tests.Select",
            fixture.Name,
            method,
            [],
            Scope: TestTargetOptions.Of(fixture, fixture.GetMethod(method), type =>
                type.IsDefined(typeof(SerialMarkerAttribute), false)
            )
        );

    [AttributeUsage(AttributeTargets.Class)]
    private sealed class SerialMarkerAttribute : Attribute;

    private sealed class TypoFixture
    {
        [Targets("wbe")]
        public void Typo() { }
    }

    private sealed class EmptyTargets
    {
        [Targets]
        public void X() { }
    }

    private sealed class RepeatedTargets
    {
        [Targets("web", "web")]
        public void X() { }
    }

    [SerialMarker]
    private sealed class TargetsOnSerialTest
    {
        [Targets("web")]
        public void X() { }

        [Targets("web")]
        public sealed class Inner
        {
            public void X() { }
        }
    }

    [Fact]
    public void Fails_when_the_consumed_sessions_producer_is_kept_off_the_target_by_its_targets_list()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("auth") { Sessions = ["member"], Targets = ["other"] },
            new Decl("uses session") { Session = "member" }
        );
        var cfg = ConfigOf(targets: [Web("web", StateEngine), Web("other", StateEngine)]);
        var error = Assert.Throws<ConfigurationException>(() => Selector.Select(col, cfg, new SelectionFilters()));
        Assert.Matches(@"cannot run on target ""web"": test declares targets \[other\]", error.Message);
    }

    [Fact]
    public void Selects_the_setup_of_every_session_a_test_lists_in_sessions_beside_the_one_of_its_session()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("author signs in") { Sessions = ["author"] },
            new Decl("reviewer signs in") { Sessions = ["reviewer"] },
            new Decl("stranger signs in") { Sessions = ["stranger"] },
            new Decl("two users")
            {
                Session = "author",
                ContextSessions = ["reviewer"],
                Tags = ["smoke"],
            }
        );
        var selection = Selector.Select(
            col,
            ConfigOf(targets: [Web("web", StateEngine)]),
            new SelectionFilters { Tags = ["smoke"] }
        );
        var dispositions = selection.Pairs.ToDictionary(pair => pair.Test.Title, pair => pair.Disposition);
        Assert.Equal(Disposition.Run, dispositions["author signs in"]);
        Assert.Equal(Disposition.Run, dispositions["reviewer signs in"]);
        Assert.Equal(Disposition.Run, dispositions["two users"]);
        Assert.NotEqual(Disposition.Run, dispositions["stranger signs in"]);
        var options = selection.Pairs.First(pair => pair.Test.Title == "two users").Options;
        Assert.Equal("author", options.Session);
        Assert.Equal(["reviewer"], options.Sessions);
    }

    [Fact]
    public void Fails_when_a_session_a_test_lists_in_sessions_has_no_producer()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("author signs in") { Sessions = ["author"] },
            new Decl("two users") { Session = "author", ContextSessions = ["reviwer"] }
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            Selector.Select(col, ConfigOf(targets: [Web("web", StateEngine)]), new SelectionFilters())
        );
        Assert.Matches(
            @"consumes session ""reviwer"" but no setup test produces it; setup tests declare ""author""",
            error.Message
        );
    }
}
