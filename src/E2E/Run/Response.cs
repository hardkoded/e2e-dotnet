// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The response headers of a <see cref="Response"/> (Fetch's <c>Headers</c>): lower-cased names, several values of one name joined with
/// <c>, </c>, and each <c>set-cookie</c> value kept apart.
/// </summary>
public sealed class Headers : IEnumerable<KeyValuePair<string, string>>
{
    private readonly SortedDictionary<string, List<string>> _values = new(StringComparer.Ordinal);

    internal Headers(IEnumerable<KeyValuePair<string, IEnumerable<string>>> entries)
    {
        foreach (var (name, values) in entries)
        {
            var lower = name.ToLowerInvariant();
            if (!_values.TryGetValue(lower, out var list))
            {
                list = [];
                _values[lower] = list;
            }

            list.AddRange(values);
        }
    }

    /// <summary>The value of <paramref name="name"/> (case-insensitive), several values joined with <c>, </c>; <c>null</c> when the response has none.</summary>
    public string? Get(string name) =>
        _values.TryGetValue(name.ToLowerInvariant(), out var list) ? string.Join(", ", list) : null;

    /// <summary>Whether the response has a header called <paramref name="name"/>.</summary>
    public bool Has(string name) => _values.ContainsKey(name.ToLowerInvariant());

    /// <summary>The <c>set-cookie</c> values, one per header (upstream's <c>getSetCookie()</c>).</summary>
    public IReadOnlyList<string> GetSetCookie() => _values.TryGetValue("set-cookie", out var list) ? [.. list] : [];

    /// <summary>Each header by its lower-cased name, in name order. A <c>set-cookie</c> value is its own entry.</summary>
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
    {
        foreach (var (name, list) in _values)
        {
            if (name == "set-cookie")
            {
                foreach (var cookie in list)
                {
                    yield return new KeyValuePair<string, string>(name, cookie);
                }
            }
            else
            {
                yield return new KeyValuePair<string, string>(name, string.Join(", ", list));
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>One entry of the form <see cref="Response.FormDataAsync"/> returns: a text <see cref="Value"/>, or a <see cref="File"/>.</summary>
public sealed class FormDataEntry
{
    internal FormDataEntry(string key, string value)
    {
        Key = key;
        Value = value;
    }

    internal FormDataEntry(string key, Blob file, string fileName)
    {
        Key = key;
        File = file;
        FileName = fileName;
    }

    /// <summary>The field name.</summary>
    public string Key { get; }

    /// <summary>The text value; <c>null</c> when the entry is a file.</summary>
    public string? Value { get; }

    /// <summary>The file, <c>null</c> when the entry is text. Its <see cref="Blob.Type"/> is the part's lower-cased <c>content-type</c>.</summary>
    public Blob? File { get; }

    /// <summary>The <c>filename</c> of the part (upstream's <c>File.name</c>); <c>null</c> when the entry is text.</summary>
    public string? FileName { get; }
}

internal static class MultipartForm
{
    internal static List<FormDataEntry> Parse(byte[] body, string contentType)
    {
        var boundary = BoundaryOf(contentType) ?? throw Bad();
        var latin = Encoding.Latin1.GetString(body);
        var delimiter = "--" + boundary;
        var entries = new List<FormDataEntry>();
        var position = latin.IndexOf(delimiter, StringComparison.Ordinal);
        if (position < 0)
        {
            throw Bad();
        }

        var closed = false;
        while (!closed)
        {
            position += delimiter.Length;
            if (latin.AsSpan(position).StartsWith("--"))
            {
                closed = true;
                break;
            }

            if (!latin.AsSpan(position).StartsWith("\r\n"))
            {
                throw Bad();
            }

            // The CRLF that ends the boundary line also starts the header block, so a part with no headers has its terminator right there.
            var headerEnd = latin.IndexOf("\r\n\r\n", position, StringComparison.Ordinal);
            var next = latin.IndexOf("\r\n" + delimiter, position, StringComparison.Ordinal);
            if (headerEnd < 0 || next < 0 || headerEnd > next)
            {
                throw Bad();
            }

            var headers = headerEnd == position ? [] : latin[(position + 2)..headerEnd].Split("\r\n");
            var dataStart = headerEnd + 4;
            var data = body[dataStart..next];
            string? name = null,
                file = null,
                type = "";
            foreach (var header in headers)
            {
                var colon = header.IndexOf(':');
                if (colon < 0)
                {
                    continue;
                }

                var key = header[..colon].Trim();
                var value = header[(colon + 1)..].Trim();
                if (string.Equals(key, "content-disposition", StringComparison.OrdinalIgnoreCase))
                {
                    name = Parameter(value, "name");
                    file = Parameter(value, "filename");
                }
                else if (string.Equals(key, "content-type", StringComparison.OrdinalIgnoreCase))
                {
                    type = value.ToLowerInvariant();
                }
            }

            if (name is null)
            {
                throw Bad();
            }

            name = Utf8(name);
            entries.Add(
                file is null
                    ? new FormDataEntry(name, Encoding.UTF8.GetString(data))
                    : new FormDataEntry(name, Blob.FromBytes(data, type), Utf8(file))
            );
            position = next + 2;
        }

        return entries;

        static InvalidOperationException Bad() => new("Response.formData: the multipart body could not be parsed.");
    }

    private static string? BoundaryOf(string contentType) =>
        Parameter(contentType, "boundary") is { Length: > 0 } boundary ? boundary : null;

    // Header values were read as Latin-1 bytes; browsers and servers write them as UTF-8.
    private static string Utf8(string latin) => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(latin));

    private static string? Parameter(string header, string name)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            header,
            "(?:^|;)\\s*" + name + "\\s*=\\s*(?:\"([^\"]*)\"|([^;\\s]*))",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1)
        );
        return !match.Success ? null
            : match.Groups[1].Success ? match.Groups[1].Value
            : match.Groups[2].Value;
    }
}

/// <summary>
/// What a <c>request</c> call returns once the response headers arrive (the Fetch <c>Response</c> upstream returns); with
/// <see cref="APIRequestOptions.Integrity"/> set, the whole body is read from a clone and checked before the call returns. The returned
/// response's body is not read yet: read it once, with <see cref="TextAsync"/>, <see cref="JsonAsync{T}"/>, <see cref="BytesAsync"/>,
/// <see cref="FormDataAsync"/>, <see cref="BlobAsync"/>, or in chunks from <see cref="Body"/>, or <see cref="Clone"/> the response first.
/// Reads fail with <see cref="OperationCanceledException"/> when the call's signal aborts or the attempt ends while the body is still
/// unfinished; a body that finished is not failed by a later abort, and another branch can still read its buffered bytes. When the signal is a
/// <see cref="CancellationSignal"/> with a reason, that reason is the exception's <see cref="Exception.InnerException"/> (upstream's
/// <c>AbortError</c> cause).
/// </summary>
public sealed class Response
{
    private readonly BodyTee? _tee;
    private readonly BodyTee.Branch? _branch;
    private readonly string _label;
    private readonly string _integrity;
    private Stream? _stream;
    private readonly Lock _claim = new();
    private int _used;

    internal Response(
        string url,
        int status,
        string statusText,
        bool redirected,
        Headers headers,
        BodyTee? tee,
        string label,
        string integrity,
        Response? from = null
    )
    {
        Url = url;
        Status = status;
        StatusText = statusText;
        Redirected = redirected;
        Headers = headers;
        _tee = tee;
        _branch = tee?.NewBranch(from?._branch);
        _label = label;
        _integrity = integrity;
    }

    /// <summary>Response URL, without a fragment. The URL the last redirect led to when the call followed one.</summary>
    public string Url { get; }

    /// <summary>HTTP status.</summary>
    public int Status { get; }

    /// <summary>Whether <see cref="Status"/> is 2xx, 200 to 299: the statuses <c>toBeOK</c> passes on.</summary>
    public bool Ok => HttpStatus.IsOkStatus(Status);

    /// <summary>The status text the server sent, such as <c>Not Found</c>; empty when it sent none, as over HTTP/2.</summary>
    public string StatusText { get; }

    /// <summary>Whether the call followed a redirect to reach this response.</summary>
    public bool Redirected { get; }

    /// <summary>Fetch's response type. A response from the <c>request</c> fixture is always <c>basic</c>.</summary>
    public string Type => "basic";

    /// <summary>Response headers.</summary>
    public Headers Headers { get; }

    /// <summary>Whether a read of the body started. A cloned response keeps its own flag.</summary>
    public bool BodyUsed => Volatile.Read(ref _used) != 0;

    /// <summary>
    /// The body as a forward-only stream, <c>null</c> when the response has none (a <c>HEAD</c> call, 204, 205, and 304). Taking it locks the
    /// body: the whole-body readers then fail, as Fetch's do on a locked stream. A response with an <c>integrity</c> option is read to its end and checked before the
    /// stream returns its first byte.
    /// </summary>
    public Stream? Body
    {
        get
        {
            if (_branch is null)
            {
                return null;
            }

            // A whole-body reader that already started owns the branch: a second reader would split the chunks between them.
            lock (_claim)
            {
                if (_stream is null && Volatile.Read(ref _used) != 0)
                {
                    throw new InvalidOperationException("Body is unusable: Body has already been read.");
                }

                return _stream ??= new BodyStream(this);
            }
        }
    }

    /// <summary>
    /// Copies the response so its body can be read twice. Fails with <see cref="InvalidOperationException"/> when the body was read or its
    /// stream was taken.
    /// </summary>
    public Response Clone()
    {
        if (BodyUsed || _stream is not null)
        {
            throw new InvalidOperationException("Response.clone: Body has already been consumed.");
        }

        return new Response(Url, Status, StatusText, Redirected, Headers, _tee, _label, _integrity, this);
    }

    /// <summary>Reads the body to its end as bytes (upstream's <c>bytes()</c> and <c>arrayBuffer()</c>). A response with no body gives no bytes.</summary>
    public async Task<byte[]> BytesAsync(CancellationToken cancellationToken = default)
    {
        Claim();
        return await ReadAllAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the body to its end and decodes it as UTF-8 text.</summary>
    public async Task<string> TextAsync(CancellationToken cancellationToken = default) =>
        Encoding.UTF8.GetString(await BytesAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Parses the body as JSON. Throws <see cref="JsonException"/> (upstream's <c>SyntaxError</c>) when it is not valid JSON; the message names
    /// the call and quotes nothing of the body.
    /// </summary>
    public async Task<T?> JsonAsync<T>(CancellationToken cancellationToken = default)
    {
        var text = await TextAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<T>(text, JsonDefaults.Options);
        }
        catch (JsonException)
        {
            // V8's own error quotes the start of the text, which can be part of a secret the ledger only redacts whole (upstream's safeResponse).
            throw new JsonException($"the response body of {_label} is not valid JSON");
        }
    }

    /// <summary>
    /// Reads the body to its end as a <see cref="Blob"/> whose <see cref="Blob.Type"/> is the lower-cased <c>content-type</c> (upstream's
    /// <c>blob()</c>).
    /// </summary>
    public async Task<Blob> BlobAsync(CancellationToken cancellationToken = default) =>
        Blob.FromBytes(
            await BytesAsync(cancellationToken).ConfigureAwait(false),
            (Headers.Get("content-type") ?? "").ToLowerInvariant()
        );

    /// <summary>
    /// Parses an <c>application/x-www-form-urlencoded</c> or <c>multipart/form-data</c> body into its entries, in order (upstream's
    /// <c>formData()</c>). A multipart part with a <c>filename</c> is an entry whose <see cref="FormDataEntry.File"/> is set. Fails with
    /// <see cref="InvalidOperationException"/> for any other content type, or a multipart body that does not parse.
    /// </summary>
    public async Task<IReadOnlyList<FormDataEntry>> FormDataAsync(CancellationToken cancellationToken = default)
    {
        var contentType = Headers.Get("content-type") ?? "";
        var type = contentType.Split(';')[0].Trim();
        var multipart = string.Equals(type, "multipart/form-data", StringComparison.OrdinalIgnoreCase);
        if (!multipart && !string.Equals(type, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Response.formData: Content-Type is not application/x-www-form-urlencoded or multipart/form-data."
            );
        }

        if (multipart)
        {
            return MultipartForm.Parse(await BytesAsync(cancellationToken).ConfigureAwait(false), contentType);
        }

        var text = await TextAsync(cancellationToken).ConfigureAwait(false);
        var entries = new List<FormDataEntry>();
        foreach (var part in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            var name = equals < 0 ? part : part[..equals];
            var value = equals < 0 ? "" : part[(equals + 1)..];
            entries.Add(new FormDataEntry(Decode(name), Decode(value)));
        }

        return entries;

        static string Decode(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
    }

    /// <summary>Cancels the body, for a call that failed after the headers arrived.</summary>
    internal void CancelBody() => _tee?.Cancel();

    private void Claim()
    {
        // Taking the stream and starting a whole-body read exclude each other: both would drain the same branch.
        lock (_claim)
        {
            // A response with no body has nothing to own: it can be read and cloned again, as Fetch's can.
            if (_branch is null)
            {
                return;
            }

            if (_stream is not null || Interlocked.Exchange(ref _used, 1) != 0)
            {
                throw new InvalidOperationException("Body is unusable: Body has already been read.");
            }
        }
    }

    private async Task<byte[]> ReadAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var buffer = new MemoryStream();
        while (
            _branch is not null && await _branch.ReadChunkAsync(cancellationToken).ConfigureAwait(false) is { } chunk
        )
        {
            buffer.Write(chunk, 0, chunk.Length);
        }

        var bytes = buffer.ToArray();
        if (_integrity.Length > 0 && !RequestFixture.IntegrityMatches(_integrity, bytes))
        {
            throw new APIRequestError(
                APIRequestErrorKind.Network,
                $"{_label} failed: fetch failed: integrity mismatch"
            );
        }

        return bytes;
    }

    /// <summary>The read-only stream <see cref="Body"/> returns, over this response's branch of the body.</summary>
    private sealed class BodyStream(Response owner) : Stream
    {
        private byte[] _current = [];
        private int _offset;
        private bool _finished;
        private bool _verified;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => await ReadAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Exchange(ref owner._used, 1);
            // A cancelled body fails the next read, also when the current chunk still has bytes.
            cancellationToken.ThrowIfCancellationRequested();
            owner._branch!.ThrowIfFailed();
            if (buffer.Length == 0 || _finished)
            {
                return 0;
            }

            if (owner._integrity.Length > 0 && !_verified)
            {
                // A digest can only be checked over the whole body, so the stream starts after it matched.
                _current = await owner.ReadAllAsync(cancellationToken).ConfigureAwait(false);
                _verified = true;
            }
            else if (_offset >= _current.Length)
            {
                var chunk = await owner._branch!.ReadChunkAsync(cancellationToken).ConfigureAwait(false);
                if (chunk is null)
                {
                    _finished = true;
                    return 0;
                }

                _current = chunk;
                _offset = 0;
            }

            if (_offset >= _current.Length)
            {
                _finished = true;
                return 0;
            }

            var count = Math.Min(buffer.Length, _current.Length - _offset);
            _current.AsMemory(_offset, count).CopyTo(buffer);
            _offset += count;
            return count;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                owner._branch?.Cancel();
            }

            base.Dispose(disposing);
        }
    }
}

/// <summary>
/// One response body shared by a <see cref="Response"/> and its clones (a Fetch body tee). Each branch gets every chunk, and a chunk is
/// held only by the branches that have not read it. The network stream is read under <c>token</c>, the caller's signal and the attempt's end,
/// and closed when its last branch is done.
/// </summary>
internal sealed class BodyTee
{
    private const int ChunkSize = 16 * 1024;

    private readonly HttpResponseMessage _message;
    private readonly IDisposable _scope;
    private readonly Lock _gate = new();
    private readonly List<Branch> _branches = [];
    private readonly CancellationToken _token;
    private readonly CancellationToken _caller;
    private readonly CancellationTokenRegistration _registration;
    private Stream? _source;
    private Task? _pulling;
    private bool _done;
    private int _closed;
    private Exception? _failure;

    internal BodyTee(
        HttpResponseMessage message,
        CancellationToken token,
        IDisposable scope,
        CancellationToken caller = default
    )
    {
        _caller = caller;
        _message = message;
        _scope = scope;
        _token = token;
        _registration = token.Register(static state => ((BodyTee)state!).Abort(), this);
    }

    /// <summary>A branch that reads what the branch <paramref name="from"/> has not read yet, as a clone of an unread stream does.</summary>
    internal Branch NewBranch(Branch? from = null)
    {
        var branch = new Branch(this);
        lock (_gate)
        {
            if (from is not null)
            {
                foreach (var chunk in from.Queue)
                {
                    branch.Queue.Enqueue(chunk);
                }
            }

            _branches.Add(branch);
        }

        return branch;
    }

    /// <summary>Ends the body now: a read that is waiting fails, and the connection closes. A body that finished has nothing to end.</summary>
    internal void Cancel() => Abort();

    private void Abort()
    {
        lock (_gate)
        {
            if (!_done)
            {
                _failure ??= Aborted();
            }
        }

        Close();
    }

    /// <summary>
    /// The failure of a read cut short by the caller's signal or the end of the attempt (upstream's body signal aborts with an
    /// <c>AbortError</c> whose cause is the caller's reason). The caller's reason stays the cause and out of reports.
    /// </summary>
    private OperationCanceledException Aborted() =>
        _caller.IsCancellationRequested && CancelReasons.For(_caller) is { } reason
            ? ErrorSerializer.WithCallerCause(
                new OperationCanceledException(new OperationCanceledException().Message, reason, _token),
                reason
            )
            : new OperationCanceledException(_token);

    private void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        _registration.Dispose();
        _message.Dispose();
        _scope.Dispose();
    }

    private void Release(Branch branch)
    {
        bool last;
        lock (_gate)
        {
            _branches.Remove(branch);
            branch.Queue.Clear();
            last = _branches.Count == 0;
        }

        if (last)
        {
            Close();
        }
    }

    private Task Pull(Branch branch)
    {
        TaskCompletionSource pull;
        lock (_gate)
        {
            // A pull that ended since the caller looked has already given this branch what it waits for.
            if (branch.Queue.Count > 0 || _done || _failure is not null)
            {
                return Task.CompletedTask;
            }

            if (_pulling is { } running)
            {
                return running;
            }

            pull = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _pulling = pull.Task;
        }

        _ = RunPullAsync(pull);
        return pull.Task;
    }

    private async Task RunPullAsync(TaskCompletionSource pull)
    {
        try
        {
            await PullChunkAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                _pulling = null;
            }

            pull.SetResult();
        }
    }

    private async Task PullChunkAsync()
    {
        byte[]? chunk = null;
        Exception? failure = null;
        try
        {
            _token.ThrowIfCancellationRequested();
            _source ??= await _message.Content.ReadAsStreamAsync(_token).ConfigureAwait(false);
            var buffer = new byte[ChunkSize];
            var read = await _source.ReadAsync(buffer, 0, buffer.Length, _token).ConfigureAwait(false);
            if (read > 0)
            {
                chunk = read == buffer.Length ? buffer : buffer.AsSpan(0, read).ToArray();
            }
        }
        catch (Exception cause)
        {
            failure = _token.IsCancellationRequested ? Aborted() : cause;
        }

        var finished = false;
        lock (_gate)
        {
            if (failure is not null)
            {
                _failure ??= failure;
            }
            else if (chunk is null)
            {
                _done = true;
            }
            else
            {
                foreach (var branch in _branches)
                {
                    branch.Queue.Enqueue(chunk);
                }
            }

            finished = _done || _failure is not null;
        }

        if (finished)
        {
            Close();
        }
    }

    internal sealed class Branch(BodyTee tee)
    {
        internal Queue<byte[]> Queue { get; } = new();

        private bool _released;

        /// <summary>The next chunk of the body, <c>null</c> at its end. Fails with the abort or the network error that ended it.</summary>
        internal async Task<byte[]?> ReadChunkAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                // A reader's own token ends its read even when chunks are already queued for it.
                cancellationToken.ThrowIfCancellationRequested();
                lock (tee._gate)
                {
                    if (_released)
                    {
                        return null;
                    }

                    if (tee._failure is { } failure)
                    {
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                    }

                    if (Queue.TryDequeue(out var chunk))
                    {
                        return chunk;
                    }

                    if (tee._done)
                    {
                        return null;
                    }
                }

                await tee.Pull(this).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Throws what ended the body, when it ended with a failure.</summary>
        internal void ThrowIfFailed()
        {
            lock (tee._gate)
            {
                if (tee._failure is { } failure)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                }
            }
        }

        internal void Cancel()
        {
            lock (tee._gate)
            {
                if (_released)
                {
                    return;
                }

                _released = true;
            }

            tee.Release(this);
        }
    }
}
