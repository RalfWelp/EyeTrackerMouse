using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using EyeTrackerMouse;

internal static class GameSelectionHotkeyWindowTests
{
    public static void Run()
    {
        var released = new List<(IntPtr Handle, int Id)>();
        var mouseEvents = new List<(bool Right, bool Down)>();
        var hotkeys = new GameSelectionHotkeys((_, _, _, _) => (true, 0),
            (handle, id) => { released.Add((handle, id)); return (true, 0); });
        using var controller = new GameBridgeController(() => new GameBridge(0), hotkeys,
            new FakeEnvironment(), () => 1, 1000, (right, down) => { mouseEvents.Add((right, down)); return true; });
        controller.Start();
        controller.ToggleSelection();
        controller.ToggleClicks();
        var snapshot = new GameSnapshot("test", new GameWindow(0, 0, 500, 500, 1),
            [new GameNode("target", "Button", [90, 90, 20, 20], 0, true, false, null)]);
        var state = new GameBridgeState(snapshot, null, 1, 1, 0, 1, 0, 0, null);
        IntPtr gameWindow = new(2);
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        using (var window = new GameSelectionHotkeyWindow(controller.Selection))
        {
            IntPtr handle = window.Handle;
            bool registered = false;
            int registrationError = 0;
            foreach (Keys key in new[] { Keys.F24, Keys.F23, Keys.F22, Keys.F21 })
            {
                if (!WindowsInput.RegisterSelectionHotkey(handle, GameSelectionHotkeys.Previous, key,
                        out registrationError)) continue;
                registered = true;
                break;
            }
            Check(registered, $"Could not register a real hotkey with the message-only window: {registrationError}");
            Check(WindowsInput.UnregisterSelectionHotkey(handle, GameSelectionHotkeys.Previous, out int releaseError),
                $"Could not release the real message-window hotkey: {releaseError}");
            var received = new List<long>();
            window.HotkeyPressed += received.Add;
            SendMessage(handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.Previous, IntPtr.Zero);
            SendMessage(handle, WindowsInput.HotkeyMessage, (IntPtr)GameSelectionHotkeys.RightClick, IntPtr.Zero);
            SendMessage(handle, WindowsInput.HotkeyMessage, (IntPtr)99, IntPtr.Zero);
            Check(received.SequenceEqual([(long)GameSelectionHotkeys.Previous, (long)GameSelectionHotkeys.RightClick]),
                "Message-only window did not route the selection hotkey messages");
            using (var runtime = new GameBridgeRuntime(controller, window, new WindowsGameBridgeOverlayFactory()))
            using (var view = new GameBridgeView(controller, runtime, window))
            {
                _ = view.Handle;
                Check(controller.Selection.RefreshSelection(state, 1, true, gameWindow, handle) &&
                      hotkeys.RotationRegistered && hotkeys.ClicksRegistered,
                    "Selection hotkeys could not register with the message-only window");
                typeof(Control).GetMethod("DestroyHandle", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(view, null);
                Check(window.Handle == handle && controller.Selection.SelectionRequested &&
                      hotkeys.RotationRegistered && hotkeys.ClicksRegistered,
                    "Destroying the view handle disrupted the independent hotkey window");
                window.Dispose();
                Check(window.Handle == IntPtr.Zero && !hotkeys.RotationRegistered && !hotkeys.AnyClickRegistered &&
                      released.Count == 4 && released.All(item => item.Handle == handle),
                    "Disposing the hotkey window did not release its registered shortcuts");
            }
        }

        released.Clear();
        using (var window = new GameSelectionHotkeyWindow(controller.Selection))
        {
            IntPtr handle = window.Handle;
            controller.ToggleSelection();
            controller.ToggleClicks();
            using var runtime = new GameBridgeRuntime(controller, window, new WindowsGameBridgeOverlayFactory());
            using var view = new GameBridgeView(controller, runtime, window);
            Check(controller.Selection.RefreshSelection(state, 1, true, gameWindow, handle),
                "Selection hotkeys did not register on the replacement window");
            object timedClick = typeof(GameBridgeSelectionController).GetField("timedClick",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller.Selection)!;
            typeof(TimedMouseClick).GetField("pressed", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(timedClick, true);
            Check(DestroyWindow(handle), "Could not destroy the hotkey window for the safety test");
            Check(window.Handle == IntPtr.Zero && !controller.Selection.SelectionRequested &&
                  !controller.Selection.ClicksRequested && controller.Selection.Error != null &&
                  !hotkeys.RotationRegistered && !hotkeys.AnyClickRegistered &&
                  released.Count == 4 && released.All(item => item.Handle == handle) &&
                  mouseEvents.Contains((false, false)),
                "Unexpected hotkey window destruction did not stop selection and release input");
            typeof(GameBridgeView).GetMethod("RefreshState", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(view, null);
            Check(!view.SelectionAvailable && view.SelectionStatus.Contains("hotkey window closed"),
                "The view did not report the lost hotkey window");
            controller.ToggleSelection();
            Check(!controller.Selection.SelectionRequested && !view.SelectionAvailable,
                "Selection restarted without a hotkey window");
        }
        Console.WriteLine("PASS: game hotkey window routes messages and safely releases input");
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr window);

    private sealed class FakeEnvironment : IGameTargetEnvironment
    {
        public IEnumerable<Rectangle> Screens => [new Rectangle(0, 0, 500, 500)];
        public IntPtr ForegroundWindow => new(2);
        public bool TryGetWindowBounds(IntPtr window, out GameWindowBounds bounds, out int error)
        {
            bounds = default;
            error = 0;
            return true;
        }
        public bool TrySetCursorPosition(Point point, out int error) { error = 0; return true; }
        public bool TryGetCursorPosition(out Point point, out int error) { point = default; error = 0; return true; }
    }
}
