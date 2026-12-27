using Clearlock.Core;

namespace Clearlock.Tests;

[TestClass]
public class LockPolicyTests
{
    [TestMethod]
    [DataRow(0, 0)] [DataRow(1, 0)] [DataRow(2, 0)] [DataRow(3, 30)] [DataRow(4, 0)] [DataRow(6, 60)]
    [DataRow(9, 120)] [DataRow(12, 240)] [DataRow(15, 300)] [DataRow(30, 300)]
    public void Every_third_failure_waits_longer_up_to_five_minutes(int failures, int seconds) =>
        Assert.AreEqual(seconds == 0 ? null : TimeSpan.FromSeconds(seconds), LockPolicy.ThrottleDelay(failures));

    [TestMethod]
    [DataRow(-1, 0)] [DataRow(0.3, 0.3)] [DataRow(1, 0.9)] [DataRow(double.NaN, 0.3)]
    public void Dimming_stays_between_0_and_90_percent(double value, double expected) =>
        Assert.AreEqual(expected, LockPolicy.ClampDim(value));

    [TestMethod]
    public void Only_windows_with_more_rights_cant_be_blocked()
    {
        const int low = 0x1000, medium = 0x2000, high = 0x3000;
        Assert.IsTrue(LockPolicy.CanBlock(low, medium));
        Assert.IsTrue(LockPolicy.CanBlock(medium, medium));
        Assert.IsFalse(LockPolicy.CanBlock(high, medium));
        Assert.IsFalse(LockPolicy.CanBlock(null, medium)); // unknown is never assumed safe
    }

    [TestMethod]
    public void A_window_that_cant_be_blocked_locks_Windows()
    {
        Assert.AreEqual(FrontAction.LockWindows, LockPolicy.OnFront(canBlock: false, isHello: false, justLocked: false));
        Assert.AreEqual(FrontAction.MoveAway, LockPolicy.OnFront(canBlock: false, isHello: false, justLocked: true));
        foreach (var justLocked in new[] { true, false })
        {
            Assert.AreEqual(FrontAction.None, LockPolicy.OnFront(canBlock: true, isHello: false, justLocked));
            Assert.AreEqual(FrontAction.None, LockPolicy.OnFront(canBlock: false, isHello: true, justLocked));
        }
    }

    [TestMethod]
    public void An_administrator_prompt_locks_Windows_until_it_is_locked()
    {
        Assert.IsTrue(LockPolicy.LocksForPrompt(promptOpen: true, windowsLocked: false));
        Assert.IsFalse(LockPolicy.LocksForPrompt(promptOpen: true, windowsLocked: true));
        // Ctrl+Alt+Del: the protected screen without a prompt.
        Assert.IsFalse(LockPolicy.LocksForPrompt(promptOpen: false, windowsLocked: false));
    }

    [TestMethod]
    public void The_two_copies_share_no_names()
    {
        AppVariant a = AppVariant.Release, b = AppVariant.Dev;
        string[] names = [a.UnlockedEvent(1), b.UnlockedEvent(1), a.DisplayName, a.Id, a.RunningMutex, a.LockedMutex, a.DebugPipe,
                          b.DisplayName, b.Id, b.RunningMutex, b.LockedMutex, b.DebugPipe];
        Assert.AreEqual(names.Length, names.Distinct().Count());
        Assert.AreEqual(b, a.Other);
        Assert.AreEqual(a, b.Other);
    }

    [TestMethod]
    public void Dev_leaves_the_shortcut_to_the_release_while_it_runs()
    {
        Assert.IsTrue(AppVariant.Release.AnswersLockShortcut(true));
        Assert.IsFalse(AppVariant.Dev.AnswersLockShortcut(true));
        Assert.IsTrue(AppVariant.Dev.AnswersLockShortcut(false));
    }
}
