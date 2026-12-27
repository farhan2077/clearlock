using System.Runtime.InteropServices;
using Windows.Win32.System.Power;
using Windows.Win32.UI.Shell;

namespace Clearlock;

/// <summary>The tray icon, the lock shortcut and the lock itself. All on the UI thread, with no
/// timers unless something on screen needs one.</summary>
internal sealed unsafe class App : NativeWindow
{
    private const uint TrayMessage = PInvoke.WM_APP + 10, CheckedMessage = PInvoke.WM_APP + 11, DebugMessage = PInvoke.WM_APP + 12,
        HelloReadyMessage = PInvoke.WM_APP + 13, HelloEndedMessage = PInvoke.WM_APP + 14;
    private const nuint StateTimer = 1, AnimationTimer = 2, FailsafeTimer = 3, HelloTimer = 4, FrontTimer = 5, PromptTimer = 6;
    private const int ShortcutId = 1, LockItem = 1, QuitItem = 2, TypingTestItem = 3, PasswordTestItem = 4;
    private const uint ReturnChoice = 0x0100 | 0x0080; // TPM_RETURNCMD | TPM_NONOTIFY
    private static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(0.25), ShakeTime = TimeSpan.FromSeconds(0.45);

    private readonly uint taskbarCreated;
    private readonly bool shortcutRegistered;
    private HICON icon;

    // Only while locked.
    private Mutex? lockedMutex;
    private PillState? state;
    private Pill? pill;
    private readonly List<DimLayer> dimming = [];
    private KeyTranslator? keys;
    private readonly List<DateTimeOffset> failures = [];
    private DateTimeOffset lockedAt;
    private int lockNumber;
    private HWND agentsWindow, helloWindow;
    private bool windowsLocked;
    private DateTimeOffset? fadeStart, shakeStart;
    private (uint Time, int X, int Y, int Count) lastClick;
    private PillOptions options = PillOptions.Default;

    private bool IsLocked => state != null;

    public static void Run()
    {
        var app = new App();
        MSG message;
        while (PInvoke.GetMessage(&message, default, 0, 0) > 0)
        {
            PInvoke.TranslateMessage(&message);
            PInvoke.DispatchMessage(&message);
        }
        app.RemoveTrayIcon();
    }

    private App()
    {
        // A hidden ordinary window: message-only windows miss display and taskbar changes.
        Create(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, WINDOW_STYLE.WS_POPUP, default, Program.Variant.DisplayName);
        taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
        // Awake, display included, for as long as Clearlock runs.
        PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_SYSTEM_REQUIRED | EXECUTION_STATE.ES_DISPLAY_REQUIRED);
        shortcutRegistered = PInvoke.RegisterHotKey(Handle, ShortcutId,
            HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_SHIFT | HOT_KEY_MODIFIERS.MOD_NOREPEAT, 'L');
        UpdateTrayIcon(add: true);
#if DEBUG
        DebugPipe.Listen(Handle, DebugMessage);
#endif
    }

    protected override LRESULT? OnMessage(uint message, WPARAM w, LPARAM l)
    {
        switch (message)
        {
            case PInvoke.WM_HOTKEY:
                if (Program.Variant.AnswersLockShortcut(IsRunning(Program.Variant.Other))) Lock();
                break;
            case InputHook.KeyMessage: OnKey((uint)w.Value, l.Value); break;
            case InputHook.ClickMessage: OnClick((uint)w.Value, (short)(l.Value & 0xFFFF), (short)(l.Value >> 16)); break;
            case InputHook.HoverMessage:
                if (state != null) { state.Hovering = w.Value != 0; pill!.Draw(); }
                break;
            // Answers about an earlier lock are ignored.
            case HelloReadyMessage:
                if (state != null && (int)l.Value == lockNumber) { state.HelloAvailable = w.Value != 0; pill!.Draw(); }
                break;
            case HelloEndedMessage: if ((int)l.Value == lockNumber) OnHelloEnded((Hello.Result)(int)w.Value); break;
            case CheckedMessage: OnChecked(w.Value != 0); break;
            case PInvoke.WM_TIMER: OnTimer(w.Value); break;
            // Signing in to Windows proves it's the owner. Without this, an administrator window
            // still in front would lock Windows again right away, over and over.
            case PInvoke.WM_WTSSESSION_CHANGE:
                if (w.Value == PInvoke.WTS_SESSION_LOCK) windowsLocked = true;
                if (w.Value == PInvoke.WTS_SESSION_UNLOCK && IsLocked) Unlock();
                break;
            case PInvoke.WM_DISPLAYCHANGE: if (IsLocked) BuildWindows(fade: false); break;
            // Asked to quit from outside, like by an uninstaller. Never while locked.
            case PInvoke.WM_CLOSE: if (!IsLocked) PInvoke.PostQuitMessage(0); break;
            case PInvoke.WM_SETTINGCHANGE: UpdateTrayIcon(); break;
            case TrayMessage:
                if ((uint)(l.Value & 0xFFFF) is PInvoke.WM_CONTEXTMENU or PInvoke.WM_LBUTTONUP) ShowMenu();
                break;
#if DEBUG
            case DebugMessage: DebugPipe.Handle(OnDebug); break;
#endif
            default:
                if (message == taskbarCreated && message != 0) UpdateTrayIcon(add: true);
                return null;
        }
        return new LRESULT(0);
    }

    // Lock

    private bool Lock()
    {
        if (IsLocked || IsHeld(Program.Variant.Other.LockedMutex)) return false;
        state = new PillState(helloAvailable: false, oneLine: options.Size == PillSize.Tiny);
        keys = new KeyTranslator();
        failures.Clear();
        lockedAt = DateTimeOffset.Now;
        try { BuildWindows(fade: true); }
        catch { Unlock(); throw; }
        // The pill's area is known before the hooks start, so no click on it is ever lost.
        if (!InputHook.Start(Handle) || !Watcher.Start() || !FrontWindow.Watch(() => CheckFront(justLocked: false), CheckPrompt)) { Unlock(); return false; }
        PInvoke.WTSRegisterSessionNotification(Handle, 0 /* this session */);
        CheckFront(justLocked: true);
        CheckPrompt();
        lockedMutex = new Mutex(false, Program.Variant.LockedMutex);
        UpdateTrayIcon();
        lockNumber++;
        Answer(HelloReadyMessage, Hello.IsAvailableAnswer);
#if DEBUG
        // While the prototype is being tried, a lock always ends by itself.
        PInvoke.SetTimer(Handle, FailsafeTimer, (uint)DebugPipe.Failsafe.TotalMilliseconds, null);
#endif
        return true;
    }

    /// <summary>Runs something slow and posts its answer for this lock back to the UI thread.</summary>
    private void Answer(uint message, Func<Task<int>> work)
    {
        var window = Address;
        var number = lockNumber;
        _ = Task.Run(work).ContinueWith(done => Post(window, message, done.Result, number));
    }

    private nint Address => (nint)Handle.Value;

    private static void Post(nint window, uint message, int answer, int number) =>
        PInvoke.PostMessage((HWND)window, message, new WPARAM((nuint)answer), new LPARAM(number));

    private void Unlock()
    {
        FrontWindow.Stop();
        InputHook.Stop();
        Watcher.Stop();
        PInvoke.WTSUnRegisterSessionNotification(Handle);
        windowsLocked = false;
        if (state is { HelloOpen: true }) Hello.Cancel();
        helloWindow = agentsWindow = default;
        foreach (var timer in new[] { StateTimer, AnimationTimer, FailsafeTimer, HelloTimer, FrontTimer, PromptTimer }) PInvoke.KillTimer(Handle, timer);
        fadeStart = shakeStart = null;
        CloseWindows();
        state?.Password.Clear();
        state = null;
        keys = null;
#if DEBUG
        typingTest = null;
        passwordTest = false;
#endif
        lockedMutex?.Dispose();
        lockedMutex = null;
        UpdateTrayIcon();
    }

    private void BuildWindows(bool fade)
    {
        CloseWindows();
        foreach (var display in Display.All()) dimming.Add(new DimLayer(display.Screen, options.Dim));
        pill = new Pill(state!, options, Display.UnderPointer());
#if DEBUG
        // Set wherever the pill is made, so a test always says it's a test.
        if (typingTest != null || passwordTest)
        {
            pill.TestPhrase = passwordTest ? "Test: your real password" : $"Test, type: {typingTest}";
            pill.ShowsTyping = !passwordTest;
            pill.Draw();
        }
#endif
        InputHook.PillArea = pill.Area;
        pill.ShowAll();
        fadeStart = fade ? DateTimeOffset.Now : null;
        if (fade) PInvoke.SetTimer(Handle, AnimationTimer, 15, null);
        else foreach (var layer in dimming) layer.Fade(1);
    }

    private void CloseWindows()
    {
        foreach (var layer in dimming) layer.Destroy();
        dimming.Clear();
        pill?.Close();
        pill = null;
    }

    // Input from the hook

    private void OnKey(uint key, nint details)
    {
        if (state == null) return;
        Span<char> text = stackalloc char[8];
        var kind = keys!.Translate(key, details, text, out var length);
        if ((details & (1 << 18)) != 0) return; // seen, but meant for an app
        var action = PillAction.None;
        if (kind == PillKey.Character)
            for (var i = 0; i < length; i++)
            {
                if (state.Key(kind, text[i], DateTimeOffset.Now) == PillAction.Redraw) action = PillAction.Redraw;
            }
        else action = state.Key(kind, '\0', DateTimeOffset.Now);
#if DEBUG
        if (typingTest != null)
            typingLog.Append($"{(VIRTUAL_KEY)key}/{details & 0xFFFF:X}{((details & (1 << 16)) != 0 ? "+" : "-")}{(length > 0 ? $"='{text[..length]}'" : "")} ");
#endif
        text.Clear();
        Apply(action);
    }

    private void OnClick(uint time, int x, int y)
    {
        if (state == null) return;
        var repeat = time - lastClick.Time <= PInvoke.GetDoubleClickTime()
            && Math.Abs(x - lastClick.X) <= PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDOUBLECLK)
            && Math.Abs(y - lastClick.Y) <= PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDOUBLECLK);
        lastClick = (time, x, y, repeat ? lastClick.Count + 1 : 1);
        if (pill!.IsHello(x, y) && state.HelloAvailable) { OpenHello(); return; }
        Apply(pill!.IsSubmit(x, y)
            ? state.Key(PillKey.Return, '\r', DateTimeOffset.Now)
            : state.Click(lastClick.Count, DateTimeOffset.Now));
    }

    private void Apply(PillAction action)
    {
#if DEBUG
        if (action == PillAction.Submit && typingTest != null) { FinishTypingTest(); return; }
        if (action == PillAction.Submit && passwordTest)
        {
            var tried = state!.Password.CopyForChecking();
            Unlock();
            passwordResult = "checking";
            Task.Run(() => passwordResult = PasswordCheck.TryEveryWay(tried));
            return;
        }
#endif
        if (action == PillAction.Submit)
        {
            var password = state!.Password.CopyForChecking();
            var window = (nint)Handle.Value;
            Task.Run(() =>
            {
                var ok = PasswordCheck.Verify(password);
                PInvoke.PostMessage((HWND)window, CheckedMessage, new WPARAM(ok ? 1u : 0u), default);
            });
        }
        if (action != PillAction.None) pill!.Draw();
        InputHook.PillTakesTyping = state!.TakesAllTyping;
        ScheduleTick();
    }

    // Windows the hook can't block

    private void CheckFront(bool justLocked)
    {
        if (!IsLocked || windowsLocked) return;
        var front = PInvoke.GetForegroundWindow();
        if (front.IsNull) return;
        var isHello = state!.HelloOpen && front == Hello.FindWindow();
        switch (LockPolicy.OnFront(FrontWindow.CanBlock(front), isHello, justLocked))
        {
            case FrontAction.MoveAway:
                Hello.Focus(FrontWindow.NextBlockable());
                // If it's still in front in a moment, Windows gets locked instead.
                PInvoke.SetTimer(Handle, FrontTimer, 300, null);
                break;
            case FrontAction.LockWindows:
                PInvoke.LockWorkStation();
                break;
        }
    }

    /// <summary>Someone at the PC could answer an administrator prompt, so Windows gets locked.</summary>
    private void CheckPrompt()
    {
        PInvoke.KillTimer(Handle, PromptTimer);
        if (!IsLocked || !LockPolicy.LocksForPrompt(FrontWindow.PromptOpen, windowsLocked)) return;
        PInvoke.LockWorkStation();
        PInvoke.SetTimer(Handle, PromptTimer, 500, null);
    }

    // Windows Hello

    private void OpenHello()
    {
        if (!state!.OpenHello()) return;
        agentsWindow = PInvoke.GetForegroundWindow();
        var owner = (nint)pill!.Handle.Value;
        Answer(HelloEndedMessage, () => Hello.AskAnswer(owner));
        // Watches for the window only while Hello is open, to give it the keyboard and know where it is.
        PInvoke.SetTimer(Handle, HelloTimer, 100, null);
        Apply(PillAction.Redraw);
    }

    private void WatchHello()
    {
        var window = Hello.FindWindow();
        InputHook.AllowHello(window, window.IsNull ? default : Hello.Area(window));
        // Once when it opens, and never again: the agents' work can still come to the front.
        if (!window.IsNull && window != helloWindow) Hello.Focus(window);
        helloWindow = window;
    }

    private void OnHelloEnded(Hello.Result result)
    {
        PInvoke.KillTimer(Handle, HelloTimer);
        InputHook.AllowHello(default, default);
        if (state is not { HelloOpen: true }) return;
        var agents = agentsWindow;
        if (result == Hello.Result.Verified) Unlock();
        else
        {
            state.HelloEnded(result == Hello.Result.Unavailable, DateTimeOffset.Now);
            helloWindow = default;
            Apply(PillAction.Redraw);
        }
        // The app the agents were working in gets the keyboard back.
        if (!agents.IsNull) Hello.Focus(agents);
    }

    private void OnChecked(bool correct)
    {
        // Ignores an answer that comes after the lock ended some other way.
        if (state is not { Verifying: true }) return;
        if (correct)
        {
            var attempts = failures.ToArray();
            Unlock();
            if (attempts.Length > 0) ReportFailures(attempts);
            return;
        }
        var now = DateTimeOffset.Now;
        failures.Add(now);
        state.Rejected(now, now + LockPolicy.ThrottleDelay(failures.Count));
        shakeStart = now;
        PInvoke.SetTimer(Handle, AnimationTimer, 15, null);
        pill!.Draw();
        ScheduleTick();
    }

    private void ReportFailures(DateTimeOffset[] attempts)
    {
        var title = attempts.Length == 1 ? "Someone tried to unlock your PC" : $"{attempts.Length} failed unlock attempts";
        var text = "While your PC was locked, unlocking failed at " + string.Join(", ", attempts.Select(a => a.ToString("HH:mm"))) + ".";
        PInvoke.MessageBox(default, text, title, MESSAGEBOX_STYLE.MB_ICONWARNING | MESSAGEBOX_STYLE.MB_SETFOREGROUND);
    }

    // Timers, only while something changes by itself

    private void ScheduleTick()
    {
        if (state?.NextTick(DateTimeOffset.Now) is { } wait)
            PInvoke.SetTimer(Handle, StateTimer, (uint)Math.Clamp(Math.Ceiling(wait.TotalMilliseconds), 1, 60_000), null);
        else PInvoke.KillTimer(Handle, StateTimer);
    }

    private void OnTimer(nuint timer)
    {
        if (state == null || pill == null) return;
        var now = DateTimeOffset.Now;
        switch (timer)
        {
            case StateTimer:
                if (state.Tick(now)) pill.Draw();
                InputHook.PillTakesTyping = state.TakesAllTyping;
                ScheduleTick();
                break;
            case AnimationTimer:
                if (fadeStart is { } fade)
                {
                    var progress = (now - fade) / FadeTime;
                    foreach (var layer in dimming) layer.Fade(progress);
                    if (progress >= 1) fadeStart = null;
                }
                if (shakeStart is { } shake)
                {
                    var progress = (now - shake) / ShakeTime;
                    pill.Shake(progress);
                    if (progress >= 1) shakeStart = null;
                }
                if (fadeStart == null && shakeStart == null) PInvoke.KillTimer(Handle, AnimationTimer);
                break;
            case FailsafeTimer: Unlock(); break;
            case FrontTimer: PInvoke.KillTimer(Handle, FrontTimer); CheckFront(justLocked: false); break;
            case PromptTimer: CheckPrompt(); break;
            case HelloTimer: if (state.HelloOpen) WatchHello(); break;
        }
    }

    // Tray

    private void UpdateTrayIcon(bool add = false)
    {
        var data = TrayData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE;
        data.uCallbackMessage = TrayMessage;
        var old = icon;
        data.hIcon = icon = TrayIcon.Draw(IsLocked);
        var tip = Program.Variant.DisplayName + (IsLocked ? " · Locked" : " · Keeping your PC awake");
        tip.AsSpan().CopyTo(data.szTip.AsSpan());
        PInvoke.Shell_NotifyIcon(add ? NOTIFY_ICON_MESSAGE.NIM_ADD : NOTIFY_ICON_MESSAGE.NIM_MODIFY, &data);
        if (!old.IsNull) PInvoke.DestroyIcon(old);
    }

    private void RemoveTrayIcon()
    {
        var data = TrayData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
    }

    private NOTIFYICONDATAW TrayData() => new() { cbSize = (uint)sizeof(NOTIFYICONDATAW), hWnd = Handle, uID = 1 };

    private void ShowMenu()
    {
        var menu = PInvoke.CreatePopupMenu_SafeHandle();
        using (menu)
        {
            PInvoke.AppendMenu(menu, IsLocked ? MENU_ITEM_FLAGS.MF_GRAYED : MENU_ITEM_FLAGS.MF_STRING, LockItem,
                shortcutRegistered ? "Lock Now\tCtrl+Shift+L" : "Lock Now");
#if DEBUG
            PInvoke.AppendMenu(menu, IsLocked ? MENU_ITEM_FLAGS.MF_GRAYED : MENU_ITEM_FLAGS.MF_STRING, TypingTestItem, "Typing Test");
            PInvoke.AppendMenu(menu, IsLocked ? MENU_ITEM_FLAGS.MF_GRAYED : MENU_ITEM_FLAGS.MF_STRING, PasswordTestItem, "Password Test");
#endif
            PInvoke.AppendMenu(menu, IsLocked ? MENU_ITEM_FLAGS.MF_GRAYED : MENU_ITEM_FLAGS.MF_STRING, QuitItem,
                $"Quit {Program.Variant.DisplayName}");
            PInvoke.GetCursorPos(out var point);
            // Without this the menu stays open when clicking elsewhere.
            PInvoke.SetForegroundWindow(Handle);
            var chosen = PInvoke.TrackPopupMenuEx(menu, ReturnChoice,
                point.X, point.Y, Handle, null).Value;
            if (chosen == LockItem) Lock();
#if DEBUG
            else if (chosen == TypingTestItem) StartTypingTest();
            else if (chosen == PasswordTestItem) StartPasswordTest();
#endif
            else if (chosen == QuitItem && !IsLocked) PInvoke.PostQuitMessage(0);
        }
    }

    // Other copy

    private static bool IsRunning(AppVariant variant) => IsHeld(variant.RunningMutex);

    private static bool IsHeld(string name)
    {
        if (!Mutex.TryOpenExisting(name, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

#if DEBUG
    private Pill? preview;
    private volatile string helloTest = "";
    // The phrase to type, or null in a real lock. Only a typing test ever shows or keeps what's typed.
    private string? typingTest;
    private readonly System.Text.StringBuilder typingLog = new();
    private string typingResult = "no typing test finished";
    // Checks the real password in several ways and keeps only which ones accepted it.
    private readonly List<string> promptLog = [];
    private bool passwordTest;
    private volatile string passwordResult = "no password test finished";

    private void StartPasswordTest()
    {
        if (IsLocked) return;
        passwordTest = true;
        if (!Lock()) passwordTest = false;
    }

    private bool StartTypingTest()
    {
        if (IsLocked) return false;
        typingLog.Clear();
        typingResult = "typing test not finished";
        typingTest = "Test-Abc123!@#";
        if (Lock()) return true;
        typingTest = null;
        return false;
    }

    private void FinishTypingTest()
    {
        var typed = new string(state!.Password.CopyForChecking()).TrimEnd('\0');
        typingResult = $"same={typed == typingTest} expected=[{typingTest}] got=[{typed}] keys: {typingLog}";
        Unlock();
    }

    private string OnDebug(string[] command)
    {
        switch (command)
        {
            case ["lock"]: return Lock() ? "locked" : "not locked";
            case ["typing-test"]: return StartTypingTest() ? "typing test started" : "not started";
            case ["typing-result"]: return typingResult;
            case ["password-result"]: return passwordResult;
            case ["password-selftest"]: return PasswordCheck.TryEveryWay("x\0".ToCharArray(), nobody: true);
            case ["unlock"]: Unlock(); return "unlocked";
            case ["quit"]: Unlock(); PInvoke.PostQuitMessage(0); return "quitting";
            case ["size", var size] when Enum.TryParse<PillSize>(size, true, out var s): options = options with { Size = s }; return $"{options}";
            case ["position", var place] when Enum.TryParse<PillPosition>(place, true, out var p): options = options with { Position = p }; return $"{options}";
            case ["dim", var dim] when double.TryParse(dim, out var d): options = options with { Dim = LockPolicy.ClampDim(d) }; return $"{options}";
            // Sent like an agent's typing, so it must reach the app in front, never the pill.
            case ["agent-type", var text]: DebugPipe.SendAsAgent(text); return $"sent {text.Length} characters";
            case ["snapshot", var path]:
                pill?.HideAllFromScreenshots(false);
                foreach (var layer in dimming) layer.HideFromScreenshots(false);
                Thread.Sleep(150);
                DebugPipe.Snapshot(path);
                pill?.HideAllFromScreenshots(true);
                foreach (var layer in dimming) layer.HideFromScreenshots(true);
                return path;
            // Shows only the pill, without locking or dimming, to check how it's drawn.
            case ["preview", var size, var typed] when Enum.TryParse<PillSize>(size, true, out var s) && !IsLocked:
                preview?.Close();
                var sample = new PillState(typed == "hello", s == PillSize.Tiny);
                if (typed is not ("hello" or "closed")) sample.Click(2, DateTimeOffset.Now);
                if (sample.FieldOpen) foreach (var c in typed) sample.Key(PillKey.Character, c, DateTimeOffset.Now);
                preview = new Pill(sample, options with { Size = s }, Display.UnderPointer());
                preview.HideAllFromScreenshots(false);
                preview.ShowAll();
                return $"{preview.Area}";
            case ["preview-shot", var path] when preview != null: DebugPipe.Snapshot(path, preview.Area); return path;
            case ["preview-end"]: preview?.Close(); preview = null; return "closed";
            // Runs text through the same key handling as the owner's typing, without locking.
            case ["keys", ..] when command.Length is 2 or 3:
                var sent = command[1];
                var shiftKey = command.Length == 3 ? VIRTUAL_KEY.VK_SHIFT : VIRTUAL_KEY.VK_LSHIFT;
                var translator = new KeyTranslator();
                var field = new PillState(false, false);
                field.Click(2, DateTimeOffset.Now);
                Span<char> made = stackalloc char[8];
                foreach (var c in sent)
                {
                    var code = PInvoke.VkKeyScan(c);
                    var shift = (code & 0x100) != 0;
                    if (shift) translator.Translate((uint)shiftKey, 1 << 16, made, out _);
                    var kind = translator.Translate((uint)code & 0xFF, 1 << 16, made, out var count);
                    for (var i = 0; i < count; i++) field.Key(kind, made[i], DateTimeOffset.Now);
                    translator.Translate((uint)code & 0xFF, 0, made, out _);
                    if (shift) translator.Translate((uint)shiftKey, 0, made, out _);
                }
                return $"sent {sent.Length}, same text: {new string(field.Password.CopyForChecking()).TrimEnd('\0') == sent}";
            // Opens the Hello window without locking, to check it appears on top with the keyboard.
            case ["hello-open"] when !IsLocked && preview != null:
                var above = (nint)preview.Handle.Value;
                _ = Task.Run(() => Hello.Ask(above)).ContinueWith(done => helloTest = $"ended: {done.Result}");
                return helloTest = "asked";
            case ["hello-look"]:
                var hello = Hello.FindWindow();
                if (hello.IsNull) return $"{helloTest} [{Hello.LastProblem}], no window";
                var had = PInvoke.GetForegroundWindow() == hello;
                Hello.Focus(hello);
                return $"{helloTest} [{Hello.LastProblem}], area={Hello.Area(hello)} topmost={(PInvoke.GetWindowLong(hello, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) & 8) != 0} hadKeyboard={had} hasKeyboard={PInvoke.GetForegroundWindow() == hello}";
            // Records what the protected screen does, without Clearlock's lock. "prompt-watch lock"
            // also locks Windows for real when an administrator prompt opens.
            case ["prompt-watch", ..] when !IsLocked:
                promptLog.Clear();
                var start = DateTimeOffset.Now;
                void Note(string what) => promptLog.Add($"{(DateTimeOffset.Now - start).TotalSeconds:0.00} {what} prompt={FrontWindow.PromptOpen} logonui={FrontWindow.IsRunning("LogonUI")}");
                FrontWindow.Stop();
                var watching = FrontWindow.Watch(() => Note("front"), () =>
                {
                    Note("screen");
                    if (command is [_, "lock"] && FrontWindow.PromptOpen) promptLog.Add($"  LockWorkStation={PInvoke.LockWorkStation()}");
                });
                return $"watching={watching}";
            case ["prompt-log"]: return string.Join("; ", promptLog);
            case ["prompt-end"] when !IsLocked: FrontWindow.Stop(); return "ended";
            // Which open windows the hook could and couldn't block, without locking.
            case ["windows"]:
                var list = new List<string>();
                for (var each = PInvoke.GetTopWindow(default); !each.IsNull; each = PInvoke.GetWindow(each, GET_WINDOW_CMD.GW_HWNDNEXT))
                    if (PInvoke.IsWindowVisible(each) && PInvoke.GetWindowTextLength(each) > 0)
                        list.Add($"{Path.GetFileName(FrontWindow.Program(each)) ?? "?"}={(FrontWindow.CanBlock(each) ? "ok" : "CANT BLOCK")}");
                return $"front={Path.GetFileName(FrontWindow.Program(PInvoke.GetForegroundWindow()))} next={Path.GetFileName(FrontWindow.Program(FrontWindow.NextBlockable()))} all: {string.Join(", ", list.Distinct())}";
            // For a window left open by a test.
            case ["hello-close"]: PInvoke.PostMessage(Hello.FindWindow(), PInvoke.WM_CLOSE, default, default); return "asked to close";
            case ["hello-cancel"]: Hello.Cancel(); return "cancelled";
            case ["hello-available"]: return $"{Task.Run(Hello.IsAvailable).Result}";
            case ["agent-snapshot", var path]: DebugPipe.Snapshot(path); return path;
            case ["status"]:
                var counts = InputHook.Counts;
                var (domain, user) = PasswordCheck.Account();
                return $"locked={IsLocked} shortcut={shortcutRegistered} counts={counts} failures={failures.Count} "
                    + $"field={state?.FieldOpen} typed={state?.Password.Length} takesAll={state?.TakesAllTyping} lastError={PasswordCheck.LastError} accountKind={(domain == "MicrosoftAccount" ? "Microsoft" : "Windows")} accountName={(user.Contains('@') ? "email" : "other")}/{user.Length} "
                    + $"dark={Theme.AppsAreDark} transparency={Theme.Transparency} displays={string.Join("; ", Display.All())} pill={pill?.Area}";
            default: return "lock, unlock, quit, status, size, position, dim, agent-type, snapshot, agent-snapshot, preview <size> <typed|hello|closed>, preview-shot, preview-end";
        }
    }
#endif
}
