using UnityEngine;

namespace GloomhavenVR.WorldUI;

/// <summary>
/// Player-local reading geometry for the private hover and held-inspection surfaces.
/// The rig's swing is the player's level frame, not the world's horizon. These helpers
/// retain the original world-space values at tilt zero and never move a board-anchored view.
/// Quaternion operations used here are managed, so the same geometry runs in WireTests.
/// </summary>
internal static class PrivateViewTilt
{
    internal static bool IsLevel(Quaternion swing) =>
        swing.x == 0f && swing.y == 0f && swing.z == 0f && swing.w == 1f;

    internal static Vector3 ToLevel(Quaternion swing, Vector3 value)
    {
        if (IsLevel(swing))
            return value;
        // The rig publishes a unit swing; its conjugate is its inverse (no native ECall).
        return new Quaternion(-swing.x, -swing.y, -swing.z, swing.w) * value;
    }

    internal static Vector3 Up(Quaternion swing) =>
        IsLevel(swing) ? Vector3.up : swing * Vector3.up;

    internal static Vector3 Forward(Quaternion swing, Vector3 away)
    {
        Vector3 level = ToLevel(swing, away);
        level.y = 0f;
        if (level.sqrMagnitude >= 1e-4f)
            level.Normalize();
        else
            level = Vector3.forward;
        return IsLevel(swing) ? level : swing * level;
    }

    internal static Vector3 ReadingSpot(Vector3 head, Vector3 forward, Vector3 right, Quaternion swing,
        float distance, float drop, float side)
    {
        forward = ToLevel(swing, forward);
        right = ToLevel(swing, right);
        right.y = 0f;
        right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
        Vector3 offset = forward * distance - Vector3.up * drop + right * side;
        return head + (IsLevel(swing) ? offset : swing * offset);
    }

    internal static Vector3 HeldDock(Vector3 anchor, Vector3 head, Quaternion swing, float sideSign,
        float sideOffset, float upOffset, float scale)
    {
        Vector3 forward = Forward(swing, anchor - head);
        Vector3 up = Up(swing);
        Vector3 side = Vector3.Cross(up, forward);
        return anchor + (side * (sideOffset * sideSign) + up * upOffset) * scale;
    }

    /// <summary>
    /// A rotation that stood upright in the swing <paramref name="placed"/>, re-expressed upright
    /// in the swing <paramref name="now"/> with the same heading there: for
    /// <c>rotation = placed ∘ R_up(ψ)</c> the result is <c>now ∘ R_up(ψ)</c>. Rotation only — the
    /// caller's position is not involved. Returns the input untouched while both are level, so an
    /// untilted session never multiplies by one.
    /// </summary>
    internal static Quaternion Carry(Quaternion placed, Quaternion now, Quaternion rotation)
    {
        if (IsLevel(placed) && IsLevel(now))
            return rotation;
        return now * new Quaternion(-placed.x, -placed.y, -placed.z, placed.w) * rotation;
    }

    /// <summary>Yaw-only in the player's frame, preserving the historic world-level heading
    /// and fallback when the rig is not tilted.</summary>
    internal static Quaternion Facing(Vector3 away, Quaternion swing) =>
        Quaternion.LookRotation(Forward(swing, away), Up(swing));
}
