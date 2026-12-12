// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.MacOs;

/// <summary>One element a ref names, and where it was read.</summary>
internal sealed record Entry(Element Element, int Pid, Home Home) : IRefEntry;
