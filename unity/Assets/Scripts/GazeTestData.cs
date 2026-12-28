using System;

[Serializable]
public struct GazeTestData
{
    public int gazeOffsetCount;
    public float gazeOffsetTimeDuration;
    public float gazeTotalTimeDuration;
    public float gazeAccuracy;
    public float saccadicReactionTimeCost;
    public float saccadicEyeMovementSpeed;
}

public struct AreaBasedGazeTestData
{
    public RelativePosition position;
    public float gazeOffsetTimeDuration;
    public float gazeTotalTimeDuration;
    public float gazeOffsetCount;
}

[Serializable]
public enum RelativePosition
{
    Left,
    Right,
    Center,
    Top,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    Count,
}