using System;
using UnityEngine;

public static class Utility
{
    public static string GetFormattedCurrentDateTime()
    {
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
    }

    /// <summary>Current absolute timestamp (Unix milliseconds, UTC clock). Eye and trial events all go through here, keeping the time basis consistent and aligned with no offset.</summary>
    public static long GetCurrentUnixMs()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    /// <summary>
    /// Perpendicular distance from a point to a ray (meters). Internally normalizes the direction first, returning |cross(dir, point - origin)|.
    /// Used uniformly by pure eye / hand-eye tracking error calculations to keep the two stages consistent.
    /// </summary>
    public static float DistancePointToRay(Vector3 point, Vector3 rayOrigin, Vector3 rayDirection)
    {
        Vector3 dir = rayDirection.normalized;
        return Vector3.Cross(dir, point - rayOrigin).magnitude;
    }
}