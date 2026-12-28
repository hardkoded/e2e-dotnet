// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// Which fields are passwords. Upstream's `android/apksim/secrets.rs`. The engine never says: its views show a password as it
// is, and only the keyboard's side tells what a field takes, once the field has the focus. So a text is held back until its
// field is known to be no password.

/// <summary>The keyboard's side of the field with the focus. Upstream's <c>Ime</c>.</summary>
/// <param name="Starts">Counts the fields that asked for the keyboard.</param>
/// <param name="Kind"><c>EditorInfo.inputType</c>, zero when nothing takes text.</param>
/// <param name="Requested">An app wants the keyboard up.</param>
/// <param name="View">The number of the view that asked, all ones when it has none.</param>
internal readonly record struct Ime(ulong Starts, uint Kind, bool Requested, uint View)
{
    private sealed record State
    {
        [JsonPropertyName("startInputs")]
        public required ulong StartInputs { get; init; }

        [JsonPropertyName("editorInputType")]
        public required string EditorInputType { get; init; }

        [JsonPropertyName("imeRequestedVisible")]
        public bool ImeRequestedVisible { get; init; }

        [JsonPropertyName("lastStartInput")]
        public string? LastStartInput { get; init; }
    }

    internal static uint? Hex(string text)
    {
        if (!text.StartsWith("0x", StringComparison.Ordinal))
        {
            return null;
        }

        var digits = text.AsSpan(2);
        var end = 0;
        while (end < digits.Length && char.IsAsciiHexDigit(digits[end]))
        {
            end++;
        }

        return uint.TryParse(digits[..end], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary><paramref name="answer"/> is the engine's to <c>input ime</c>.</summary>
    [SlopwatchSuppress("SW003", "What cannot be read is refused with the driver's own failure below")]
    public static Ime Read(ReadOnlySpan<byte> answer, Call call)
    {
        State? state = null;
        try
        {
            state = JsonSerializer.Deserialize<State>(answer);
        }
        catch (JsonException)
        {
            // Said below.
        }

        if (state?.EditorInputType is not { } type || Hex(type) is not { } kind)
        {
            throw new DriverFailureException(
                DriverFailure.Engine(
                    $"{call.Label}: the apksim engine described its keyboard in a way this driver does not know"
                )
            );
        }

        const string FieldIdMark = "fieldId=";
        var at = state.LastStartInput?.LastIndexOf(FieldIdMark, StringComparison.Ordinal) ?? -1;
        var view = at < 0 ? 0 : Hex(state.LastStartInput![(at + FieldIdMark.Length)..]) ?? 0;
        return new Ime(state.StartInputs, kind, state.ImeRequestedVisible, view);
    }

    public bool IsOf(FieldId field)
    {
        const uint None = uint.MaxValue;
        return field switch
        {
            FieldId.Virtual => View == None,
            FieldId.Named named => named.Name.StartsWith('#') && Hex(named.Name[1..]) is { } number
                ? number == View
                : View != 0 && View != None,
            _ => false,
        };
    }
}

/// <summary>Which fields are passwords. Upstream's <c>Secrets</c> and the free functions beside it.</summary>
internal sealed class Secrets
{
    /// <summary>
    /// Compose tells the keyboard of a new focus some frames late, and until then the keyboard still has the last field's type.
    /// An app that answers twice this far apart, with nothing changed, is done with that.
    /// </summary>
    public static readonly TimeSpan Lasts = TimeSpan.FromMilliseconds(100);

    /// <summary>The type of the field that a text went to, from the answer to it. The answer repeats the text, which can look like one.</summary>
    public static uint? KindIn(string answer)
    {
        const string Mark = "inputType=";
        var at = answer.LastIndexOf(Mark, StringComparison.Ordinal);
        return at < 0 ? null : Ime.Hex(answer[(at + Mark.Length)..]);
    }

    /// <summary>Whether <c>InputType</c> says that others should not read along. A password that its app shows counts too.</summary>
    public static bool IsSecret(uint kind)
    {
        const uint Text = 1;
        const uint Number = 2;
        return (kind & 0xf, kind & 0xff0) is (Text, 0x80 or 0x90 or 0xe0) or (Number, 0x10);
    }

    /// <summary>Whether a text is what a field shows in place of a password, as one of Compose does whose type says nothing.</summary>
    private static bool IsMasked(string text) =>
        text.Length > 0 && text.All(character => "•●∙·⬤*＊".Contains(character));

    private sealed record Watched((string Window, FieldId Id) Key, Ime Ime, TimeSpan Since);

    /// <summary>
    /// Whether a field is a password. One that was stays one, though its app may show it and change its type. A plain one is
    /// unknown again as soon as the keyboard's side says password while it has the focus, be it this field's or still the
    /// last one's.
    /// </summary>
    private readonly Dictionary<(string Window, FieldId Id), bool> _known = [];

    /// <summary>How often the keyboard was asked for when a field was last seen without the focus.</summary>
    private readonly Dictionary<(string Window, FieldId Id), ulong> _elsewhere = [];

    /// <summary>The field with the focus, and since when nothing changed about it.</summary>
    private Watched? _watched;

    /// <summary>
    /// Takes one look at the fields and, after it, at the keyboard. <paramref name="whole"/> says that no field was left out.
    /// </summary>
    public void Look(Views views, Ime ime, bool whole, TimeSpan at)
    {
        if (whole)
        {
            // The next field of that name can be another one.
            var there = views
                .Fields.Where(field => field.Key is not null)
                .Select(field => field.Key!.Value)
                .ToHashSet();
            foreach (var gone in _known.Keys.Where(key => !there.Contains(key)).ToList())
            {
                _known.Remove(gone);
            }

            foreach (var gone in _elsewhere.Keys.Where(key => !there.Contains(key)).ToList())
            {
                _elsewhere.Remove(gone);
            }
        }

        (string Window, FieldId Id)? focused = null;
        foreach (var field in views.Fields)
        {
            if (field.Key is not { } key)
            {
                continue;
            }

            var node = views.Node(field);
            if (node.Has(Bits.Focused))
            {
                focused = key;
            }
            else
            {
                _elsewhere[key] = ime.Starts;
            }

            if (node.Text is { } text && IsMasked(text))
            {
                _known[key] = true;
            }
        }

        if (focused is { } typed && IsSecret(ime.Kind) && _known.TryGetValue(typed, out var secret) && !secret)
        {
            _known.Remove(typed);
        }

        if (focused is not { } current || ime.Kind == 0 || !ime.IsOf(current.Id))
        {
            _watched = null;
            return;
        }

        if (
            _watched is { } watched
            && watched.Key == current
            && watched.Ime.Starts == ime.Starts
            && watched.Ime.Kind == ime.Kind
        )
        {
            var isNew = !_elsewhere.TryGetValue(current, out var starts) || ime.Starts > starts;
            if (isNew && at - watched.Since >= Lasts)
            {
                Learn(current, ime.Kind);
            }
        }
        else
        {
            _watched = new Watched(current, ime, at);
        }
    }

    /// <summary>Takes the type a field is known to have, as after a text went to it and shows there.</summary>
    public void Learn((string Window, FieldId Id) key, uint kind)
    {
        if (kind != 0)
        {
            _known[key] = _known.GetValueOrDefault(key) || IsSecret(kind);
        }
    }

    public bool IsPassword(Field field) => MayShow(field) == false;

    /// <summary>Null while the field is unknown.</summary>
    public bool? MayShow(Field field) =>
        field.Key is { } key && _known.TryGetValue(key, out var secret) ? !secret : null;

    /// <summary>Marks the passwords, and takes the text out of them and of every field that may be one.</summary>
    public void Hide(Views views)
    {
        var unknown = 0;
        foreach (var field in views.Fields)
        {
            var node = views.Node(field);
            var shows = MayShow(field);
            if (shows == true || (shows is null && node.Text is null))
            {
                continue;
            }

            unknown += shows is null ? 1 : 0;
            views.Replace(field, node with { Bits = node.Bits | Bits.Password, Text = null });
        }

        if (unknown > 0)
        {
            views.Warnings.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the text of {unknown} field(s) is held back as if it were a password: apksim does not tell which fields are until they had the focus"
                )
            );
        }
    }
}
