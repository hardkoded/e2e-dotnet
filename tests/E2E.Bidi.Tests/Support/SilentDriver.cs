// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebDriverBiDi;
using WebDriverBiDi.Protocol;

namespace E2E.Bidi.Tests;

/// <summary>
/// .NET-only: the protocol session of a test that sends no command. Upstream's unit tests give a tab a <c>BidiTransport</c> nothing answers
/// (<c>silent</c>) or a bare <c>{}</c> in place of the connection; a <see cref="BiDiDriver"/> needs a connection, and one that was never
/// started sends nothing.
/// </summary>
internal static class SilentDriver
{
    /// <summary>A driver over a connection nothing answers, never started.</summary>
    public static BiDiDriver Create() =>
        new(TimeSpan.FromSeconds(5), new Transport(new FakeConnection(_ => Task.FromResult(FakeAnswer.Success("{}")))));
}
