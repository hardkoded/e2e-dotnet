// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Cli.SessionTools;

/// <summary>
/// Machine-readable contract of one catalog tool, for <c>--json</c> output and the session daemon wire (upstream's
/// <c>ToolContract</c>).
/// </summary>
internal sealed record ToolContract(
    string Name,
    string Description,
    string Signature,
    bool ReadOnly,
    bool Project,
    JsonElement InputSchema
);
