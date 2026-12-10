// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Tests.SchemaFixtures;

/// <summary>Upstream's <c>describe.each(schemas)('%s schema')</c> for <c>engine-manifest-v1</c> (<c>tests/unit/schema-fixtures.test.ts</c>).</summary>
public sealed class EngineManifestV1SchemaTests
{
    private static readonly JsonSchemaCheck Validate = JsonSchemaCheck.FromFile("engine-manifest-v1.schema.json");

    [Fact]
    public void Names_itself_by_its_file() =>
        Assert.Equal(
            "https://e2e.dev/schema/engine-manifest-v1.schema.json",
            (string?)ReportSchema.ReadJson("engine-manifest-v1.schema.json")["$id"]
        );

    [Fact]
    public void Accepts_the_valid_fixture() =>
        Assert.True(Validate.IsValid(ReportSchema.ReadJson("fixtures", "engine-manifest-v1.valid.json")));

    [Fact]
    public void Rejects_the_invalid_fixture() =>
        Assert.False(Validate.IsValid(ReportSchema.ReadJson("fixtures", "engine-manifest-v1.invalid.json")));

    [Fact]
    public void Accepts_a_web_manifest_declaring_payload_uploads() =>
        Assert.True(
            Validate.IsValid(
                JsonNode.Parse(
                    """{ "name": "web", "version": "0.1.0", "spiVersion": 1, "platform": "web", "methods": ["engine/observe", "engine/perform"], "actions": ["setInputFiles", "setInputFilePayloads"] }"""
                )
            )
        );

    [Fact]
    public void Rejects_the_duplicate_payload_action_specifically()
    {
        var manifest = JsonNode.Parse(
            """{ "name": "web", "version": "0.1.0", "spiVersion": 1, "platform": "web", "methods": ["engine/observe", "engine/perform"], "actions": ["setInputFiles", "setInputFilePayloads", "setInputFilePayloads"] }"""
        )!;

        Assert.False(Validate.IsValid(manifest));
        // Upstream's Ajv stops at its first error, which is this one; the port's validator lists every error, this one first.
        Assert.Equal(("/actions", "uniqueItems"), Validate.Errors(manifest)[0]);
    }

    [Fact]
    public void Rejects_the_invalid_fixture_for_a_missing_platform_viewportIntersection_without_engine_observe_a_non_boolean_fileApps_or_fullPageScreenshots_and_an_unknown_action_kind()
    {
        var invalid = ReportSchema.ReadJson("fixtures", "engine-manifest-v1.invalid.json");

        Assert.False(Validate.IsValid(invalid));
        var errors = Validate.Errors(invalid);
        Assert.Contains(("", "required"), errors);
        Assert.Contains("platform", Validate.MissingProperties(invalid, ""));
        Assert.Contains(("/methods", "contains"), errors);
        // `screens/list` alone: `screens/activate` and `screens/close` are missing, beside `engine/observe` (upstream tells them by schema path; the port's
        // errors carry the instance path and the keyword, so they are counted).
        Assert.True(errors.Count(error => error == ("/methods", "contains")) >= 3, string.Join(", ", errors));
        Assert.Contains(("/fileApps", "type"), errors);
        Assert.Contains(("/fullPageScreenshots", "type"), errors);
        Assert.Contains(("/actions/1", "enum"), errors);
        // `scrollTo`, the newest kind, is in the enum; only the made-up kind beside it fails.
        Assert.DoesNotContain(errors, error => error.Item1 == "/actions/0");
    }

    [Fact]
    public void Rejects_a_method_listed_twice()
    {
        var manifest = ReportSchema.ReadJson("fixtures", "engine-manifest-v1.valid.json");
        manifest["methods"]!.AsArray().Add("lifecycle/doctor");

        Assert.False(Validate.IsValid(manifest));
    }

    [Fact]
    public void Takes_screens_only_with_observe_and_list_activate_and_close_together()
    {
        JsonNode Manifest(params string[] screens) =>
            JsonNode.Parse(
                $$"""{ "name": "web", "version": "0.1.0", "spiVersion": 1, "platform": "web", "methods": [{{string.Join(", ", new[] { "engine/observe" }.Concat(screens).Select(method => $"\"{method}\""))}}] }"""
            )!;

        Assert.True(Validate.IsValid(Manifest("screens/list", "screens/activate", "screens/close")));
        Assert.True(Validate.IsValid(Manifest("screens/list", "screens/activate", "screens/close", "screens/open")));
        foreach (
            var partial in new[]
            {
                new[] { "screens/list" },
                new[] { "screens/open" },
                new[] { "screens/list", "screens/activate" },
                new[] { "screens/activate", "screens/close", "screens/open" },
            }
        )
        {
            Assert.False(Validate.IsValid(Manifest(partial)), string.Join(", ", partial));
        }

        Assert.False(
            Validate.IsValid(
                JsonNode.Parse(
                    """{ "name": "web", "version": "0.1.0", "spiVersion": 1, "platform": "web", "methods": ["screens/list", "screens/activate", "screens/close"] }"""
                )
            )
        );
    }

    [Fact]
    public void Rejects_fullPageScreenshots_without_artifacts_screenshot()
    {
        var manifest = ReportSchema.ReadJson("fixtures", "engine-manifest-v1.valid.json");
        Assert.True(manifest["fullPageScreenshots"]!.GetValue<bool>());
        var methods = manifest["methods"]!.AsArray();
        methods.Remove(methods.Single(method => method!.GetValue<string>() == "artifacts/screenshot"));

        Assert.False(Validate.IsValid(manifest));
    }

    [Fact]
    public void Rejects_selectsDevice_without_lifecycle_prepare()
    {
        var manifest = ReportSchema.ReadJson("fixtures", "engine-manifest-v1.valid.json");
        Assert.True(manifest["selectsDevice"]!.GetValue<bool>());
        var methods = manifest["methods"]!.AsArray();
        methods.Remove(methods.Single(method => method!.GetValue<string>() == "lifecycle/prepare"));

        Assert.False(Validate.IsValid(manifest));
    }
}
