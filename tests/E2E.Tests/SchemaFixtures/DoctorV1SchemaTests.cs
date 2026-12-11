// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.SchemaFixtures;

/// <summary>Upstream's <c>describe.each(schemas)('%s schema')</c> for <c>doctor-v1</c> (<c>tests/unit/schema-fixtures.test.ts</c>).</summary>
public sealed class DoctorV1SchemaTests
{
    private static readonly JsonSchemaCheck Validate = JsonSchemaCheck.FromFile("doctor-v1.schema.json");

    [Fact]
    public void Names_itself_by_its_file() =>
        Assert.Equal(
            "https://e2e.dev/schema/doctor-v1.schema.json",
            (string?)ReportSchema.ReadJson("doctor-v1.schema.json")["$id"]
        );

    [Fact]
    public void Accepts_the_valid_fixture() =>
        Assert.True(Validate.IsValid(ReportSchema.ReadJson("fixtures", "doctor-v1.valid.json")));

    [Fact]
    public void Rejects_the_invalid_fixture_for_an_unknown_status_and_a_target_without_its_engine()
    {
        var invalid = ReportSchema.ReadJson("fixtures", "doctor-v1.invalid.json");

        Assert.False(Validate.IsValid(invalid));
        var errors = Validate.Errors(invalid);
        Assert.Contains(("/checks/0/status", "enum"), errors);
        Assert.Contains(("/checks/1/targets/0", "required"), errors);
        Assert.Equal(["engine"], Validate.MissingProperties(invalid, "/checks/1/targets/0"));
    }
}
