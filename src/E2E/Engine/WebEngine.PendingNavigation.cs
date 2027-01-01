// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A main-frame navigation that has not committed yet (upstream's <c>mainFrameNavigating</c> and <c>waitForPendingNavigation</c> of
/// <c>chromium/page.ts</c>), followed through Playwright's request events.
/// </summary>
public sealed partial class WebEngineAdapter
{
    private sealed class MainFrameNavigation
    {
        private readonly object _gate = new();
        private (IRequest Request, TaskCompletionSource Done)? _pending;

        /// <summary>Completes when the navigation pending now ends; null when none is.</summary>
        public Task? Pending
        {
            get
            {
                lock (_gate)
                {
                    return _pending?.Done.Task;
                }
            }
        }

        public static MainFrameNavigation Watch(IPage page)
        {
            var navigation = new MainFrameNavigation();
            page.Request += (_, request) =>
            {
                if (request.IsNavigationRequest && ReferenceEquals(request.Frame, page.MainFrame))
                {
                    navigation.Started(request);
                }
            };
            page.RequestFailed += (_, request) => navigation.Ended(request);
            page.Response += (_, response) =>
            {
                // No document follows an empty answer.
                if (response.Status is 204 or 205)
                {
                    navigation.Ended(response.Request);
                }
            };
            page.FrameNavigated += (_, frame) =>
            {
                if (ReferenceEquals(frame, page.MainFrame))
                {
                    navigation.Ended(null);
                }
            };
            page.Download += (_, _) => navigation.Ended(null);
            page.Close += (_, _) => navigation.Ended(null);
            page.Crash += (_, _) => navigation.Ended(null);
            return navigation;
        }

        private void Started(IRequest request)
        {
            lock (_gate)
            {
                // A redirect or a later navigation keeps the one wait.
                var done = _pending?.Done ?? new(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending = (request, done);
            }
        }

        // The pending navigation ended: the one of `request`, or whichever it is when null.
        private void Ended(IRequest? request)
        {
            lock (_gate)
            {
                if (_pending is { } pending && (request is null || ReferenceEquals(pending.Request, request)))
                {
                    _pending = null;
                    pending.Done.TrySetResult();
                }
            }
        }
    }

    private sealed partial class WebSession
    {
        /// <summary>How many times an observation reads through a navigation (upstream's <c>NAVIGATION_RETRIES</c>).</summary>
        private const int NavigationRetries = 3;

        private readonly ConditionalWeakTable<IPage, MainFrameNavigation> _mainFrameNavigations = new();

        /// <summary>
        /// Reads <paramref name="page"/> again when a pending navigation made the read stale, once that navigation ended (upstream's
        /// <c>readThroughNavigation</c> of <c>chromium/read.ts</c>).
        /// </summary>
        private async Task<T> ReadThroughPendingNavigationAsync<T>(
            IPage page,
            OperationBudget budget,
            Func<Task<T>> read
        )
        {
            _mainFrameNavigations.TryGetValue(page, out var navigation);
            for (var tries = 0; ; tries++)
            {
                var before = navigation?.Pending;
                Task? pending = null;
                try
                {
                    return await read().ConfigureAwait(false);
                }
                catch (EngineException cause)
                    when (cause.Code == EngineErrorCodes.NodeStale
                        && tries + 1 < NavigationRetries
                        && !budget.Expired
                        // Kept here: a navigation that ends now leaves none to read again.
                        && (pending = navigation?.Pending ?? before) is not null
                    )
                {
                    await budget.WithinAsync(pending!).ConfigureAwait(false);
                }
            }
        }
    }
}
