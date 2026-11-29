// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

// The tests drive a real macOS app, and the agent test needs a model login.
[assembly: Category("RealModel")]
[assembly: Category("MacOS")]
// One app at a time: keys and the pointer go to the app in front.
[assembly: NonParallelizable]
