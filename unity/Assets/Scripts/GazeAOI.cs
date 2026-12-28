using UnityEngine;

/// <summary>
/// Attach to an AOI object or one of its parents.
/// The gaze ray must hit a Collider under this hierarchy.
/// </summary>
public class GazeAOI : MonoBehaviour
{
    public SupermarketAOIType aoiType = SupermarketAOIType.Other;

    [Tooltip("Unique ID, e.g. Global_A, A1, Target_A_Apple")]
    public string aoiId;

    [Tooltip("A/B/C/D, or empty for HUD/Other")]
    public string zoneId;
}

