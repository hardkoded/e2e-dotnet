// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Cli.SessionTools;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Session;

/// <summary>The engine of a session as a listing names it (upstream's <c>{ name, version }</c>).</summary>
internal sealed record EngineInfo(string Name, string Version);

/// <summary>Summary of one live session, for <c>e2e session list</c> (upstream's <c>SessionInfo</c>).</summary>
internal sealed record SessionInfo(
    string Id,
    string Kind,
    string Target,
    string? Platform,
    EngineInfo? Engine,
    bool Headed,
    int Actions,
    string OpenedAt,
    string LastActivityAt,
    string? OutputDir
);

/// <summary>A session's opening text and metadata (upstream's <c>OpenSessionResult</c>).</summary>
internal sealed record OpenSessionResult(
    string Id,
    string Target,
    string? Platform,
    EngineInfo? Engine,
    bool Headed,
    string? OutputDir,
    string Text
)
{
    /// <summary>.NET-only: the existing port tests read the opening as text; upstream's tests read <see cref="Text"/>.</summary>
    public static implicit operator string(OpenSessionResult result) => result.Text;
}

/// <summary>A session's catalog or one tool's contract, with the text that renders it (upstream's <c>CatalogInfo</c>).</summary>
internal abstract record CatalogInfo(string SessionId, string Target, string Text)
{
    /// <summary>.NET-only: the existing port tests read the catalog as text.</summary>
    public static implicit operator string(CatalogInfo info) => info.Text;

    /// <summary>The whole catalog.</summary>
    public sealed record List(string SessionId, string Target, string Text, IReadOnlyList<ToolContract> Tools)
        : CatalogInfo(SessionId, Target, Text)
    {
        public static implicit operator string(List info) => info.Text;
    }

    /// <summary>One tool's full contract.</summary>
    public sealed record Detail(string SessionId, string Target, string Text, ToolContract Tool)
        : CatalogInfo(SessionId, Target, Text)
    {
        public static implicit operator string(Detail info) => info.Text;
    }
}

/// <summary>What a close reports: whether a session was open to close, and what happened (upstream's <c>SessionClose</c>).</summary>
internal sealed record SessionClose(bool Closed, string Text)
{
    /// <summary>.NET-only: the existing port tests read the close as text.</summary>
    public static implicit operator string(SessionClose close) => close.Text;
}

/// <summary>Tool call result plus session metadata and classified error details (upstream's <c>CallResultWithMeta</c>).</summary>
internal sealed record CallResultWithMeta(
    string SessionId,
    string? OutputDir,
    CallToolResult Result,
    string? ErrorCode = null,
    string? ErrorCategory = null
)
{
    /// <summary>.NET-only: the existing port tests read the tool result directly; upstream's read <see cref="Result"/>.</summary>
    public static implicit operator CallToolResult(CallResultWithMeta called) => called.Result;

    public bool? IsError => Result.IsError;

    public IList<ContentBlock> Content => Result.Content;
}

/// <summary>Builds the catalog or single-tool contract for a standalone session (upstream's <c>standaloneCatalogInfo</c>).</summary>
internal static class SessionInfoBuilder
{
    /// <summary>An instant as upstream's <c>Date.toISOString</c> spells it: UTC with milliseconds and <c>Z</c>.</summary>
    public static string Iso(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    public static CatalogInfo StandaloneCatalogInfo(
        string id,
        string targetName,
        SessionCatalog catalog,
        Func<string, string> redact,
        SessionHints hints,
        string? tool
    )
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(redact);
        ArgumentNullException.ThrowIfNull(hints);
        if (tool is null)
        {
            var lines = catalog
                .Entries.Select(pair =>
                    Tools.CatalogLine(pair.Key, pair.Value, catalog.ReadOnly.Contains(pair.Key), redact)
                )
                .ToList();
            var text = string.Join(
                '\n',
                new[]
                {
                    "Session "
                        + id
                        + " on target \""
                        + targetName
                        + "\": "
                        + catalog.Entries.Count.ToString(CultureInfo.InvariantCulture)
                        + " tools. Run one with "
                        + hints.CallSyntax
                        + "; "
                        + hints.ToolDetailExample(null)
                        + " shows a tool's arguments.",
                }.Concat(lines)
            );
            return new CatalogInfo.List(
                id,
                targetName,
                text,
                [
                    .. catalog.Entries.Select(pair =>
                        Tools.ToolContract(
                            pair.Key,
                            pair.Value,
                            catalog.ReadOnly.Contains(pair.Key),
                            catalog.Project.Contains(pair.Key),
                            redact
                        )
                    ),
                ]
            );
        }

        var found = catalog.Find(tool) ?? throw Tools.UnavailableSessionTool(targetName, catalog, tool, hints.Gateway);
        return new CatalogInfo.Detail(
            id,
            targetName,
            Tools.DescribeToolDetail(tool, found, catalog.ReadOnly.Contains(tool)),
            Tools.ToolContract(tool, found, catalog.ReadOnly.Contains(tool), catalog.Project.Contains(tool), redact)
        );
    }
}
