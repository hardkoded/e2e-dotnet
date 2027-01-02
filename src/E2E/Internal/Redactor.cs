// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.Internal;

/// <summary>
/// Replaces secret values with their markers. Matching is exact: the value as
/// written or without surrounding whitespace, JSON-escaped, or URL-encoded. A
/// known marker is never rewritten, so redacting twice is redacting once.
/// Upstream's <c>createRedactor</c> (<c>internal/redact.ts</c>).
/// </summary>
internal sealed class Redactor
{
    /// <summary>The known markers, then the written forms, each longest first.</summary>
    private readonly (string Form, string Marker)[] _replacements;

    private readonly string[] _forms;

    private readonly bool _hasValues;

    private Redactor(
        IEnumerable<(string Marker, string Value)> values,
        IReadOnlyCollection<(string Marker, string Value)>? providerKeys = null
    )
    {
        var markers = new Dictionary<string, string>(StringComparer.Ordinal);
        var forms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (marker, value) in values)
        {
            if (value.Length == 0)
            {
                continue;
            }

            markers[marker] = marker;
            foreach (var form in WrittenForms(value))
            {
                forms.TryAdd(form, marker);
            }

            _hasValues |= providerKeys?.Contains((marker, value)) != true;
        }

        _forms = [.. forms.Keys];
        _replacements =
        [
            .. markers.OrderByDescending(entry => entry.Key.Length).Select(entry => (entry.Key, entry.Value)),
            .. forms.OrderByDescending(entry => entry.Key.Length).Select(entry => (entry.Key, entry.Value)),
        ];
    }

    /// <summary>Whether the redactor redacts anything at all: a value of its own, one from beside it, or a provider key. Upstream's <c>SecretLedger.redactsAnything</c>.</summary>
    public bool RedactsAnything => _replacements.Length > 0;

    /// <summary>Whether a value that is not a provider key is registered. Upstream's <c>SecretLedger.hasAppSecrets</c>.</summary>
    public bool HasAppSecrets => _hasValues;

    /// <summary>A redactor with no values, which leaves every text as it is.</summary>
    public static Redactor None { get; } = new([]);

    public static Redactor For(IEnumerable<Secret> secrets)
    {
        return new Redactor(secrets.Select(secret => (Marker(secret.Name), secret.Value)));
    }

    /// <summary>A redactor over named values of any length, as upstream's <c>SecretLedger</c> takes them.</summary>
    internal static Redactor For(IEnumerable<(string Name, string Value)> values)
    {
        return new Redactor(values.Select(value => (Marker(value.Name), value.Value)));
    }

    /// <summary>
    /// A redactor over <paramref name="values"/> and, beside them, <paramref name="providerKeys"/>, which are not secrets of the app.
    /// A key is listed after the values, so where it is also one of them, that one's name wins.
    /// </summary>
    internal static Redactor For(
        IEnumerable<(string Name, string Value)> values,
        IReadOnlyCollection<(string Name, string Value)> providerKeys
    )
    {
        var own = values.Select(value => (Marker(value.Name), value.Value)).ToList();
        var keys = providerKeys.Select(entry => (Marker(entry.Name), entry.Value)).Except(own).ToList();
        return new Redactor(own.Concat(keys), keys);
    }

    /// <summary>A redactor for one value whose name is not known, as an engine sees a sensitive fill.</summary>
    public static Redactor ForValue(string value)
    {
        return new Redactor([("[redacted]", value)]);
    }

    public static string Marker(string name) => "<secret:" + name + ">";

    /// <summary>Rewrites every occurrence of a value, in any of its written forms, with its marker.</summary>
    public string Redact(string text)
    {
        List<string>? pieces = null;
        foreach (var (form, marker) in _replacements)
        {
            if (!text.Contains(form, StringComparison.Ordinal))
            {
                continue;
            }

            pieces ??= [text];

            // Every odd piece is a marker, which is never split.
            var next = new List<string>(pieces.Count);
            for (var index = 0; index < pieces.Count; index++)
            {
                if (index % 2 == 1)
                {
                    next.Add(pieces[index]);
                    continue;
                }

                var parts = pieces[index].Split(form);
                for (var part = 0; part < parts.Length; part++)
                {
                    if (part > 0)
                    {
                        next.Add(marker);
                    }

                    next.Add(parts[part]);
                }
            }

            pieces = next;
        }

        return pieces is null || pieces.Count == 1 ? text : string.Concat(pieces);
    }

    /// <summary>Checks the literal output, including text inside known markers that <see cref="Redact"/> deliberately skips. Upstream's <c>SecretLedger.containsSecret</c>.</summary>
    public bool ContainsSecret(string text) => _forms.Any(form => text.Contains(form, StringComparison.Ordinal));

    /// <summary>Upstream's <c>writtenForms</c>.</summary>
    private static HashSet<string> WrittenForms(string value)
    {
        var forms = new HashSet<string>(EncodedForms(value), StringComparer.Ordinal);
        var trimmed = value.Trim();
        if (trimmed != value && ConfigSecrets.SecretLength(trimmed) >= Secret.MinLength)
        {
            forms.UnionWith(EncodedForms(trimmed));
        }

        return forms;
    }

    /// <summary>Upstream's <c>encodedForms</c>: the value, <c>JSON.stringify</c>, <c>encodeURIComponent</c>, <c>encodeURI</c>, and <c>URLSearchParams</c>.</summary>
    private static string[] EncodedForms(string value)
    {
        return
        [
            value,
            JsonEscape(value),
            PercentEncode(value, "-_.!~*'()", spaceAsPlus: false),
            PercentEncode(value, "-_.!~*'();,/?:@&=+$#", spaceAsPlus: false),
            PercentEncode(value, "*-._", spaceAsPlus: true),
        ];
    }

    /// <summary>Percent encoding of the UTF-8 bytes of <paramref name="value"/>, keeping ASCII letters, digits, and <paramref name="safe"/>.</summary>
    private static string PercentEncode(string value, string safe, bool spaceAsPlus)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var unit in Encoding.UTF8.GetBytes(value))
        {
            var ch = (char)unit;
            if (char.IsAsciiLetterOrDigit(ch) || safe.Contains(ch, StringComparison.Ordinal))
            {
                builder.Append(ch);
            }
            else if (spaceAsPlus && ch == ' ')
            {
                builder.Append('+');
            }
            else
            {
                builder.Append('%').Append(unit.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>The value inside a JSON string, as <c>JSON.stringify</c> writes it: a lone surrogate is escaped.</summary>
    internal static string JsonEscape(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            var ch = text[index];
            if (char.IsHighSurrogate(ch) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                builder.Append(ch).Append(text[++index]);
                continue;
            }

            builder.Append(
                ch switch
                {
                    '"' => "\\\"",
                    '\\' => "\\\\",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    '\b' => "\\b",
                    '\f' => "\\f",
                    _ when ch < ' ' || char.IsSurrogate(ch) => "\\u"
                        + ((int)ch).ToString("x4", CultureInfo.InvariantCulture),
                    _ => ch.ToString(),
                }
            );
        }

        return builder.ToString();
    }
}

/// <summary>
/// Redaction for text that arrives in pieces, as a stream writes it, a line at a time: an unfinished line waits for its
/// end, or for <see cref="Flush"/>, so a value split across two writes of one line is still caught. Bytes are decoded as
/// UTF-8 with a character split across pieces kept whole. Upstream's <c>StreamRedactor</c>.
/// </summary>
internal sealed class StreamRedactor(Func<Redactor> current)
{
    /// <summary>The most of an unfinished line held back (upstream's <c>MAX_HELD_LINE_CHARS</c>).</summary>
    private const int MaxHeldLineChars = 65_536;

    /// <summary>A redactor over one fixed ledger.</summary>
    public StreamRedactor(Redactor ledger)
        : this(() => ledger) { }

    /// <summary>A redactor over a ledger that learns values while the stream is open (upstream passes its <c>SecretLedger</c>).</summary>
    public StreamRedactor(SecretLedger ledger)
        : this(() => ledger.Current) { }

    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private string _held = "";

    /// <summary>Redacts and returns what <paramref name="chunk"/> completes; the rest waits for the next piece or <see cref="Flush"/>.</summary>
    public string Push(string chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        if (chunk.Length == 0)
        {
            return "";
        }

        // A character left unfinished by an earlier piece is released before the string passes it.
        return PushText(DecoderEnd() + chunk);
    }

    /// <summary>Redacts and returns what the bytes complete, decoded as UTF-8; the rest waits for the next piece or <see cref="Flush"/>.</summary>
    public string Push(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length == 0)
        {
            return "";
        }

        var chars = new char[Encoding.UTF8.GetMaxCharCount(chunk.Length)];
        var count = _decoder.GetChars(chunk, chars, flush: false);
        return PushText(new string(chars, 0, count));
    }

    /// <summary>Redacts and returns whatever is held, an unfinished character included; nothing more will follow.</summary>
    public string Flush()
    {
        var text = _held + DecoderEnd();
        _held = "";
        return current().Redact(text);
    }

    /// <summary>What the decoder holds of an unfinished character, as the replacement character (upstream's <c>decoder.end()</c>).</summary>
    private string DecoderEnd()
    {
        var chars = new char[Encoding.UTF8.GetMaxCharCount(4)];
        var count = _decoder.GetChars([], chars, flush: true);
        return new string(chars, 0, count);
    }

    private string PushText(string chunk)
    {
        var text = _held + chunk;
        var redactor = current();
        var lineEnd = Math.Max(text.LastIndexOf('\n'), text.LastIndexOf('\r')) + 1;
        var whole = !redactor.RedactsAnything || text.Length - lineEnd > MaxHeldLineChars;
        var cut = whole ? text.Length : lineEnd;
        _held = text[cut..];
        return redactor.Redact(text[..cut]);
    }
}

/// <summary>
/// Every secret value this process knows: the secrets of each config a session loaded. What the server returns
/// or logs passes through <see cref="Redact"/> before it leaves, so a value in an error message or a log line
/// reaches the client and the operator by its name.
/// </summary>
internal sealed class SecretLedger
{
    private readonly object _gate = new();
    private readonly List<Secret> _secrets = [];
    private Redactor _redactor = Redactor.None;

    /// <summary>Registers secrets; one registered already is kept once.</summary>
    public void Add(IEnumerable<Secret> secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        lock (_gate)
        {
            var before = _secrets.Count;
            foreach (var secret in secrets)
            {
                if (!_secrets.Any(known => known.Name == secret.Name && known.Value == secret.Value))
                {
                    _secrets.Add(secret);
                }
            }

            if (_secrets.Count != before)
            {
                _redactor = Redactor.For(_secrets);
            }
        }
    }

    /// <summary>The redactor over every secret registered so far.</summary>
    internal Redactor Current
    {
        get
        {
            lock (_gate)
            {
                return _redactor;
            }
        }
    }

    /// <summary>The text with every known secret value replaced by its marker.</summary>
    public string Redact(string text)
    {
        Redactor redactor;
        lock (_gate)
        {
            redactor = _redactor;
        }

        return redactor.Redact(text);
    }
}
