// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// One recorded video: the recording itself, which the session writes into the attempt's folder
/// (<see cref="VideoFile"/>), or a recording a hosted service keeps and links to (<see cref="VideoLink"/>).
/// </summary>
public abstract record VideoSegment
{
    /// <summary>When the segment started recording, as an ISO timestamp; its first frame is at or just after it.</summary>
    public required string StartedAt { get; init; }
}

/// <summary>A recorded video the session keeps.</summary>
public sealed record VideoFile : VideoSegment
{
    /// <summary>
    /// The video, typed <c>video/webm</c> or <c>video/mp4</c>, which names the file's extension. A file on disk is handed over with
    /// <see cref="Blob.OpenAsBlob"/>, which the session streams to the attempt's folder without reading it into memory; keep such a
    /// file until the handle is disposed.
    /// </summary>
    public required Blob Data { get; init; }
}

/// <summary>A recording a hosted service keeps, by URL: the report links to it and the runner never downloads it.</summary>
public sealed record VideoLink : VideoSegment
{
    /// <summary><c>http(s)</c> URL of the recording.</summary>
    public required string Url { get; init; }

    /// <summary>Media type of what the URL serves: <c>video/mp4</c>, or <c>text/html</c> for a player page.</summary>
    public required string MediaType { get; init; }
}
