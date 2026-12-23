using System.Text.Json;

namespace EyeTrackerMouse;

/// <summary>How Heimdall interacts with a game once targets are known.</summary>
internal enum GameInteractionMode
{
    /// <summary>Select UI targets by gaze and click them on a hotkey (Slay the Spire 2).</summary>
    UiClickSelection,

    /// <summary>Turn the camera onto a gazed-at enemy (Deep Rock Galactic, stage D3).</summary>
    AimLock
}

/// <summary>
/// Everything that differs between supported games. Profiles are code, not user data;
/// <see cref="GameProfileRegistry"/> lists them. See docs/ROADMAP.md, section 3.4.
/// </summary>
internal interface IGameProfile
{
    /// <summary>Stable id stored in settings and recordings, for example "sts2".</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>Process name (without .exe) used for the foreground check.</summary>
    string ProcessName { get; }

    /// <summary>Localhost UDP port the game mod sends to.</summary>
    int Port { get; }

    /// <summary>Localhost UDP port of the return channel to the mod, if the profile has one.</summary>
    int? ReturnPort { get; }

    GameInteractionMode Interaction { get; }

    /// <summary>False while the profile is selectable but has no receiver yet.</summary>
    bool ListenerAvailable { get; }

    /// <summary>One or two sentences for the Game Bridge page.</summary>
    string Description { get; }

    /// <summary>
    /// Parses and validates one message of the given kind. Returns the typed message the
    /// bridge understands, or throws <see cref="JsonException"/> for an invalid or unknown message.
    /// </summary>
    object ParseMessage(string kind, JsonElement root);
}

internal static class GameProfileRegistry
{
    public static readonly Sts2Profile Sts2 = new();
    public static readonly DrgProfile Drg = new();

    /// <summary>All profiles in display order; the first one is the default.</summary>
    public static IReadOnlyList<IGameProfile> All { get; } = [Sts2, Drg];

    public static IGameProfile Default => Sts2;

    public static bool Contains(string? id) => All.Any(profile => profile.Id == id);

    public static IGameProfile Get(string id) =>
        All.FirstOrDefault(profile => profile.Id == id)
        ?? throw new ArgumentException($"Unknown game profile: {id}.", nameof(id));
}
