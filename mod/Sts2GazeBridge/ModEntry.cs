using Godot;
using System.Diagnostics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2GazeBridge;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    private static Bridge? bridge;
    private static GestureInput? gestureInput;

    public static void Initialize()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("Gaze Bridge requires a running Godot scene tree.");

        bridge = new Bridge(tree);
        gestureInput = new GestureInput();
        tree.Root.WindowInput += gestureInput.OnInput;
        tree.Root.FocusExited += gestureInput.Cancel;
        new Harmony("eyetrackermouse.sts2gazebridge").PatchAll(typeof(ModEntry).Assembly);
        tree.ProcessFrame += bridge.OnProcessFrame;
        tree.Root.TreeExiting += bridge.Stop;
        GD.Print("Gaze Bridge: sending passive UI information to 127.0.0.1:47321.");
    }

    internal static void RecordClick(NClickableControl control, InputEvent inputEvent) =>
        bridge?.RecordClick(control, inputEvent, gestureInput?.DragFor(inputEvent));
}

internal sealed class GestureInput
{
    private readonly MouseGesture gesture = new();
    private int? releaseDevice;

    // WindowInput precedes synchronous GUI dispatch, which uses a transformed event object.
    public bool? DragFor(InputEvent inputEvent) =>
        inputEvent is InputEventMouseButton button && !button.Pressed && !button.Canceled &&
        button.ButtonIndex == MouseButton.Left && button.Device == releaseDevice
            ? gesture.LastDrag(Stopwatch.GetTimestamp(), Stopwatch.Frequency) : null;

    public void Cancel()
    {
        gesture.Cancel();
        releaseDevice = null;
    }

    public void OnInput(InputEvent inputEvent)
    {
        releaseDevice = null;
        if (inputEvent is InputEventMouseButton button && button.ButtonIndex == MouseButton.Left)
        {
            if (button.Pressed)
            {
                gesture.Press(button.GlobalPosition.X, button.GlobalPosition.Y, Stopwatch.GetTimestamp());
            }
            else if (button.Canceled)
            {
                gesture.Cancel();
            }
            else
            {
                gesture.Release(button.GlobalPosition.X, button.GlobalPosition.Y, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
                releaseDevice = button.Device;
            }
        }
        else if (inputEvent is InputEventMouseMotion motion)
            gesture.Move(motion.GlobalPosition.X, motion.GlobalPosition.Y);
    }
}

[HarmonyPatch(typeof(NClickableControl), "HandleMouseRelease")]
internal static class MouseReleasePatch
{
    private static readonly Func<NClickableControl, bool> IsFocused =
        AccessTools.PropertyGetter(typeof(NClickableControl), "IsFocused")
            .CreateDelegate<Func<NClickableControl, bool>>();

    private static void Prefix(NClickableControl __instance, InputEvent inputEvent, bool ____isPressed)
    {
        if (____isPressed && IsFocused(__instance)) ModEntry.RecordClick(__instance, inputEvent);
    }
}
