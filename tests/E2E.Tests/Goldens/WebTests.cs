// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Goldens;

/// <summary><c>describe('web')</c> of upstream's <c>goldens.test.ts</c>: the reference intake, whose reads are the golden files.</summary>
[Collection(BrowserCollection.Name)]
public sealed class WebTests(WebFixture fixture) : IntakeGoldensTests(fixture), IClassFixture<WebFixture>;
