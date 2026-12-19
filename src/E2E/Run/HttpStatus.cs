// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>Whether an HTTP status is a success, 200 to 299: what <see cref="WebResponse.Ok"/> holds and <c>toBeOK</c> passes on (upstream's <c>isOkStatus</c>, <c>run/http-status.ts</c>).</summary>
internal static class HttpStatus
{
    /// <summary>True for statuses 200 through 299.</summary>
    public static bool IsOkStatus(int status) => status >= 200 && status <= 299;
}
