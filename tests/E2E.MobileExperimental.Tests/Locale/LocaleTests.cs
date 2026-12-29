// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Subject = E2E.MobileExperimental.Locale;

namespace E2E.MobileExperimental.Tests.Locale;

/// <summary>.NET-only: <c>Intl.getCanonicalLocales</c>'s aliases, which .NET has no equivalent of. No upstream <c>it</c> covers them.</summary>
public sealed class LocaleTests
{
    [Theory]
    [InlineData("fr-fr", "fr-FR")]
    [InlineData("ZH-HANS-cn", "zh-Hans-CN")]
    [InlineData("iw-IL", "he-IL")]
    [InlineData("eng-US", "en-US")]
    [InlineData("cmn", "zh")]
    [InlineData("sh-BA", "sr-Latn-BA")]
    [InlineData("sh-Cyrl", "sr-Cyrl")]
    [InlineData("en-BU", "en-MM")]
    [InlineData("ru-SU", "ru-RU")]
    [InlineData("az-810", "az-AZ")]
    [InlineData("az-Arab-SU", "az-Arab-RU")]
    [InlineData("und-Qaai", "und-Zinh")]
    [InlineData("sgn-US", "ase")]
    [InlineData("tw", "tw")]
    [InlineData("tw-GH", "ak-GH")]
    [InlineData("TW", "ak")]
    [InlineData("sv-aaland", "sv-AX")]
    [InlineData("hy-arevmda", "hyw")]
    [InlineData("no-nynorsk", "nn")]
    public void Canonicalizes_a_locale_as_Intl_does(string locale, string canonical) =>
        Assert.Equal(canonical, Subject.RequireLocale(locale));

    [Theory]
    [InlineData("en_US")]
    [InlineData("de-DE-u-co-phonebk")]
    [InlineData("sl-rozaj")]
    [InlineData("en-guoyu")]
    [InlineData("en-aaland-aaland")]
    public void Refuses_what_is_no_language_script_and_region(string locale) =>
        Assert.Equal("INVALID_ARGUMENT", Assert.Throws<TestException>(() => Subject.RequireLocale(locale)).Code);
}
