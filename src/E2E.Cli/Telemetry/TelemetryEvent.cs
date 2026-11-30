// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Cli;

/// <summary>An event e2e sends, built from facts the CLI already holds (upstream's <c>TelemetryEvent</c>, <c>telemetry/events.ts</c>).</summary>
/// <param name="Name">The event's name.</param>
/// <param name="Properties">Every property is a count, a duration, a version, or a short token.</param>
/// <param name="At">When the event happened, RFC 3339; the flush time when null.</param>
internal sealed record TelemetryEvent(string Name, JsonObject Properties, string? At = null);
