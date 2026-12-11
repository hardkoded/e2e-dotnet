// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.SchemaFixtures;

/// <summary>Upstream's <c>describe.each(schemas)('%s schema')</c> for <c>since-last-run-v1</c> (<c>tests/unit/schema-fixtures.test.ts</c>).</summary>
public sealed class SinceLastRunV1SchemaTests
{
    private static readonly JsonSchemaCheck Validate = JsonSchemaCheck.FromFile("since-last-run-v1.schema.json");

    [Fact]
    public void Names_itself_by_its_file() =>
        Assert.Equal(
            "https://e2e.dev/schema/since-last-run-v1.schema.json",
            (string?)ReportSchema.ReadJson("since-last-run-v1.schema.json")["$id"]
        );

    [Fact]
    public void Accepts_the_valid_fixture() =>
        Assert.True(Validate.IsValid(ReportSchema.ReadJson("fixtures", "since-last-run-v1.valid.json")));

    [Fact]
    public void Rejects_the_invalid_fixture() =>
        Assert.False(Validate.IsValid(ReportSchema.ReadJson("fixtures", "since-last-run-v1.invalid.json")));
}
