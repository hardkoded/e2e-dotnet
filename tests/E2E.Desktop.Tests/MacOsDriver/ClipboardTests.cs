// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/clipboard.rs</c>.</summary>
public sealed class ClipboardTests
{
    /// <summary>A pasteboard in memory: a change count and what it holds. Upstream's <c>Fake</c>.</summary>
    private sealed class Fake : IBoard
    {
        private long _count;
        private Contents _contents = Contents.Empty;

        public bool Refuse { get; set; }

        public static Fake Holding(string text)
        {
            var fake = new Fake();
            fake.Write(text);
            return fake;
        }

        public void Write(string text)
        {
            _count++;
            _contents = new Contents([
                [("public.utf8-plain-text", Encoding.UTF8.GetBytes(text))],
            ]);
        }

        public string Text() => Encoding.UTF8.GetString(_contents.Items[0][0].Data);

        public long ChangeCount() => _count;

        public Contents Save() => _contents;

        /// <summary>Clears, then writes <paramref name="contents"/> unless it refuses, as the general pasteboard does.</summary>
        public bool Restore(Contents contents)
        {
            _count++;
            _contents = Refuse ? Contents.Empty : contents;
            return !Refuse;
        }
    }

    /// <summary>One session's Copy: the keeper saves, the app writes <paramref name="text"/>, the keeper records the write.</summary>
    private static void Copy(Keeper keeper, Fake board, uint holder, string text)
    {
        var before = keeper.Before(board, holder).Count;
        board.Write(text);
        keeper.Wrote(before, board.ChangeCount());
    }

    [Fact]
    public void Puts_back_the_users_clipboard_when_the_session_ends()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        Copy(keeper, board, 1, "session again");
        Assert.Equal("session again", board.Text());
        Assert.Equal(Released.Restored, keeper.Release(board, 1));
        Assert.Equal("mine", board.Text());
        // Released once: a second release finds nothing to restore.
        Assert.Equal(Released.Kept, keeper.Release(board, 1));
    }

    [Fact]
    public void Keeps_what_the_user_copied_after_the_session()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        board.Write("newer of mine");
        Assert.Equal(Released.Replaced, keeper.Release(board, 1));
        Assert.Equal("newer of mine", board.Text());
    }

    [Fact]
    public void Saves_again_what_the_user_copied_between_two_of_the_sessions_copies()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        board.Write("newer of mine");
        Copy(keeper, board, 1, "session again");
        Assert.Equal(Released.Restored, keeper.Release(board, 1));
        Assert.Equal("newer of mine", board.Text());
    }

    [Fact]
    public void Writes_nothing_back_after_a_copy_that_copied_nothing()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        keeper.Before(board, 1);
        var count = board.ChangeCount();
        Assert.Equal(Released.Unchanged, keeper.Release(board, 1));
        Assert.Equal(count, board.ChangeCount());
    }

    [Fact]
    public void Restores_once_the_last_session_that_copied_ends()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "first session");
        // The second session's copy finds the first one's on the pasteboard, which is no user's.
        Copy(keeper, board, 2, "second session");
        Assert.Equal(Released.Kept, keeper.Release(board, 1));
        Assert.Equal("second session", board.Text());
        Assert.Equal(Released.Restored, keeper.Release(board, 2));
        Assert.Equal("mine", board.Text());
    }

    [Fact]
    public void A_key_refused_after_the_save_leaves_no_holder()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        // Session 2's press saved, then was cut off before its key: it takes its hold back.
        Assert.True(keeper.Before(board, 2).Added);
        keeper.Unhold(2);
        Assert.Equal(Released.Restored, keeper.Release(board, 1));
        Assert.Equal("mine", board.Text());
    }

    [Fact]
    public void A_session_whose_only_copy_was_refused_keeps_no_later_session_from_restoring()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Assert.True(keeper.Before(board, 1).Added);
        keeper.Unhold(1);
        // Nothing holds the saved items and no key wrote over them: they are not kept.
        Assert.False(keeper.IsKeeping);
        Copy(keeper, board, 2, "later session");
        Assert.Equal(Released.Restored, keeper.Release(board, 2));
        Assert.Equal("mine", board.Text());
    }

    [Fact]
    public void Ignores_a_session_that_never_copied()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        Assert.Equal(Released.Kept, keeper.Release(board, 7));
        Assert.Equal("session", board.Text());
    }

    [Fact]
    public void Says_so_when_the_pasteboard_takes_nothing_back()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        board.Refuse = true;
        var failure = Assert.Throws<Failure>(() => keeper.Release(board, 1));
        // The message names no content.
        Assert.DoesNotContain("mine", failure.Message, StringComparison.Ordinal);
        // The next release tries again, the same session's at dispose or another's, and no ended session holds it.
        board.Refuse = false;
        Assert.Equal(Released.Restored, keeper.Release(board, 2));
        Assert.Equal("mine", board.Text());
    }

    [Fact]
    public void A_session_copying_after_a_failed_restore_restores_when_it_ends()
    {
        var board = Fake.Holding("mine");
        var keeper = new Keeper();
        Copy(keeper, board, 1, "session");
        board.Refuse = true;
        Assert.Throws<Failure>(() => keeper.Release(board, 1));
        board.Refuse = false;
        Copy(keeper, board, 2, "later session");
        Assert.Equal(Released.Restored, keeper.Release(board, 2));
        Assert.Equal("mine", board.Text());
    }
}
