// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.TraceReplay;

namespace E2E.Tests.ReplayChecks;

/// <summary>
/// Ports <c>replay-checks.test.ts</c>: <c>Checks.ReadChecks</c>, <see cref="Checks.BindRowChecks"/>,
/// <see cref="Checks.CheckFailure"/> and <see cref="Checks.ChecksHold"/> over <see cref="ReplayCheck"/>.
/// </summary>
public sealed class ReplayChecksTests
{
    private static readonly ReplayCheck Saved = new()
    {
        TestId = "result",
        Check = "exact",
        Expected = "Saved",
    };

    private static readonly SemanticNode Result = Node("status", testId: "result", role: "status", text: "Saved");

    private static SemanticNode Node(
        string id,
        string? role = null,
        string? name = null,
        string? text = null,
        string? value = null,
        string? testId = null,
        SemanticNodeStates? states = null,
        int? childrenOutOfView = null,
        params SemanticNode[] children
    ) =>
        new(
            new NodeRef(id, "r"),
            Role: role,
            Name: name,
            Children: children.Length == 0 ? null : children,
            States: states,
            Text: text,
            Value: value,
            TestId: testId,
            ChildrenOutOfView: childrenOutOfView
        );

    private static PreparedObservation Screen(params SemanticNode[] roots) =>
        TestHost.Prepare(new Observation { Route = "/", Roots = [.. roots] }, Redactor.None);

    private static ReplayCheck Located(ResultLocatorDescriptor? locator, string check, string? expected = null) =>
        new()
        {
            TestId = locator?.TestId,
            Role = locator?.Role,
            Name = locator?.Name,
            Text = locator?.Text,
            WithinTestId = locator?.WithinTestId,
            WithinLabel = locator?.WithinLabel,
            Check = check,
            Expected = expected,
        };

    private static JsonArray JsonChecks(params JsonObject[] checks)
    {
        var array = new JsonArray();
        foreach (var check in checks)
        {
            array.Add(check);
        }

        return array;
    }

    private static JsonObject JsonCheck(params (string Key, string Value)[] fields)
    {
        var json = new JsonObject();
        foreach (var (key, value) in fields)
        {
            json[key] = value;
        }

        return json;
    }

    private static JsonObject SavedJson() => JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "Saved"));

    [Fact]
    public void Rejects_the_entire_recording_when_a_clause_would_lose_a_constraint()
    {
        var count = JsonCheck(("role", "row"), ("check", "count"), ("expected", "2"));
        Assert.Equal(
            new[]
            {
                Saved,
                new ReplayCheck
                {
                    Role = "row",
                    Check = "count",
                    Expected = "2",
                },
            },
            Checks.ReadChecks(JsonChecks(SavedJson(), count))!
        );
        foreach (
            var expected in new[]
            {
                "Invoice-1042",
                "qa+1@example.com",
                "Invoice-2024-Q1 paid",
                "Plan: $1,299.00/year",
                "Invoice-2024-001",
                "Ticket-12-345 closed",
            }
        )
        {
            var invoice = JsonCheck(
                ("testId", "order1Status"),
                ("withinTestId", "step2Summary"),
                ("check", "exact"),
                ("expected", expected)
            );
            Assert.Equal(
                new[]
                {
                    new ReplayCheck
                    {
                        TestId = "order1Status",
                        WithinTestId = "step2Summary",
                        Check = "exact",
                        Expected = expected,
                    },
                },
                Checks.ReadChecks(JsonChecks(invoice))!
            );
        }

        Assert.NotNull(
            Checks.ReadChecks(
                JsonChecks(
                    JsonCheck(
                        ("testId", "order1Status"),
                        ("withinTestId", "step2Summary"),
                        ("check", "value"),
                        ("expected", "")
                    )
                )
            )
        );
        JsonObject[] clauses =
        [
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "Saved"), ("role", "status")),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "")),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "Saved"), ("selector", ".success")),
            JsonCheck(("testId", "result"), ("check", "visible"), ("expected", "Saved")),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "<secret:token>")),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "Temporary password aB3!kQ9#xZ2$mN7%")),
            JsonCheck(("text", "Xk7q-R2p_Lm9Tz4w"), ("check", "visible")),
            JsonCheck(
                ("testId", "result"),
                ("check", "exact"),
                ("expected", $"Key {string.Join("_", new[] { "sk", "live", "4eC39HqLyjWDarjtT1zdp7dc" })}")
            ),
            JsonCheck(
                ("testId", "result"),
                ("check", "exact"),
                ("expected", string.Join("_", new[] { "ghp", "16c7e42f292c6912e7710c838347ae178b4a" }))
            ),
            JsonCheck(
                ("testId", "result"),
                ("check", "exact"),
                ("expected", "Bearer eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2ln")
            ),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "P@ssw0rd1234")),
            JsonCheck(("testId", "result"), ("check", "exact"), ("expected", "aB3dE6gH9jK2")),
            JsonCheck(("role", "row"), ("check", "count"), ("expected", "2 rows")),
        ];
        foreach (var clause in clauses)
        {
            Assert.Null(Checks.ReadChecks(JsonChecks(SavedJson(), clause)));
        }
    }

    [Fact]
    public void Accepts_a_token_shaped_unique_value_as_whole_words_only()
    {
        var exempt = new[] { "Acme-3f9a2b1c", "a" };
        var checks = new[] { Saved with { Expected = "Created Acme-3f9a2b1c" } };
        Assert.Null(Checks.ReadChecks(checks));
        Assert.Equal(checks, Checks.ReadChecks(checks, new ReadChecksOptions(Exempt: exempt))!);
        Assert.Null(
            Checks.ReadChecks(
                new[] { Saved with { Expected = "Acme-3f9a2b1c aB3dE6gH9jK2" } },
                new ReadChecksOptions(Exempt: exempt)
            )
        );
    }

    [Fact]
    public void Follows_a_tapped_row_whose_own_button_and_sibling_count_both_change()
    {
        SemanticNode[] Card(string action, string likes, string state, string title = "Budget post")
        {
            var heading = Node("title", role: "heading", name: title);
            var status = Node("state", role: "status", name: state, text: state);
            SemanticNode[] buttons =
            [
                Node("act", role: "button", name: action),
                Node("likes", role: "button", name: likes),
            ];
            return
            [
                Node("card", role: "article", testId: "post", children: [heading, status, .. buttons]),
                heading,
                status,
                .. buttons,
            ];
        }

        var before = Card("Archive", "Like 12", "Active");
        var after = Card("Restore", "Like 13", "Archived");
        var locator = Relocate.ResultLocator(after[2], "visible", Screen(after[0]), Redactor.None);
        var checks = new[] { Located(locator, "visible") };
        var taps = new Dictionary<string, RowTap> { ["post"] = new(before[0], "act", "/") };
        var bound = Checks.BindRowChecks(checks, taps, "/", after)!;
        Assert.Null(Checks.CheckFailure(bound, before, after));
        Assert.Equal(
            "check 1 (visible) failed",
            Checks.CheckFailure(bound, before, Card("Restore", "Like 13", "Archived", "Forecast"))
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Checks_every_sibling_button_when_the_status_changes(bool stable)
    {
        SemanticNode[] Row(string text, string name)
        {
            var status = Node("status", text: text, testId: stable ? "payment" : null);
            var badge = Node("badge", text: "Active");
            SemanticNode[] buttons =
            [
                Node("archive", role: "button", name: "Archive"),
                Node("title", role: "button", name: name),
            ];
            return
            [
                Node("row", role: "row", testId: "item", children: [status, badge, .. buttons]),
                status,
                badge,
                .. buttons,
            ];
        }

        var paid = Row("Paid", "Budget");
        var locator = Relocate.ResultLocator(paid[1], "exact", Screen(paid[0]), Redactor.None);
        var checks = new[] { Located(locator, "exact", "Paid") };
        Assert.Null(Checks.CheckFailure(checks, Row("Pending", "Budget"), paid));
        Assert.Equal(
            "check 1 (exact) failed",
            Checks.CheckFailure(checks, Row("Pending", "Budget"), Row("Paid", "Forecast"))
        );
        Assert.Equal("ambiguous-baseline", Checks.CheckFailure(checks, Row("Pending", "Forecast"), paid));
    }

    [Fact]
    public void Keeps_a_picked_result_on_the_intended_invoice_when_rows_reorder_or_disappear()
    {
        SemanticNode[] Invoice(string id, string text, string? title = null)
        {
            var status = Node(id + "-status", testId: "result", text: text);
            var label = Node(id + "-title", text: title ?? id);
            return [Node(id, role: "listitem", testId: id, children: [status, label]), status, label];
        }

        var paid = Invoice("invoice-427", "Paid");
        var other = Invoice("invoice-428", "Paid");
        var locator = Relocate.ResultLocator(paid[1], "exact", Screen(paid[0], other[0]), Redactor.None);
        var checks = new[] { Located(locator, "exact", "Paid") };
        SemanticNode[] before = [.. Invoice("invoice-427", "Pending"), .. other];
        Assert.Null(Checks.CheckFailure(checks, before, [.. other, .. paid]));
        var byText = new[]
        {
            new ReplayCheck
            {
                WithinTestId = "invoice-427",
                WithinLabel = "invoice-427",
                Text = "Paid",
                Check = "visible",
            },
        };
        Assert.Null(Checks.CheckFailure(byText, before, [.. other, .. paid]));
        Assert.Equal(
            "ambiguous-baseline",
            Checks.CheckFailure(byText, Invoice("invoice-427", "Pending", "Other"), paid)
        );
        Assert.Equal(
            "check 1 (exact) failed",
            Checks.CheckFailure(checks, before, [.. other, .. Invoice("invoice-427", "Declined")])
        );
        Assert.Equal("check 1 (exact) failed", Checks.CheckFailure(checks, before, other));
        Assert.Equal(
            "check 1 (exact) failed",
            Checks.CheckFailure(checks, before, Invoice("invoice-427", "Paid", "Forecast"))
        );
        Assert.Equal(
            "ambiguous-baseline",
            Checks.CheckFailure(checks, Invoice("invoice-427", "Pending", "Forecast"), paid)
        );
    }

    [Fact]
    public void Checks_the_entire_filtered_list_when_its_text_lives_on_its_children()
    {
        var mug = Node("mug", role: "listitem", text: "Mug");
        var plate = Node("plate", role: "listitem", text: "Plate");
        static SemanticNode Products(params SemanticNode[] children) =>
            Node("list", testId: "products", text: "", children: children);
        var checks = new[]
        {
            new ReplayCheck
            {
                TestId = "products",
                Check = "exact",
                Expected = "Mug",
            },
        };
        Assert.Null(Checks.CheckFailure(checks, [Products(mug, plate)], [Products(mug)]));
        Assert.False(Checks.ChecksHold(checks, [Products(mug, plate)]));
        var partial = Node("page", children: [mug], childrenOutOfView: 1);
        Assert.False(Checks.ChecksHold(checks, [Products(partial)]));
    }

    [Fact]
    public void Checks_a_fresh_positive_reading_without_accepting_zero_or_an_unavailable_reading()
    {
        var checks = new[]
        {
            new ReplayCheck
            {
                TestId = "download",
                Check = "pattern",
                Expected = "Download {positive} Mbps",
            },
        };
        SemanticNode[] Reading(string text) => [Node("reading", testId: "download", text: text)];
        Assert.Null(Checks.CheckFailure(checks, [], Reading("Download 16.03 Mbps")));
        Assert.True(Checks.ChecksHold(checks, Reading("Download 1,234.56 Mbps")));
        Assert.False(Checks.ChecksHold(checks, Reading("Download 1,23.4 Mbps")));
        foreach (var text in new[] { "Download 1 234,56 Mbps", "Download 1.234,56 Mbps", "Download 1,23,456.00 Mbps" })
        {
            Assert.True(Checks.ChecksHold(checks, Reading(text)), text);
        }

        ReplayCheck[] order = [checks[0] with { Expected = "Order #{integer} placed" }];
        Assert.True(Checks.ChecksHold(order, Reading("Order #1,012 placed")));
        Assert.False(Checks.ChecksHold(order, Reading("Order #1,012.50 placed")));
        Assert.False(Checks.ChecksHold(checks, Reading("Download 0.00 Mbps")));
        Assert.False(Checks.ChecksHold(checks, Reading("Download unavailable, 0 Mbps")));
        Assert.Null(Checks.ReadChecks(new[] { checks[0] with { Expected = "Download {anything} Mbps" } }));
    }

    [Fact]
    public void Resolves_a_named_control_inside_one_visible_parent_and_requires_an_explicit_unchecked_state()
    {
        var checks = new[]
        {
            new ReplayCheck
            {
                WithinTestId = "cart",
                Role = "checkbox",
                Name = "Gift",
                Check = "unchecked",
            },
        };
        var off = Node("off", role: "checkbox", name: "Gift", states: new SemanticNodeStates(Checked: false));
        static SemanticNode Cart(params SemanticNode[] children) => Node("section", testId: "cart", children: children);
        var other = Node("other", role: "checkbox", name: "Gift");
        Assert.Null(Checks.CheckFailure(checks, [other], [Cart(off), other]));
        Assert.False(Checks.ChecksHold(checks, [Cart(other)]));
        Assert.False(Checks.ChecksHold(checks, [Cart(off, other)]));
        Assert.False(Checks.ChecksHold(checks, [Cart(off), Node("duplicate", testId: "cart")]));
    }

    [Fact]
    public void Does_not_let_a_result_slot_certify_the_opposite_message()
    {
        var denied = Node("status", testId: "result", role: "status", name: "Saved", text: "Not Saved");
        var container = Node("wrapper", testId: "result", role: "status", name: "Saved", children: [denied]);
        foreach (var message in new[] { denied, container })
        {
            Assert.Equal(
                "check 1 (visible) failed",
                Checks.CheckFailure([new ReplayCheck { TestId = "result", Check = "visible" }], [], [message])
            );
            Assert.Equal(
                "check 1 (visible) failed",
                Checks.CheckFailure(
                    [
                        new ReplayCheck
                        {
                            Role = "status",
                            Name = "Saved",
                            Check = "visible",
                        },
                    ],
                    [],
                    [message]
                )
            );
        }

        Assert.Equal(
            "missing-positive-result",
            Checks.CheckFailure(
                [
                    new ReplayCheck
                    {
                        TestId = "result",
                        Check = "contains",
                        Expected = "Saved",
                    },
                ],
                [],
                [denied]
            )
        );
    }

    [Fact]
    public void Does_not_credit_typing_when_the_saved_message_already_showed()
    {
        var checks = new[]
        {
            Saved,
            new ReplayCheck
            {
                TestId = "title",
                Check = "value",
                Expected = "Plan",
            },
        };
        var title = Node("field", testId: "title", value: "Plan");
        Assert.Equal("already-showing", Checks.CheckFailure(checks, [Result], [title, Result]));
        Assert.Null(Checks.CheckFailure(checks, [], [title, Result]));
        Assert.Equal(
            "check 1 (exact) failed",
            Checks.CheckFailure(checks, [], [title, Node("status", testId: "result", text: "Not Saved")])
        );
    }

    [Fact]
    public void Cannot_prove_removal_from_a_paged_list_or_a_missing_scope()
    {
        var checks = new[]
        {
            new ReplayCheck
            {
                WithinTestId = "list",
                Text = "Plan",
                Check = "hidden",
            },
        };
        var row = Node("row", text: "Plan");
        var before = new[] { Node("list", testId: "list", children: [row]), row };
        var empty = Node("list", testId: "list");
        Assert.Equal("missing-positive-result", Checks.CheckFailure(checks, before, [empty]));
        Assert.Null(Checks.CheckFailure([.. checks, Saved], before, [empty, Result]));
        Assert.Equal(
            "check 1 (hidden) failed",
            Checks.CheckFailure(checks, before, [Node("list", testId: "list", childrenOutOfView: 1)])
        );
        Assert.Equal("check 1 (hidden) failed", Checks.CheckFailure(checks, before, []));
        Assert.Equal(
            "missing-positive-result",
            Checks.CheckFailure([new ReplayCheck { Text = "Plan", Check = "hidden" }], before, [])
        );
        Assert.Equal(
            "missing-positive-result",
            Checks.CheckFailure(
                [
                    new ReplayCheck
                    {
                        Role = "row",
                        Check = "count",
                        Expected = "0",
                    },
                ],
                [Node("r", role: "row")],
                []
            )
        );
    }

    [Fact]
    public void Rejects_an_extra_alert_even_when_the_expected_result_appears()
    {
        var alert = Node("alert", role: "alert", text: "Write failed");
        var namedAlert = Node("notice", role: "alert", name: "Result", text: "Save failed");
        Assert.Equal(
            "unexpected-alert",
            Checks.CheckFailure(
                [
                    new ReplayCheck
                    {
                        Role = "alert",
                        Name = "Result",
                        Check = "visible",
                    },
                ],
                [],
                [namedAlert]
            )
        );
        Assert.Equal("unexpected-alert", Checks.CheckFailure([Saved], [], [Result, alert]));
        Assert.Null(Checks.CheckFailure([Saved], [alert], [Result, alert]));
        SemanticNode Ticking(string text) => Node("clock", role: "alert", text: text);
        foreach (
            var (then, now) in new[]
            {
                ("Offline since 11:59:58 AM", "Offline since 12:00:03 PM"),
                ("Synced 2026-10-01T09:00:00Z", "Synced 2026-10-02T10:30:00Z"),
                ("Backup due October 1st", "Backup due October 2nd"),
                ("Session ends in 4 minutes", "Session ends in 3 minutes"),
            }
        )
        {
            Assert.Null(Checks.CheckFailure([Saved], [Ticking(then)], [Result, Ticking(now)]));
        }

        Assert.Equal(
            "unexpected-alert",
            Checks.CheckFailure([Saved], [Ticking("Offline since 11:59")], [Result, Ticking("Write failed at 12:00")])
        );
        Assert.Null(Checks.CheckFailure([Saved], [], [Node("notice", role: "alert", testId: "result", text: "Saved")]));
    }
}
