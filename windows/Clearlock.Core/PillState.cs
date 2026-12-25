namespace Clearlock.Core;

public enum PillKey { Character, Backspace, ClearAll, SelectAll, Escape, Return, Other }

public enum PillAction { None, Redraw, Submit }

/// <summary>
/// The pill's behavior without any drawing: when the password field opens and closes, what
/// typing does, and what the title line says. The caller passes the time in, so tests need no waiting.
/// </summary>
public sealed class PillState(bool helloAvailable, bool oneLine)
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan FeedbackDuration = TimeSpan.FromSeconds(4);
    public const string Title = "Locked by Clearlock";
    public const string HoverHint = "Double-click to type";

    /// <summary>Known a moment after the lock starts, once Windows has answered.</summary>
    public bool HelloAvailable { get; set; } = helloAvailable;
    /// <summary>While Windows' own Hello window is open.</summary>
    public bool HelloOpen { get; private set; }

    public PasswordBuffer Password { get; } = new();
    /// <summary>Opens only on a double-click, with or without Windows Hello.</summary>
    public bool FieldOpen { get; private set; }
    public bool Verifying { get; private set; }
    /// <summary>After Ctrl+A: the next character or Backspace replaces everything.</summary>
    public bool AllSelected { get; private set; }
    public bool Hovering { get; set; }
    public string? Feedback { get; private set; }
    public DateTimeOffset? WaitUntil { get; private set; }

    /// <summary>While the field is open, all typing goes to it, whoever it comes from: an owner
    /// using a shared keyboard looks just like an agent. Also during a check or a wait, so a
    /// password never lands in an app while the field is there to be typed in.</summary>
    public bool TakesAllTyping => FieldOpen;

    private DateTimeOffset? idleDeadline;
    private DateTimeOffset? feedbackDeadline;

    public bool ShowsLockSymbol => !HelloAvailable;
    /// <summary>On the one-line pill the open field covers the title, so feedback goes inside it.</summary>
    public bool FeedbackInField => Feedback != null && oneLine && FieldOpen;
    public bool ShowsHoverHint => oneLine && Hovering && !FieldOpen && Feedback == null;
    public string TitleText => Feedback ?? (ShowsHoverHint ? HoverHint : Title);
    public string HelperText => HelloAvailable
        ? "Click fingerprint, or double-click to type"
        : "Double-click to type your password";

    /// <summary>A click on the fingerprint. Returns whether to open Windows' Hello window. The
    /// password field closes, so a PIN typed on a shared keyboard goes to that window.</summary>
    public bool OpenHello()
    {
        if (!HelloAvailable || HelloOpen || Verifying) return false;
        CloseField();
        return HelloOpen = true;
    }

    /// <summary>The Hello window closed without unlocking.</summary>
    /// <param name="problem">Whether Windows couldn't do it, rather than the owner cancelling.</param>
    public void HelloEnded(bool problem, DateTimeOffset now)
    {
        HelloOpen = false;
        if (!problem || WaitUntil != null) return;
        Feedback = oneLine ? "Hello unavailable" : "Windows Hello is unavailable";
        feedbackDeadline = now + FeedbackDuration;
    }

    public PillAction Click(int clickCount, DateTimeOffset now)
    {
        if (HelloOpen) return PillAction.None;
        if (FieldOpen)
        {
            RestartIdle(now);
            return PillAction.None;
        }
        // A single click, like a stray tap, never opens the field.
        if (clickCount < 2) return PillAction.None;
        FieldOpen = true;
        RestartIdle(now);
        return PillAction.Redraw;
    }

    public PillAction Key(PillKey key, char character, DateTimeOffset now)
    {
        // Typing never opens the field, and does nothing during a check or a wait.
        if (!FieldOpen || Verifying || WaitUntil > now) return PillAction.None;
        RestartIdle(now);
        if (key == PillKey.Other) return PillAction.None;
        if (key == PillKey.SelectAll)
        {
            AllSelected = Password.Length > 0;
            return PillAction.Redraw;
        }
        var replaces = AllSelected && (key is PillKey.Character or PillKey.Backspace);
        AllSelected = false;
        if (replaces) Password.Clear();
        switch (key)
        {
            case PillKey.Character:
                if (!Password.Append(character)) return PillAction.None;
                break;
            case PillKey.Backspace: if (!replaces) Password.Backspace(); break;
            case PillKey.ClearAll: Password.Clear(); break;
            case PillKey.Escape:
                if (Password.Length > 0) Password.Clear();
                else CloseField();
                break;
            case PillKey.Return:
                if (Password.Length == 0) return PillAction.None;
                Verifying = true;
                return PillAction.Submit;
            default: return PillAction.None;
        }
        if (FeedbackInField) ClearFeedback();
        return PillAction.Redraw;
    }

    public void Rejected(DateTimeOffset now, DateTimeOffset? waitUntil)
    {
        Verifying = AllSelected = false;
        Password.Clear();
        WaitUntil = waitUntil;
        if (waitUntil is { } until) ShowWait(until - now);
        else
        {
            Feedback = oneLine ? "Wrong password" : "Incorrect password";
            feedbackDeadline = now + FeedbackDuration;
        }
        RestartIdle(now);
    }

    /// <summary>Call when <see cref="NextTick"/> is due. Returns whether anything visible changed.</summary>
    public bool Tick(DateTimeOffset now)
    {
        var changed = false;
        if (WaitUntil is { } until)
        {
            if (until > now) ShowWait(until - now);
            else { WaitUntil = null; ClearFeedback(); RestartIdle(now); }
            changed = true;
        }
        else if (feedbackDeadline <= now) { ClearFeedback(); changed = true; }
        if (idleDeadline <= now)
        {
            // Never closes during a check or a wait; it tries again later.
            if (Verifying || WaitUntil != null) RestartIdle(now);
            else { CloseField(); changed = true; }
        }
        return changed;
    }

    /// <summary>When something next changes by itself, or null when nothing will, so no timer
    /// runs unless it's needed.</summary>
    public TimeSpan? NextTick(DateTimeOffset now)
    {
        DateTimeOffset? next = idleDeadline;
        if (feedbackDeadline is { } f && (next is null || f < next)) next = f;
        if (WaitUntil is { } wait)
        {
            // Exactly when the number shown (whole seconds, rounded up) changes.
            var left = Math.Max((wait - now).Ticks, 0);
            var second = now + TimeSpan.FromTicks(left == 0 ? 0 : (left - 1) % TimeSpan.TicksPerSecond + 1);
            if (next is null || second < next) next = second;
        }
        if (next is not { } at) return null;
        return at > now ? at - now : TimeSpan.Zero;
    }

    private void ShowWait(TimeSpan left)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
        Feedback = oneLine ? $"Wait {seconds} s" : $"Try again in {seconds} s";
        feedbackDeadline = null;
    }

    private void ClearFeedback() { Feedback = null; feedbackDeadline = null; }

    private void CloseField()
    {
        if (FeedbackInField) ClearFeedback();
        FieldOpen = AllSelected = false;
        Password.Clear();
        idleDeadline = null;
    }

    private void RestartIdle(DateTimeOffset now) =>
        idleDeadline = FieldOpen ? now + IdleTimeout : null;
}
