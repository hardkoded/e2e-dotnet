// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;

namespace E2E.NUnit.Tests.StepAtDeadline;

/// <summary>
/// Upstream's <c>createFakeEngine({ locate: unanswered })</c> (<c>tests/helpers/fake-engine.ts</c>) for a test the framework runs: the web engine behind a proxy whose
/// <c>locate</c> is one the app never answers. It ends when its budget does, as an engine's own timer ends it, or when it is cancelled.
/// </summary>
internal sealed class HungLocateEngine(IEngine inner, List<TimeSpan> locateBudgets) : IEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => inner.AppIdentity(app, projectRoot);

    /// <summary>Whether a <c>locate</c> is the one the app never answers; before, it is the engine's (the fixture's own set-up reads the screen).</summary>
    public volatile bool NeverAnswers;

    /// <summary>The budgets the engine's locate calls were handed, in order.</summary>
    public List<TimeSpan> LocateBudgets { get; } = locateBudgets;

    public string Name => inner.Name;

    public string Platform => inner.Platform;

    public string Version => inner.Version;

    public string? FixtureName => ((IEngine)inner).FixtureName;

    public EngineCapabilities Capabilities => inner.Capabilities;

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        var session = await inner.StartAsync(options, cancellationToken).ConfigureAwait(false);
        var proxy = DispatchProxy.Create<IBrowserSession, Hung>();
        ((Hung)(object)proxy).Setup(session, this);
        return proxy;
    }

    public class Hung : DispatchProxy
    {
        private IEngineSession _session = null!;
        private HungLocateEngine _engine = null!;

        public void Setup(IEngineSession session, HungLocateEngine engine)
        {
            _session = session;
            _engine = engine;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IEngineSession.LocateAsync) && _engine.NeverAnswers)
            {
                var timeout = args!.OfType<TimeSpan>().First();
                lock (_engine.LocateBudgets)
                {
                    _engine.LocateBudgets.Add(timeout);
                }

                return UnansweredAsync(timeout, args!.OfType<CancellationToken>().First());
            }

            try
            {
                return targetMethod.Invoke(_session, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private static async Task<IReadOnlyList<SemanticNode>> UnansweredAsync(
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            try
            {
                await Task.Delay(timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new EngineException("CANCELLED", "locate cancelled");
            }

            throw new EngineException("OPERATION_TIMEOUT", "locate timed out");
        }
    }
}
