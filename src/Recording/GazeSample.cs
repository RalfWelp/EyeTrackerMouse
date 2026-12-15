namespace EyeTrackerMouse;

internal interface IGazeRecordingSource
{
    event Action<GazeSample>? SampleReceived;
    event Action<GazeStatusSample>? StatusChanged;
}

internal sealed record GazeHeadPoseSample(
    string Confidence,
    ulong TrackSessionUid,
    float TranslationX,
    float TranslationY,
    float TranslationZ,
    float[]? RotationFromHcsToWcs);

internal sealed record GazeSample(
    string Kind,
    long Sequence,
    long LocalReceiptTicks,
    double SdkTimestampSeconds,
    double StateTimestampSeconds,
    int GazeX,
    int GazeY,
    int UnboundedGazeX,
    int UnboundedGazeY,
    string GazeConfidence,
    GazeHeadPoseSample HeadPose);

internal sealed record GazeStatusSample(
    string Kind,
    long Sequence,
    long LocalReceiptTicks,
    string ReceptionStatus);
