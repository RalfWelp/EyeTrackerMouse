using System.Text.Json;

namespace EyeTrackerMouse;

/// <summary>
/// Deep Rock Galactic: passive receiver for camera, session and enemies (stage D1,
/// docs/ROADMAP.md, section 3). The mod lives in mod/DrgGazeBridge.
/// </summary>
internal sealed class DrgProfile : IGameProfile
{
    public const string ProfileId = "drg";

    public string Id => ProfileId;
    public string DisplayName => "Deep Rock Galactic";
    public string ProcessName => "FSD-Win64-Shipping";
    public int Port => 47322;
    public int? ReturnPort => 47323;
    public GameInteractionMode Interaction => GameInteractionMode.AimLock;
    public bool ListenerAvailable => true;
    public string Description =>
        "Deep Rock Galactic with the DrgGazeBridge UE4SS mod sends the camera and the enemies on screen " +
        "over localhost UDP. Heimdall shows and records them; gaze selection picks the candidate by view angle, and the aim lock turns the view onto it (mod-side rotation; solo and private lobbies only).";

    public object ParseMessage(string kind, JsonElement root) => DrgProtocol.Parse(kind, root);
}
