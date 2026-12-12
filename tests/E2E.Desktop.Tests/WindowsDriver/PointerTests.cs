// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/actions/pointer.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class PointerTests
{
    private static readonly bool[] s_none = [false, false, false, false];

    /// <summary>The reads of the four patterns, where a null one is a read that fails with <c>APP_UNRESPONSIVE</c>.</summary>
    private static IEnumerable<bool> Reads(params bool?[] offers) =>
        offers.Select(offered => offered ?? throw Failure.Refused(Codes.AppUnresponsive, "stalled"));

    [WindowsOnlyFact]
    public void Counts_a_control_by_its_patterns_or_by_its_type()
    {
        // A Windows Forms combo box offers no pattern a press uses through its proxy; its type counts it.
        Assert.True(Actions.TakesPress(s_none, () => UiaIds.ComboBox));
        Assert.True(Actions.TakesPress(s_none, () => UiaIds.Edit));
        Assert.True(Actions.TakesPress(s_none, () => UiaIds.ListItem));
        // Any one pattern counts, whatever the type.
        Assert.True(Actions.TakesPress([false, false, true, false], () => UiaIds.TextControl));
        Assert.True(Actions.TakesPress([false, false, false, true], () => null));
        // Content: a label or a pane that offers none.
        Assert.False(Actions.TakesPress(s_none, () => UiaIds.TextControl));
        Assert.False(Actions.TakesPress(s_none, () => UiaIds.Pane));
        Assert.False(Actions.TakesPress(s_none, () => null));
    }

    [WindowsOnlyFact]
    public void Stops_reading_at_the_first_pattern_offered_and_fails_on_a_read_before_it()
    {
        // Reads after a pattern that answers are not made, so they cannot fail it.
        Assert.True(
            Actions.TakesPress(Reads(true, null), () => throw new InvalidOperationException("no control type is read"))
        );
        // A read that fails before any answer fails the check: the element may be a control.
        var unread = Assert.Throws<Failure>(() => Actions.TakesPress(Reads(false, null, true), () => null));
        Assert.Equal(Codes.AppUnresponsive, unread.Code);
        var controlType = Assert.Throws<Failure>(() =>
            Actions.TakesPress(s_none, () => throw Failure.Refused(Codes.ActionFailed, "no type"))
        );
        Assert.Equal(Codes.ActionFailed, controlType.Code);
    }

    [WindowsOnlyFact]
    public void Refuses_a_content_click_on_a_control_or_on_an_element_it_cannot_read()
    {
        Actions.ContentFree(() => false);
        var control = Assert.Throws<Failure>(() => Actions.ContentFree(() => true));
        Assert.Equal((Codes.ActionFailed, Delivery.NotDelivered), (control.Code, control.Delivery));
        var read = Assert.Throws<Failure>(() =>
            Actions.ContentFree(() => throw Failure.Refused(Codes.AppUnresponsive, "stalled"))
        );
        Assert.Equal(Codes.AppUnresponsive, read.Code);
    }

    [WindowsOnlyFact]
    public void Reads_a_stalled_read_as_a_retryable_unresponsive_app()
    {
        var stalled = Actions.Unread(Uia.TimedOut, "timed out");
        Assert.Equal((Codes.AppUnresponsive, Delivery.NotDelivered), (stalled.Code, stalled.Delivery));
        Assert.Equal(Failure.Retryable, stalled.Details);
        var failed = Actions.Unread(unchecked((int)0x80004005), "Unspecified error");
        Assert.Equal((Codes.ActionFailed, Delivery.NotDelivered), (failed.Code, failed.Delivery));
        Assert.EndsWith("Unspecified error", failed.Message);
    }
}
