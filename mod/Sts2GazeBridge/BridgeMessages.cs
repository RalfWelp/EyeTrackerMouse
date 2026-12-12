using System.Text.Json.Serialization;

namespace Sts2GazeBridge;

internal sealed record BridgeWindow(
    [property: JsonPropertyName("x")] int X,
    [property: JsonPropertyName("y")] int Y,
    [property: JsonPropertyName("w")] int Width,
    [property: JsonPropertyName("h")] int Height,
    [property: JsonPropertyName("scale")] float Scale);

internal sealed record BridgeNode(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("cls")] string Class,
    [property: JsonPropertyName("rect")] double[] Rectangle,
    [property: JsonPropertyName("z")] int Z,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("hovered")] bool Hovered);

internal sealed record BridgeSnapshot(
    [property: JsonPropertyName("k")] string Kind,
    [property: JsonPropertyName("screen")] string Screen,
    [property: JsonPropertyName("win")] BridgeWindow Window,
    [property: JsonPropertyName("nodes")] IReadOnlyList<BridgeNode> Nodes,
    [property: JsonPropertyName("aim")] BridgeAim? Aim = null);

internal sealed record BridgeAim(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("target_type")] string TargetType,
    [property: JsonPropertyName("targets")] IReadOnlyList<BridgeNode> Targets);

internal sealed record BridgeClick(
    [property: JsonPropertyName("k")] string Kind,
    [property: JsonPropertyName("screen")] string Screen,
    [property: JsonPropertyName("btn")] string Button,
    [property: JsonPropertyName("cursor")] int[] Cursor,
    [property: JsonPropertyName("node_id")] string NodeId,
    [property: JsonPropertyName("is_drag")] bool? IsDrag = null);
