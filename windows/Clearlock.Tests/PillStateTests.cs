using Clearlock.Core;

namespace Clearlock.Tests;

[TestClass]
public class PillStateTests
{
    private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private void Type(PillState pill, string text)
    {
        foreach (var c in text) pill.Key(PillKey.Character, c, now);
    }

    [TestMethod]
    [DataRow(true)] [DataRow(false)]
    public void Only_a_double_click_opens_the_field_with_or_without_Hello(bool hello)
    {
        var pill = new PillState(hello, false);
        Assert.IsFalse(pill.FieldOpen);
        Type(pill, "stray");
        Assert.AreEqual(PillAction.None, pill.Key(PillKey.Return, '\r', now));
        pill.Click(1, now);
        Assert.IsFalse(pill.FieldOpen);
        Assert.AreEqual(0, pill.Password.Length);
        pill.Click(2, now);
        Assert.IsTrue(pill.FieldOpen);
    }

    [TestMethod]
    public void An_unused_field_closes_after_15_seconds_and_forgets_what_was_typed()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        now += TimeSpan.FromSeconds(14);
        Type(pill, "a"); // starts the 15 s over
        now += TimeSpan.FromSeconds(14);
        pill.Tick(now);
        Assert.IsTrue(pill.FieldOpen);
        now += TimeSpan.FromSeconds(1);
        Assert.IsTrue(pill.Tick(now));
        Assert.IsFalse(pill.FieldOpen);
        Assert.AreEqual(0, pill.Password.Length);
        Assert.IsNull(pill.NextTick(now));
    }

    [TestMethod]
    public void The_field_stays_open_during_a_check()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        Type(pill, "a");
        Assert.AreEqual(PillAction.Submit, pill.Key(PillKey.Return, '\r', now));
        now += TimeSpan.FromMinutes(1);
        pill.Tick(now);
        Assert.IsTrue(pill.FieldOpen);
        // Nothing can be typed or sent twice meanwhile.
        Assert.AreEqual(PillAction.None, pill.Key(PillKey.Return, '\r', now));
    }

    [TestMethod]
    public void Escape_clears_first_then_closes_the_field()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        Type(pill, "a");
        pill.Key(PillKey.Escape, '\0', now);
        Assert.IsTrue(pill.FieldOpen);
        pill.Key(PillKey.Escape, '\0', now);
        Assert.IsFalse(pill.FieldOpen);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void A_wrong_password_shows_briefly_and_can_be_retried(bool oneLine)
    {
        var pill = new PillState(false, oneLine);
        pill.Click(2, now);
        Type(pill, "a");
        pill.Key(PillKey.Return, '\r', now);
        pill.Rejected(now, null);
        Assert.IsNotNull(pill.Feedback);
        Assert.AreEqual(oneLine, pill.FeedbackInField);
        Assert.AreEqual(0, pill.Password.Length);
        Assert.AreEqual(PillState.FeedbackDuration, pill.NextTick(now));
        now += PillState.FeedbackDuration;
        pill.Tick(now);
        Assert.IsNull(pill.Feedback);
        Type(pill, "b");
        Assert.AreEqual(1, pill.Password.Length);
    }

    [TestMethod]
    public void A_wait_blocks_typing_counts_down_and_ends()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        pill.Rejected(now, now + TimeSpan.FromSeconds(30));
        for (var left = 30; left > 0; left--)
        {
            StringAssert.Contains(pill.Feedback!, $" {left} ");
            Type(pill, "a");
            Assert.AreEqual(0, pill.Password.Length);
            Assert.IsTrue(pill.FieldOpen);
            now += pill.NextTick(now)!.Value;
            pill.Tick(now);
        }
        Assert.IsNull(pill.WaitUntil);
        Assert.IsNull(pill.Feedback);
        Type(pill, "a");
        Assert.AreEqual(1, pill.Password.Length);
    }

    [TestMethod]
    public void Only_the_one_line_pill_hints_on_hover_and_feedback_wins()
    {
        var tiny = new PillState(true, true) { Hovering = true };
        Assert.IsTrue(tiny.ShowsHoverHint);
        Assert.IsFalse(tiny.FieldOpen);
        tiny.Rejected(now, null);
        Assert.IsFalse(tiny.ShowsHoverHint);
        Assert.IsFalse(new PillState(true, false) { Hovering = true }.ShowsHoverHint);
    }

    [TestMethod]
    public void Nothing_ticks_while_the_pill_just_waits()
    {
        Assert.IsNull(new PillState(true, false).NextTick(now));
        Assert.IsNull(new PillState(false, true).NextTick(now));
    }

    [TestMethod]
    [DataRow(true)] [DataRow(false)]
    public void Only_opening_the_field_takes_all_typing(bool hello)
    {
        var pill = new PillState(hello, false);
        Type(pill, "a");
        Assert.IsFalse(pill.TakesAllTyping);
        pill.Click(1, now);
        Assert.IsFalse(pill.TakesAllTyping);
        pill.Click(2, now);
        Assert.IsTrue(pill.TakesAllTyping);
    }

    [TestMethod]
    [DataRow(true)] [DataRow(false)]
    public void Agents_get_their_typing_back_after_15_unused_seconds(bool hello)
    {
        var pill = new PillState(hello, false);
        pill.Click(2, now);
        now += TimeSpan.FromSeconds(14);
        Type(pill, "a");
        now += TimeSpan.FromSeconds(14);
        pill.Tick(now);
        Assert.IsTrue(pill.TakesAllTyping);
        Assert.AreEqual(TimeSpan.FromSeconds(1), pill.NextTick(now));
        now += TimeSpan.FromSeconds(1);
        Assert.IsTrue(pill.Tick(now));
        Assert.IsFalse(pill.TakesAllTyping);
        Assert.AreEqual(0, pill.Password.Length);
        Assert.IsFalse(pill.FieldOpen);
        Assert.IsNull(pill.NextTick(now));
    }

    [TestMethod]
    public void Typing_during_and_after_a_wait_stays_out_of_the_apps()
    {
        var pill = new PillState(false, false);
        pill.Click(2, now);
        pill.Rejected(now, now + TimeSpan.FromSeconds(30));
        // Nobody types for most of it, longer than an unused field stays open.
        for (var i = 0; i < 30; i++) { now += TimeSpan.FromSeconds(1); pill.Tick(now); Assert.IsTrue(pill.TakesAllTyping); }
        Type(pill, "a");
        Assert.AreEqual(1, pill.Password.Length);
    }

    [TestMethod]
    public void Escape_on_an_empty_field_gives_agents_their_typing_back()
    {
        var pill = new PillState(false, false);
        pill.Click(2, now);
        Type(pill, "a");
        pill.Key(PillKey.Escape, '\0', now);
        Assert.IsTrue(pill.TakesAllTyping);
        pill.Key(PillKey.Escape, '\0', now);
        Assert.IsFalse(pill.TakesAllTyping);
        Assert.IsFalse(pill.FieldOpen);
    }

    [TestMethod]
    public void Opening_Hello_closes_the_password_field_so_a_PIN_goes_to_Hello()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        Type(pill, "abc");
        Assert.IsTrue(pill.OpenHello());
        Assert.IsFalse(pill.TakesAllTyping);
        Assert.AreEqual(0, pill.Password.Length);
        Assert.IsFalse(pill.OpenHello()); // never two at once
        pill.Click(2, now);
        Assert.IsFalse(pill.FieldOpen);
        pill.HelloEnded(false, now);
        Assert.IsNull(pill.Feedback); // cancelling isn't a problem
        pill.Click(2, now);
        Assert.IsTrue(pill.FieldOpen);
    }

    [TestMethod]
    public void Without_Hello_the_icon_does_nothing_until_Windows_says_its_there()
    {
        var pill = new PillState(false, false);
        Assert.IsFalse(pill.OpenHello());
        pill.HelloAvailable = true;
        Assert.IsTrue(pill.OpenHello());
        pill.HelloEnded(true, now);
        Assert.IsNotNull(pill.Feedback);
        Assert.AreEqual(PillState.FeedbackDuration, pill.NextTick(now));
    }

    [TestMethod]
    public void Ctrl_A_replaces_everything_with_what_comes_next()
    {
        var pill = new PillState(true, false);
        pill.Click(2, now);
        Type(pill, "wrong");
        pill.Key(PillKey.SelectAll, '\0', now);
        pill.Key(PillKey.Other, '\0', now); // letting go of the keys changes nothing
        pill.Key(PillKey.Backspace, '\0', now);
        Assert.AreEqual(0, pill.Password.Length);
        Type(pill, "wrong");
        pill.Key(PillKey.SelectAll, '\0', now);
        Type(pill, "ab");
        CollectionAssert.AreEqual("ab\0".ToCharArray(), pill.Password.CopyForChecking());
        pill.Key(PillKey.Backspace, '\0', now);
        Assert.AreEqual(1, pill.Password.Length);
    }

    [TestMethod]
    public void The_password_is_wiped_not_just_hidden()
    {
        var buffer = new PasswordBuffer();
        foreach (var c in "p\n🔑") buffer.Append(c);
        Assert.AreEqual(3, buffer.Length); // the line break is ignored
        CollectionAssert.AreEqual("p🔑\0".ToCharArray(), buffer.CopyForChecking());
        buffer.Backspace(); // the whole emoji
        Assert.AreEqual(1, buffer.Length);
        buffer.Clear();
        CollectionAssert.AreEqual(new[] { '\0' }, buffer.CopyForChecking());
    }

    [TestMethod]
    public void The_password_cant_overflow()
    {
        var buffer = new PasswordBuffer();
        for (var i = 0; i < PasswordBuffer.Capacity + 5; i++) buffer.Append('a');
        Assert.AreEqual(PasswordBuffer.Capacity, buffer.Length);
    }
}
