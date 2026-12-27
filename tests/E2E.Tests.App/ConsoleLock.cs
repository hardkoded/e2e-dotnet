// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E;

/// <summary>
/// Warns as <see cref="StrayRejections"/> does while another thread sets <see cref="Console.OutputEncoding"/>, as a Playwright start does.
/// In a process of its own, whose error writer is still the default one. Without the fix it deadlocks within a few writes.
/// </summary>
internal static class ConsoleLock
{
    private const int Rounds = 2000;

    public static void WarnWhileEncoding()
    {
        StrayRejections.Install();
        var encoding = new Thread(() =>
        {
            for (var round = 1; round <= Rounds; round++)
            {
                Console.OutputEncoding = Encoding.UTF8;

                // Each round opens the standard streams again; their handles close when they are finalized.
                if (round % 100 == 0)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                }
            }
        });
        var warnings = new Thread(() =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                StrayRejections.Warn("a warning");
            }
        });
        encoding.Start();
        warnings.Start();
        encoding.Join();
        warnings.Join();
        Console.Out.WriteLine("done");
    }
}
