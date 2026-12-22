// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Microsoft.Playwright;

namespace E2E.Tests.Network;

/// <summary>What upstream's <c>fakeRequest</c> takes.</summary>
internal sealed record FakeRequestOptions(string Url)
{
    public string Method { get; init; } = "GET";

    public string ResourceType { get; init; } = "fetch";

    public DateTimeOffset? StartTime { get; init; }

    public float ResponseStart { get; init; } = 5;

    public float ResponseEnd { get; init; } = -1;

    public int ResponseBodySize { get; init; }
}

/// <summary>Upstream's <c>fakeRequest</c> (<c>tests/unit/network.test.ts</c>) as a Playwright <see cref="IRequest"/>.</summary>
public class FakeRequest : DispatchProxy
{
    private FakeRequestOptions _options = null!;
    private string? _failure;
    private float _responseEnd;
    private float _startTime;

    public IRequest Request => (IRequest)(object)this;

    internal static FakeRequest Of(FakeRequestOptions options, TimeProvider? clock = null)
    {
        var fake = (FakeRequest)(object)Create<IRequest, FakeRequest>();
        fake._options = options;
        fake._responseEnd = options.ResponseEnd;
        fake._startTime = (options.StartTime ?? (clock ?? TimeProvider.System).GetUtcNow()).ToUnixTimeMilliseconds();
        return fake;
    }

    public void SetFailure(string text) => _failure = text;

    public void SetResponseEnd(float ms) => _responseEnd = ms;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name switch
        {
            "get_Method" => _options.Method,
            "get_Url" => _options.Url,
            "get_ResourceType" => _options.ResourceType,
            "get_Failure" => _failure,
            "get_Timing" => new RequestTimingResult
            {
                StartTime = _startTime,
                DomainLookupStart = -1,
                DomainLookupEnd = -1,
                ConnectStart = -1,
                SecureConnectionStart = -1,
                ConnectEnd = -1,
                RequestStart = 0,
                ResponseStart = _options.ResponseStart,
                ResponseEnd = _responseEnd,
            },
            nameof(IRequest.SizesAsync) => Task.FromResult(
                new RequestSizesResult { ResponseBodySize = _options.ResponseBodySize }
            ),
            _ => throw new NotSupportedException(targetMethod.Name),
        };
}

/// <summary>Upstream's <c>fakeResponse</c> as a Playwright <see cref="IResponse"/>.</summary>
public class FakeResponse : DispatchProxy
{
    private IRequest _request = null!;
    private int _status;
    private string _statusText = "";
    private Dictionary<string, string> _headers = [];
    private Func<Task<byte[]>>? _body;

    public static IResponse Of(
        IRequest request,
        int status,
        Dictionary<string, string>? headers = null,
        Func<Task<byte[]>>? body = null,
        string statusText = ""
    )
    {
        var response = Create<IResponse, FakeResponse>();
        var fake = (FakeResponse)(object)response;
        fake._request = request;
        fake._status = status;
        fake._statusText = statusText;
        fake._headers = headers ?? [];
        fake._body = body;
        return response;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name switch
        {
            "get_Status" => _status,
            "get_StatusText" => _statusText,
            "get_Url" => _request.Url,
            "get_Request" => _request,
            "get_Headers" => _headers,
            nameof(IResponse.BodyAsync) => _body?.Invoke() ?? Task.FromResult(Array.Empty<byte>()),
            _ => throw new NotSupportedException(targetMethod.Name),
        };
}

/// <summary>Upstream's <c>EventEmitter</c> cast to a <see cref="IBrowserContext"/>: it keeps each event's handlers and raises them.</summary>
public class FakeContext : DispatchProxy
{
    private readonly Dictionary<string, Delegate> _handlers = new(StringComparer.Ordinal);

    public IBrowserContext Context => (IBrowserContext)(object)this;

    public static FakeContext Of() => (FakeContext)(object)Create<IBrowserContext, FakeContext>();

    public void Emit<T>(string name, T argument)
    {
        if (_handlers.TryGetValue(name, out var handler))
        {
            ((EventHandler<T>)handler)(Context, argument);
        }
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var method = targetMethod!.Name;
        if (method.StartsWith("add_", StringComparison.Ordinal))
        {
            var name = method[4..];
            _handlers[name] = Delegate.Combine(_handlers.GetValueOrDefault(name), (Delegate)args![0]!)!;
            return null;
        }

        throw new NotSupportedException(method);
    }
}
