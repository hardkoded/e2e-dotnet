// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Electron.Tests.Support;

/// <summary>
/// A desktop native driver whose answers a test scripts for the calls the Electron menu and native keys make, and whose
/// accessibility a test sets. The calls no Electron test makes fail it. .NET-only: upstream's <c>fakeDriver</c> of
/// <c>desktop-driver.test.ts</c> is a hand-made object cast to the driver interface.
/// </summary>
internal sealed class FakeDesktopDriver : IDesktopDriver
{
    private uint _nextInputId;

    /// <summary>What <c>status</c> answers for accessibility.</summary>
    public bool Accessibility { get; set; } = true;

    /// <summary>The input ids <c>cancelInput</c> was called with, in order.</summary>
    public List<uint> Cancelled { get; } = [];

    /// <summary>Answers <c>menuBar</c>, when set.</summary>
    public Func<int, int, Task<Envelope<IReadOnlyList<RawMenuItem>>>>? MenuBarHandler { get; set; }

    /// <summary>Answers <c>menuLevel</c>, when set.</summary>
    public Func<MenuLevelRequest, Task<Envelope<IReadOnlyList<RawMenuLevelItem>>>>? MenuLevelHandler { get; set; }

    /// <summary>Answers <c>menuClick</c>, when set.</summary>
    public Func<MenuClickRequest, Task<Envelope<Nothing>>>? MenuClickHandler { get; set; }

    /// <summary>Answers <c>press</c>, when set.</summary>
    public Func<PressRequest, Task<Envelope<Nothing>>>? PressHandler { get; set; }

    public string Version => "0.0.0-test";

    public DriverStatus Status() => new(Accessibility, true);

    public bool? ScreenLocked() => false;

    public long? ProcessStarted(int pid) => null;

    public Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token) => throw new NotSupportedException();

    public void ForgetProcess(int pid) { }

    public Task<Envelope<Launched>> LaunchAsync(LaunchRequest request) => throw new NotSupportedException();

    public Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId) =>
        throw new NotSupportedException();

    public Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs) =>
        throw new NotSupportedException();

    public Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request) =>
        throw new NotSupportedException();

    public bool? InDock(int pid) => throw new NotSupportedException();

    public Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid) => throw new NotSupportedException();

    public Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request) => throw new NotSupportedException();

    public Task<Envelope<Nothing>> ActAsync(ActRequest request) => throw new NotSupportedException();

    public Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs) =>
        throw new NotSupportedException();

    public Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request) =>
        throw new NotSupportedException();

    public bool? InDock(int pid) => throw new NotSupportedException();

    public uint InputId() => ++_nextInputId;

    public void CancelInput(uint inputId) => Cancelled.Add(inputId);

    public Task<Envelope<Nothing>> PressAsync(PressRequest request) =>
        PressHandler?.Invoke(request) ?? Task.FromResult(Envelope<Nothing>.Success(Nothing.Value));

    public Task<Envelope<Nothing>> CheckComboAsync(string combo) =>
        Task.FromResult(Envelope<Nothing>.Success(Nothing.Value));

    public Task<Envelope<Nothing>> FocusWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    ) => throw new NotSupportedException();

    public Task<Envelope<Nothing>> CloseWindowAsync(
        int pid,
        string windowId,
        uint? inputId = null,
        int? timeoutMs = null
    ) => throw new NotSupportedException();

    public Task<Envelope<Nothing>> PointerAsync(
        double x,
        double y,
        string kind,
        uint? inputId = null,
        int? timeoutMs = null,
        PointerTarget? target = null
    ) => throw new NotSupportedException();

    public Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request) =>
        throw new NotSupportedException();

    public Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs) =>
        MenuBarHandler?.Invoke(pid, timeoutMs) ?? Task.FromResult(Envelope<IReadOnlyList<RawMenuItem>>.Success([]));

    public Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request) =>
        MenuLevelHandler?.Invoke(request) ?? Task.FromResult(Envelope<IReadOnlyList<RawMenuLevelItem>>.Success([]));

    public Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request) =>
        MenuClickHandler?.Invoke(request) ?? Task.FromResult(Envelope<Nothing>.Success(Nothing.Value));

    public Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request) =>
        throw new NotSupportedException();

    public bool? InDock(int pid) => throw new NotSupportedException();

    public Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs) =>
        throw new NotSupportedException();
}
