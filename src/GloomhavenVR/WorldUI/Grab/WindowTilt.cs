using GloomhavenVR.Rig;
using UnityEngine;

namespace GloomhavenVR.WorldUI;

/// <summary>
/// FLOATED WINDOWS STAND UPRIGHT FOR THE PLAYER UNDER A WORLD TILT (2026-12).
///
/// <para>REPORT (contributor, tilted headset round, verbatim): "Can we adjust the in game windows
/// so that they match the tilt of the players camera so the player is looking at them straight
/// on?" Until now a floated window was upright in the WORLD ("floated windows ... keep their
/// historic behavior under a world tilt", the note this replaces in <c>GrabbableModal</c>), so
/// with the rig tilted by T it leaned by T in the player's own room.</para>
///
/// <para><b>THE MODEL.</b> The rig pose is <c>T ∘ Y</c> (tilt swing after yaw,
/// <see cref="VRRigDriver.LiveTiltSwing"/>), so "upright for the player" is a world rotation of
/// the form <c>T ∘ R_up(ψ)</c>: the same yaw-only rotation every window has always had, carried
/// into the player's level frame. Three places are made to agree on that frame, and the swing is
/// the only thing any of them reads:</para>
/// <list type="number">
/// <item><b>Placement</b> — <c>ModalFallback.ComputeHmdPose</c> runs its entire head-relative
/// chain on the UN-TILTED head (<see cref="ToLevel"/>) and carries the result back about the
/// head (<see cref="FromLevelAboutHead"/>). The window therefore stands where, and faces how, it
/// would in an untilted session. Running the chain on the tilted head is not merely skewed, it is
/// degenerate: at a 60° tilt a level gaze is 60° below the world horizon, the "yaw" of such a
/// vector swings tens of degrees per degree of head turn, and every steep-gaze clamp fires.</item>
/// <item><b>The grab</b> — <c>GrabbableModal</c> returns the swing as
/// <c>IPanelGrabOwner.GrabLevelFrame</c>, the seam <c>PanelGrabHandle</c> has carried since the
/// control board used it, and re-faces on release with <see cref="Facing"/>.</item>
/// <item><b>Everything else</b> — <see cref="Follow"/>, run on the grab frame every tick,
/// re-asserts <c>T_now ∘ R_up(ψ)</c>. A stick turn co-rotates the swing, a tilt click changes its
/// size and a re-aim changes its axis; a world-fixed window would tumble through all three.</item>
/// </list>
///
/// <para><b>ROTATION ONLY, ABOUT THE FRAME ORIGIN.</b> <see cref="Follow"/> never moves a window.
/// A window keeps its world position through every tilt change, exactly as it keeps it through a
/// stick turn; only placement positions it.</para>
///
/// <para><b>WHAT IS DELIBERATELY NOT COVERED.</b> A window that is SHARED for this client keeps
/// its world-level pose: its geometry is synchronized 1:1 across players and the tilt is local
/// (callers pass identity for it, and <see cref="Follow"/> then levels anything that reached it
/// tilted). The control board stays world-static by the 2026-08 decision. The surface family
/// (combat log, decision dock, use bars, dialogs, the enemy reveal) is placed through
/// <c>HeadFacing</c> / <c>PanelPlacement</c> and has no per-frame owner of this kind; it is
/// unchanged and still leans with the world. The private laser-hover prop hints and held
/// figure/prop details instead use <see cref="PrivateViewTilt"/> to keep their reading frame
/// upright; pile fans use the owner's head up without moving their board anchors. The phase
/// paper ("Round N", "X's Turn") is seated and kept upright by its own surface
/// (<c>PhaseBannerSurface</c>), which is its single pose writer.</para>
///
/// <para><b>UNVERIFIED.</b> Written against the source and checked numerically, not yet seen in a
/// headset. In particular <c>ResolveSpawnOverlap</c> and the board-plane floor inside the
/// placement chain compare a level-frame candidate with world-space obstacles, so under a tilt
/// they are approximate; the steep-gaze clamp and the eye cap, which are head-relative, are
/// exact.</para>
/// </summary>
internal static class WindowTilt
{
    /// <summary>A frame whose up axis is within this of a candidate up is "in that frame". Far
    /// above quaternion noise, far below the smallest tilt step (5°).</summary>
    internal const float FrameEpsilonDeg = 0.5f;

    /// <summary>A re-assert smaller than this is not written (and not announced to the pose lock).</summary>
    internal const float WriteEpsilonDeg = 0.01f;

    /// <summary>False until some rig has tilted this session — the callers' early-out, so a
    /// session that never tilts runs none of this.</summary>
    internal static bool Engaged => VRRigDriver.TiltEverApplied;

    /// <summary>The local player's tilt swing right now; identity when untilted.</summary>
    internal static Quaternion Swing => VRRigDriver.LiveTiltSwing;

    /// <summary>EXACTLY identity — which is what <see cref="Swing"/> returns whenever the world
    /// is not tilted. Every helper below returns its input untouched in that case rather than
    /// multiplying by one: <c>a + (b − a)</c> is not <c>b</c> in floating point, and the
    /// placement chain's replay contract is a byte-identical pose.</summary>
    internal static bool IsLevel(Quaternion swing) =>
        swing.x == 0f && swing.y == 0f && swing.z == 0f && swing.w == 1f;

    /// <summary>A world direction as the un-tilted head would have it.</summary>
    internal static Vector3 ToLevel(Quaternion swing, Vector3 direction) =>
        IsLevel(swing) ? direction : Quaternion.Inverse(swing) * direction;

    /// <summary>Carry a pose computed around the un-tilted head back into the world: the offset
    /// from the head is swung with the head, and the rotation becomes upright for the player.</summary>
    internal static void FromLevelAboutHead(Quaternion swing, Vector3 headPos,
        ref Vector3 position, ref Quaternion rotation)
    {
        if (IsLevel(swing))
            return;
        position = headPos + swing * (position - headPos);
        rotation = swing * rotation;
    }

    /// <summary><see cref="PanelPlacement.Facing"/> in the player's level frame: yaw-only there,
    /// facing the head. Identity swing reduces it to the plain call.</summary>
    internal static Quaternion Facing(Quaternion swing, Vector3 panelPos, Vector3 headPos) =>
        IsLevel(swing)
            ? PanelPlacement.Facing(panelPos, headPos)
            : swing * PanelPlacement.Facing(headPos + ToLevel(swing, panelPos - headPos), headPos);

    /// <summary>
    /// The rotation a window frame should carry for the swing <paramref name="now"/>, given what
    /// it carries (<paramref name="rotation"/>) and the swing this method last asserted on it
    /// (<paramref name="asserted"/>). Returns true when that differs from what it carries.
    ///
    /// <para>The heading ψ is read in whichever frame the rotation is actually IN, tried in the
    /// order that makes each writer come out right:</para>
    /// <list type="number">
    /// <item>the frame last asserted — nothing wrote it since, so it simply follows the swing;</item>
    /// <item>the current swing — the grab, the placement or the release re-face wrote it;</item>
    /// <item>world level — a writer that still reasons in world space (room making, the story
    /// recovery, a shared-window anchor) wrote it, and its yaw is adopted as it stands;</item>
    /// <item>none of them (a tween between two frames) — the current frame's heading, which
    /// drops the stray pitch and roll.</item>
    /// </list>
    /// </summary>
    internal static bool Follow(Quaternion asserted, Quaternion now, Quaternion rotation,
        out Quaternion target)
    {
        Vector3 up = rotation * Vector3.up;
        Quaternion frame = now;
        if (Vector3.Angle(up, asserted * Vector3.up) <= FrameEpsilonDeg)
            frame = asserted;
        else if (Vector3.Angle(up, now * Vector3.up) > FrameEpsilonDeg
                 && Vector3.Angle(up, Vector3.up) <= FrameEpsilonDeg)
            frame = Quaternion.identity;
        float heading = LevelPose.TwistDegrees(Quaternion.Inverse(frame) * rotation, Vector3.up);
        target = now * Quaternion.AngleAxis(heading, Vector3.up);
        return Quaternion.Angle(rotation, target) > WriteEpsilonDeg;
    }
}
