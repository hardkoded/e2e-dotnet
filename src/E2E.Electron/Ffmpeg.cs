// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using SharedFfmpeg = E2E.Engine.Ffmpeg;

namespace E2E.Electron;

/// <summary>
/// The shared ffmpeg lookup, failing a download as the Electron engine does. Port of upstream's <c>ffmpeg.ts</c>. .NET-only
/// holder name: C# has no free functions.
/// </summary>
internal static class Ffmpeg
{
    private static readonly SharedFfmpeg s_ffmpeg = new(
        static (message, cause) =>
            cause is null
                ? new InfrastructureException("ELECTRON_INSTALL_FAILED", message)
                : new InfrastructureException("ELECTRON_INSTALL_FAILED", message, cause)
    );

    /// <summary>The ffmpeg to encode with. Upstream's <c>ensureFfmpeg</c>.</summary>
    public static Task<string> EnsureFfmpegAsync(
        IReadOnlyDictionary<string, string?> env,
        CancellationToken cancellationToken
    ) => s_ffmpeg.EnsureAsync(env, cancellationToken);
}
