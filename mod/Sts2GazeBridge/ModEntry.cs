using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2GazeBridge;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    private static Bridge? bridge;

    public static void Initialize()
    {
        if (Engine.GetMainLoop() is not SceneTree tree)
            throw new InvalidOperationException("Gaze Bridge requires a running Godot scene tree.");

        bridge = new Bridge(tree);
        new Harmony("eyetrackermouse.sts2gazebridge").PatchAll(typeof(ModEntry).Assembly);
        tree.ProcessFrame += bridge.OnProcessFrame;
        tree.Root.TreeExiting += bridge.Stop;
        GD.Print("Gaze Bridge: sending passive UI information to 127.0.0.1:47321.");
    }

    internal static void RecordClick(NClickableControl control, InputEvent inputEvent) =>
        bridge?.RecordClick(control, inputEvent);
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
