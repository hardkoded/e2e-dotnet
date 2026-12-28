// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreField = E2E.MobileExperimental.Core.IosSim.Field;
using CoreKeyboard = E2E.MobileExperimental.Core.IosSim.Keyboard;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Field;

/// <summary>Upstream's <c>ios_sim/field.rs</c> tests.</summary>
public sealed class FieldTests
{
    private const ulong Editing = 1UL << 21;

    [Fact]
    public void a_secret_never_goes_through_the_clipboard()
    {
        var longText = new string('a', CoreField.PasteFrom);
        foreach (
            var (text, sensitive, pastes) in new[]
            {
                ("abc", false, false),
                ("zażółć", false, true),
                (longText, false, true),
                (longText, true, false),
            }
        )
        {
            Assert.True(
                CoreField.NeedsPaste(text, sensitive, null) == pastes,
                $"{text.Length} characters, sensitive: {sensitive}"
            );
        }

        // One key at a time was asked for.
        Assert.False(CoreField.NeedsPaste(longText, false, 20));
        var refused = Assert.Throws<DriverFailureException>(() => CoreField.CheckTypeable("hasło-ż", true));
        Assert.Equal(DriverErrorCode.UnsupportedCapability, refused.Failure.Code);
        Assert.DoesNotContain("hasło", refused.Message, StringComparison.Ordinal);
        CoreField.CheckTypeable("hasło-ż", false);
        Assert.Equal(
            [false, true, true, false],
            new[] { "jane.doe/1", "Jane", "a@b", "zażółć" }.Select(CoreField.NeedsShift)
        );
    }

    [Fact]
    public void a_field_is_told_from_the_one_the_app_moves_on_to()
    {
        static IReadOnlyList<Element> Screen(int focused, double top) =>
            [
                .. Enumerable
                    .Range(0, 3)
                    .Select(at => new Element
                    {
                        Kind = Kinds.TextField,
                        Traits = at == focused ? Editing : 0,
                        Frame = new Rect(60.0 * at, top, 50, 50),
                        Value = (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    }),
            ];
        var named = Naming.OfFocused(Screen(1, 400));
        Assert.NotNull(named);
        Assert.Equal("2", named.Find(Screen(1, 200))?.Value); // the keyboard moved it up
        Assert.Null(named.Find(Screen(2, 200)));
        Assert.Null(named.Find(Screen(9, 200)));
    }

    [Fact]
    public void a_field_whose_label_takes_its_placeholder_is_the_same_one_only_while_nothing_else_changed()
    {
        static Element Make(string label, string value) =>
            new()
            {
                Kind = Kinds.TextView,
                Traits = Editing,
                Label = label,
                Value = value,
                Address = "0x1",
            };
        static Naming Named(Element field) => Naming.OfFocused([field])!;
        static bool IsSame(Element before, Element now) => Named(before).Find([now]) is not null;
        var (filled, empty) = (Make("Bio", "Hi"), Make("Bio About you", ""));
        Assert.True(IsSame(filled, empty) && IsSame(empty, filled));
        Assert.True(IsSame(Make("", "Hi"), Make("About you", ""))); // it has no label of its own
        static Element Secure(Element element) => element with { Traits = element.Traits | (1UL << 24) };
        // It hides its text no longer, or does now.
        Assert.False(IsSame(Secure(filled), empty) || IsSame(filled, Secure(empty)));
        // A view that shows another field now.
        Assert.False(IsSame(filled, Make("Biography", "")) || IsSame(filled, Make("Bio About you", "Hi")));
        Assert.False(IsSame(filled, empty with { Address = "0x2" })); // another field
        // Without an address the identifier tells, unless another field has the same.
        static Element By(string identifier, Element element) => element with { Address = "", Identifier = identifier };
        Assert.True(IsSame(By("bio", filled), By("bio", empty)));
        Assert.False(IsSame(By("", filled), By("", empty)));
        Assert.Null(Named(By("bio", filled)).Find([By("bio", empty), By("bio", filled) with { Traits = 0 }]));
    }

    [Fact]
    public void only_text_that_lost_characters_is_typed_again()
    {
        static Element Make(ushort kind, string value) =>
            new()
            {
                Kind = kind,
                Value = value,
                Placeholder = "Name",
            };
        static Typed Read(string text, string value) => CoreField.Compare(text, "", "", Make(Kinds.TextField, value));
        Assert.Equal(Typed.Whole, Read("q -- 42", "q -- 42"));
        Assert.Equal(Typed.Garbled, Read("q -- 42", "q -- 2"));
        Assert.Equal(Typed.Garbled, Read("q -- 42", "q --42 "));
        Assert.Equal((Typed.Nothing, Typed.Nothing), (Read("q", ""), Read("q", "Name")));
        // What the app formats or changes, and what it sent off.
        Assert.Equal(Typed.Whole, Read("5551234", "555-1234"));
        Assert.Equal(Typed.Whole, Read("ab1", "AB1"));
        Assert.Equal(Typed.Whole, Read("hello\n", ""));
        Assert.Equal(Typed.Unsure("ada"), Read("Ada", "ada"));
        // A field that is full, unless keys are still on their way.
        Assert.Equal(Typed.Start("56"), Read("123456", "1234"));
        static Typed Secret(string value) => CoreField.Compare("1234", "", "", Make(Kinds.SecureTextField, value));
        Assert.Equal((Typed.Whole, Typed.Start("4"), Typed.Nothing), (Secret("••••"), Secret("•••"), Secret("")));
    }

    [Fact]
    public void an_unchanged_field_took_the_paste_only_where_its_placeholder_is_the_same_words()
    {
        static Element Make(string value, string placeholder) =>
            new()
            {
                Kind = Kinds.TextField,
                Value = value,
                Placeholder = placeholder,
            };
        static bool Took(Element before, Element now, bool isRead) => CoreField.TookPaste(before, now, "żółć", isRead);
        Assert.True(Took(Make("Name", "Name"), Make("żółć", "Name"), false));
        var (hint, held) = (Make("żółć", "żółć"), Make("żółć", "Name"));
        Assert.Equal((false, true), (Took(hint, hint, false), Took(hint, hint, true)));
        Assert.False(Took(held, held, true)); // it held the text before, and refused the paste
        Assert.Equal(
            [false, true],
            new[] { false, true }.Select(isRead => CoreField.TookPaste(null, null, "żółć", isRead))
        );
    }

    [Fact]
    public void keys_need_a_field_with_the_focus_or_a_keyboard_for_one_that_hides()
    {
        var call = new CoreCall("type", TimeSpan.FromSeconds(60), new CancelToken());
        foreach (var (focus, keyboard, takesKeys) in new[] { (9, false, false), (0, false, true), (9, true, true) })
        {
            var form = Form.Holding("");
            (form.Focus, form.KeyboardShown) = (focus, keyboard);
            DriverErrorCode? code = null;
            try
            {
                form.NeedFocus(call);
            }
            catch (DriverFailureException failure)
            {
                code = failure.Failure.Code;
            }

            Assert.True(
                code == (takesKeys ? null : DriverErrorCode.ElementNotActionable),
                $"focus {focus}, keyboard {keyboard}"
            );
        }
    }

    [Fact]
    public void a_form_that_changes_while_the_keyboard_is_attached_gets_no_key()
    {
        Action<Form, int> moves = (form, _) => form.Focus = 1;
        Action<Form, int> blurs = (form, _) => form.Focus = 9;
        Action<Form, int> reveals = (form, _) => form.Secure = false;
        foreach (var onSwitch in new[] { moves, blurs, reveals })
        {
            var form = Form.Holding("old");
            (form.Secure, form.OnSwitch) = (true, onSwitch);
            var failure = Failure(() => form.Fill("Secret1!")); // the password has no field to go to
            Assert.Equal((DriverErrorCode.ElementNotActionable, 1, 0), (failure.Code, form.Switches, form.Keys));
            Assert.Equal(["old", ""], form.Values);
            Assert.False(form.Selected);
            Assert.DoesNotContain("Secret1!", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void a_password_whose_focus_moved_on_before_the_first_look_goes_nowhere()
    {
        Action<Form> movesOn = form => form.Focus = 1;
        Action<Form> reveals = form => (form.Focus, form.Secure) = (0, false);
        foreach (var tap in new[] { movesOn, reveals })
        {
            var form = Form.Holding("");
            (form.Secure, form.Focus) = (true, 9);
            var failure = Failure(() => form.TapAndFill("secret12", true, tap)); // the field it was for has no focus
            Assert.Equal((DriverErrorCode.ElementNotActionable, 0), (failure.Code, form.Keys));
            Assert.Equal(["", ""], form.Values);
        }

        // Either field may get a secret when it is the one that was tapped.
        foreach (var secure in new[] { true, false })
        {
            var form = Form.Holding("");
            (form.Secure, form.Focus) = (secure, 1);
            form.TapAndFill("secret12", true, tapped => tapped.Focus = 0);
            Assert.Equal(["secret12", ""], form.Values);
        }
    }

    [Fact]
    public void a_react_native_field_with_several_lines_is_cleared_and_filled_and_its_secret_goes_to_no_other()
    {
        static Form Of(string value)
        {
            var form = Form.Holding(value);
            (form.Hint, form.Focus) = ("Tell us a bit about yourself", 1);
            return form;
        }

        Action<Form> taps = form => form.Focus = 0;
        foreach (var sensitive in new[] { false, true })
        {
            foreach (var (old, text) in new[] { ("One cool hacker", ""), ("", "secret"), ("old", "secret") })
            {
                var form = Of(old);
                form.TapAndFill(text, sensitive, taps);
                Assert.Equal([text, ""], form.Values);
            }
        }

        var full = Of("");
        full.Full = 4;
        var failure = Failure(() => full.TapAndFill("secret12", true, taps)); // the app moved on after four keys
        Assert.Equal(DriverErrorCode.ElementNotActionable, failure.Code);
        Assert.Equal(["secr", ""], full.Values);
    }

    [Fact]
    public void text_that_is_the_same_as_the_placeholder_is_replaced_too()
    {
        foreach (var dropsShift in new[] { true, false })
        {
            foreach (var text in new[] { "ada", "Ada", "Name", "" })
            {
                var form = Form.Holding("Name");
                (form.Placeholder, form.DropsShiftNow) = ("Name", dropsShift);
                form.Fill(text);
                Assert.Equal(text, form.Values[0]);
            }

            var secret = Form.Holding("abc");
            (secret.Secure, secret.Placeholder, secret.DropsShiftNow) = (true, "•••", dropsShift);
            secret.Fill("secret12"); // dots are no sign of an empty field
            Assert.Equal("secret12", secret.Values[0]);
        }

        // An empty field gets the text alone, whatever it looks like.
        foreach (var text in new[] { "ada", "tame" })
        {
            var form = Form.Holding("");
            form.Placeholder = "tame";
            form.Fill(text); // it is empty
            Assert.Equal((text, text.Length, 0), (form.Values[0], form.Keys, form.Switches));
        }
    }

    [Fact]
    public void a_retry_goes_to_the_same_field_or_nowhere()
    {
        // The text needs no Shift, so the keyboard is attached only once a key was lost.
        var form = Form.Holding("");
        (form.Loses, form.OnSwitch) = (1, (switched, _) => switched.Focus = 1);
        var failure = Failure(() => form.Fill("tester")); // the field has no focus
        Assert.Equal(DriverErrorCode.ElementNotActionable, failure.Code);
        Assert.Equal(["tster", ""], form.Values);
        var again = Form.Holding("");
        again.Loses = 1;
        again.Fill("tester"); // it is typed again
        Assert.Equal("tester", again.Values[0]);
    }

    [Fact]
    public void a_lost_only_space_is_typed_again_and_a_sign_the_field_drops_is_no_failure()
    {
        // The last case loses the last key, and the end typed after it leaves the space out.
        foreach (var (text, lost) in new[] { ("john smith", 4), ("hello.", 5), ("john smith", 9) })
        {
            var form = Form.Holding("");
            form.Loses = lost;
            form.Fill(text); // it is typed again
            Assert.Equal(text, form.Values[0]);
        }

        Func<string, string, string> digits = (_, next) => new string(next.Where(char.IsAsciiDigit).ToArray());
        foreach (var lost in new int?[] { null, 4 })
        {
            var form = Form.Holding("");
            (form.Shows, form.Loses) = (digits, lost);
            form.Fill("12-34"); // the field takes digits alone
            Assert.Equal("1234", form.Values[0]);
        }
    }

    [Fact]
    public void a_password_that_lost_its_field_on_the_way_is_no_success_unless_its_last_key_sent_it_off()
    {
        var form = Form.Holding("");
        (form.Secure, form.Full) = (true, 4);
        var failure = Failure(() => form.Fill("secret12")); // the rest went to the other field
        Assert.Equal(DriverErrorCode.ElementNotActionable, failure.Code);
        Assert.Equal(["secr", ""], form.Values); // no key after that is typed
        // It lost a key before the last one, so what was sent off is not the password.
        var lossy = Form.Holding("");
        (lossy.Secure, lossy.Full, lossy.Loses) = (true, 3, 1);
        Assert.Equal(DriverErrorCode.ElementNotActionable, Failure(() => lossy.Fill("1234")).Code); // only 134 was sent off
        var sent = Form.Holding("");
        (sent.Secure, sent.Full) = (true, 4);
        sent.Fill("1234"); // the last digit sends it off
        Assert.Equal(["1234", ""], sent.Values);
    }

    [Fact]
    public void a_sensitive_text_in_a_plain_field_goes_to_no_other()
    {
        Action<Form> taps = form => form.Focus = 0;
        static Form Make()
        {
            var form = Form.Holding("");
            (form.Focus, form.Full) = (1, 4);
            return form;
        }

        var form = Make();
        var failure = Failure(() => form.TapAndFill("secret12", true, taps)); // the app moved on after four keys
        Assert.Equal(DriverErrorCode.ElementNotActionable, failure.Code);
        Assert.Equal(["secr", ""], form.Values);
        var sent = Make();
        sent.TapAndFill("1234", true, taps); // the last digit sends it off
        Assert.Equal(["1234", ""], sent.Values);
        // The retry and the end of a text are typed the same way.
        foreach (var lost in new[] { 1, 5 })
        {
            var lossy = Form.Holding("");
            (lossy.Focus, lossy.Loses) = (1, lost);
            lossy.TapAndFill("secret", true, taps); // what was lost is typed again
            Assert.Equal(["secret", ""], lossy.Values);
        }
    }

    [Fact]
    public void the_keyboard_is_attached_only_for_shift_or_for_text_that_stays()
    {
        Func<string, string, string> deletes = (_, next) => next;
        // An amount that is never empty.
        Func<string, string, string> amount = (_, next) => next.Length == 0 ? "0" : next;
        foreach (
            var (shows, text, switches) in new[]
            {
                (deletes, "ada", 0),
                (deletes, "", 0),
                (deletes, "Ada", 1),
                (amount, "12", 1),
            }
        )
        {
            var form = Form.Holding("old");
            form.Shows = shows;
            form.Fill(text);
            Assert.Equal((text, switches), (form.Values[0], form.Switches));
        }
    }

    [Fact]
    public void a_field_that_keeps_its_old_text_is_a_failure()
    {
        Func<string, string, string> refuses = (now, _) => now;
        Func<string, string, string> restores = (now, next) => next.Length == 0 ? "" : now;
        foreach (var (shows, putBack) in new[] { (refuses, (string?)null), (restores, "12") })
        {
            // What it holds is also the start of the second text, as in a field that is full.
            foreach (var text in new[] { "21", "123" })
            {
                var form = Form.Holding("12");
                (form.Shows, form.PutBack) = (shows, putBack);
                var failure = Failure(() => form.Fill(text)); // it still holds 12
                Assert.Equal((DriverErrorCode.ElementNotActionable, "12"), (failure.Code, form.Values[0]));
            }
        }
    }

    [Fact]
    public void a_field_that_shows_the_new_text_in_the_form_of_the_old_one_is_filled()
    {
        foreach (
            var (old, text, shown) in new[] { ("ADA", "ada", "ADA"), ("BOB", "ada", "ADA"), ("ADA", "Ada", "ADA") }
        )
        {
            var form = Form.Holding(old);
            form.Shows = (_, next) => next.ToUpperInvariant();
            form.Fill(text);
            Assert.Equal(shown, form.Values[0]);
        }
    }

    [Fact]
    public void a_previously_focused_field_that_only_moved_is_not_overwritten()
    {
        var form = Form.Holding("keep");
        var call = new CoreCall("fill", TimeSpan.FromSeconds(5), new CancelToken());
        var before = form.Shown(call);
        var touch = new Touch(before, new Point(100, 125), Sensitive: false);
        // Tapping field B leaves focus in field A, which shifts down when a banner appears above it.
        var moved = form.TakeFocus(touch, TimeSpan.FromMilliseconds(40), call, () => form.Offset = 40);
        Assert.Null(moved); // shifting the previously focused field must not count as newly focused
        Assert.Equal(["keep", ""], form.Values);
    }

    private static DriverFailure Failure(Action work) => Assert.Throws<DriverFailureException>(work).Failure;

    /// <summary>A form whose first field has the focus and is filled. A second, plain field is below it.</summary>
    private sealed class Form : CoreKeyboard
    {
        public bool Secure { get; set; }

        public string[] Values { get; } = ["", ""];

        public int Focus { get; set; }

        public bool Selected { get; private set; }

        public bool DropsShiftNow { get; set; } = true;

        public int Switches { get; private set; }

        public int Keys { get; private set; }

        /// <summary>What the first field shows once it was to change from one text to another.</summary>
        public Func<string, string, string> Shows { get; set; } = (_, next) => next;

        /// <summary>What the app does on its own when the hardware keyboard is attached for that many times.</summary>
        public Action<Form, int> OnSwitch { get; set; } = (_, _) => { };

        /// <summary>The length at which the first field hands the focus on.</summary>
        public int Full { get; set; } = int.MaxValue;

        /// <summary>The text the first field gets back after one look at it.</summary>
        public string? PutBack { get; set; }

        /// <summary>Which of all the keys gets lost.</summary>
        public int? Loses { get; set; }

        /// <summary>What the first field adds to its label while it is empty.</summary>
        public string Hint { get; set; } = "";

        /// <summary>What the first field shows as its value while it is empty.</summary>
        public string Placeholder { get; set; } = "";

        /// <summary>Vertical offset applied to all fields, simulating a banner pushing the form down.</summary>
        public double Offset { get; set; }

        public bool KeyboardShown { get; set; } = true;

        public static Form Holding(string value)
        {
            var form = new Form();
            form.Values[0] = value;
            return form;
        }

        public void Fill(string text)
        {
            var call = new CoreCall("fill", TimeSpan.FromSeconds(60), new CancelToken());
            var @params = new FillParams
            {
                Point = new Point(0, 0),
                Text = text,
                Sensitive = Secure,
            };
            var elements = Elements();
            var on = new Focused(CoreField.Focused(elements), Target.OfFocused(elements), Newly: false);
            FillField(text, @params, on, call);
        }

        /// <summary>Fills the first field after a tap on it, which moves the focus as <paramref name="tap"/> does.</summary>
        public void TapAndFill(string text, bool sensitive, Action<Form> tap)
        {
            var call = new CoreCall("fill", TimeSpan.FromSeconds(60), new CancelToken());
            var (before, at) = (Elements(), new Point(100, 25));
            var @params = new FillParams
            {
                Point = at,
                Text = text,
                Sensitive = sensitive,
            };
            var touch = new Touch(before, at, sensitive);
            var focused = TakeFocus(touch, TimeSpan.Zero, call, () => tap(this))
                ?? throw new DriverFailureException(DriverFailure.Engine("no field took the focus"));
            FillField(text, @params, focused, call);
        }

        public override IReadOnlyList<Element> Shown(CoreCall call)
        {
            var elements = Elements();
            if (Values[0].Length == 0 && PutBack is { } value)
            {
                Values[0] = value;
            }

            return elements;
        }

        public override bool ShowsKeyboard(IReadOnlyList<Element> shown) => KeyboardShown;

        public override void SelectAll(CoreCall call) => Selected = true;

        public override void DeleteLine(CoreCall call) => Change(_ => "");

        public override void Backspace(CoreCall call)
        {
            var selected = Selected;
            Change(value => !selected && value.Length > 0 ? value[..^1] : value);
        }

        public override void TypeKeys(IEnumerable<Rune> text, TimeSpan pace, CoreCall call)
        {
            foreach (var rune in text)
            {
                if (Loses != Keys)
                {
                    Change(value => value + rune);
                }

                Keys++;
            }
        }

        public override void Paste(string text, Target? target, CoreCall call) =>
            throw new DriverFailureException(DriverFailure.Unsupported("no clipboard"));

        public override bool DropsShift() => DropsShiftNow;

        public override T WithHardwareKeyboard<T>(CoreCall call, Func<T> work)
        {
            Switches++;
            OnSwitch(this, Switches);
            var before = DropsShiftNow;
            DropsShiftNow = false;
            try
            {
                return work();
            }
            finally
            {
                DropsShiftNow = before;
            }
        }

        private IReadOnlyList<Element> Elements()
        {
            Element Make(int at)
            {
                var secure = at == 0 && Secure;
                return new Element
                {
                    Kind = secure ? Kinds.SecureTextField : Kinds.TextField,
                    Traits = at == Focus ? Editing : 0,
                    Identifier = at.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Label = at == 0 && Values[0].Length == 0 ? Hint : "",
                    Address = $"0x{at}",
                    Frame = new Rect(0, (100.0 * at) + Offset, 200, 50),
                    Placeholder = at == 0 ? Placeholder : "",
                    Value =
                        at == 0 && Values[0].Length == 0 ? Placeholder
                        : secure ? new string('•', Values[at].Length)
                        : Values[at],
                };
            }

            return [Make(0), Make(1)];
        }

        private void Change(Func<string, string> edit)
        {
            var now = Values[Focus];
            var start = Selected ? "" : now;
            Selected = false;
            var next = edit(start);
            Values[Focus] = Focus == 0 ? Shows(now, next) : next;
            if (Focus == 0 && Values[0].Length >= Full)
            {
                Focus = 1;
            }
        }
    }
}
