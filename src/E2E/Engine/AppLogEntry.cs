// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// One line of what the app did on its own, as an engine reports it to <see cref="EngineStartOptions.AppLog"/> (upstream's
/// <c>AppLogEntry</c>): console output, an exception nothing caught, a failed request. The harness redacts and bounds it.
/// </summary>
/// <param name="Source">Where the line came from.</param>
/// <param name="Level">How bad it was.</param>
/// <param name="Text">The line. A blank one is dropped.</param>
/// <param name="Request">The request a <see cref="AppLogSource.Network"/> line is about, when the engine knows it; <c>launch</c>'s <c>OnEvent</c> hears it as a <see cref="SessionEvent.Network"/>.</param>
public sealed record AppLogEntry(AppLogSource Source, AppLogLevel Level, string Text, AppLogRequest? Request = null);

/// <summary>A request that failed or got an error status: the fields of upstream's <c>network</c> engine event.</summary>
/// <param name="Method">The request's method.</param>
/// <param name="Url">The request's URL.</param>
/// <param name="Status">The status the response carried; unset for a request that failed with no response.</param>
/// <param name="Error">Why a request with no response failed.</param>
public sealed record AppLogRequest(string Method, string Url, int? Status = null, string? Error = null);
