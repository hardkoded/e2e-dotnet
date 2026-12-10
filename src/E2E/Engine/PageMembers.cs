// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Engine;

/// <summary>
/// What <c>context</c> and every <c>screen</c> share: <c>goto</c>, <c>url</c>, and <c>evaluate</c>, on the tab a call names
/// (<see cref="OperationContext.Screen"/>), else the tab shown. Upstream's <c>PageMembers</c> (<c>web/src/page-members.ts</c>). The harness reads
/// <c>Engine.Members</c> as <see cref="Context.Members{T}"/> and <see cref="WindowScreen.Members{T}"/>; the web engine declares its typed members in #3249.
/// </summary>
internal interface IPageMembers
{
    /// <summary>Navigates the tab to <paramref name="url"/>, which the harness resolved; opens the attempt's page when none is open.</summary>
    Task GotoAsync(
        string url,
        GotoWaitUntil waitUntil,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    );

    /// <summary>The tab's URL.</summary>
    Task<string> GetUrlAsync(OperationContext context, CancellationToken cancellationToken);

    /// <summary>Evaluates an expression or a function in the tab.</summary>
    Task<JsonElement?> EvaluateAsync(
        string expression,
        object? arg,
        bool hasArg,
        OperationContext context,
        CancellationToken cancellationToken
    );
}
