using System.IO;
using GloomhavenVR.Cards;
using GloomhavenVR.WorldUI;
using UnityEngine;

namespace GloomhavenVR.WireTests;

internal static class PrivateViewTiltVectors
{
    private static void Near(Harness t, float actual, float expected, string what)
        => t.True(Mathf.Abs(actual - expected) < 1e-4f, $"{what}: {actual} != {expected}");

    private static void Vector(Harness t, Vector3 actual, Vector3 expected, string what)
        => t.True((actual - expected).sqrMagnitude < 1e-6f, $"{what}: {actual} != {expected}");

    private static Quaternion Axis(Vector3 axis, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad * 0.5f;
        axis = axis.normalized;
        return new Quaternion(axis.x * Mathf.Sin(radians), axis.y * Mathf.Sin(radians),
            axis.z * Mathf.Sin(radians), Mathf.Cos(radians));
    }

    private static Quaternion Inverse(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);

    internal static void Run(Harness t, string root)
    {
        Quaternion level = Quaternion.identity;
        t.Case("private view tilt: zero-tilt hover and held-dock geometry is unchanged");
        Vector3 head = new(1f, 2f, 3f);
        Vector3 gaze = new(0f, -0.3f, 0.954f);
        Vector3 spot = PrivateViewTilt.ReadingSpot(head, gaze, Vector3.right, level, 0.6f, 0.12f, 0.08f);
        Vector(t, spot, new Vector3(1.08f, 1.7f, 3.5724f), "hover spot keeps gaze, drop and lateral offset");
        Vector(t, PrivateViewTilt.HeldDock(new Vector3(0f, 0f, 1f), Vector3.zero, level, 1f, 0.15f, 0.05f, 2f),
            new Vector3(0.3f, 0.1f, 1f), "held right dock retains its exact offsets");
        Vector(t, PrivateViewTilt.HeldDock(new Vector3(0f, 0f, 1f), Vector3.zero, level, -1f, 0.15f, 0.05f, 2f),
            new Vector3(-0.3f, 0.1f, 1f), "held left dock retains its exact offsets");
        Vector(t, PrivateViewTilt.Forward(level, new Vector3(0.2f, -0.3f, 0.5f)),
            new Vector3(0.2f, 0f, 0.5f).normalized, "zero tilt flattens the historic yaw only");
        Vector(t, PrivateViewTilt.Forward(level, Vector3.up), Vector3.forward, "degenerate yaw keeps world forward");
        Vector(t, PrivateViewTilt.Forward(level, new Vector3(0.01f, 0.5f, 0f)), Vector3.right,
            "historic heading threshold still accepts an exactly usable direction");
        t.True(PrivateViewTilt.IsLevel(level), "identity is recognized without a transform write");

        t.Case("private view tilt: hover and held dock follow the rig swing, not the viewer's horizon");
        foreach (Quaternion swing in new[] { Axis(Vector3.right, 60f), Axis(Vector3.right, -35f),
            Axis(new Vector3(0.6f, 0f, 0.8f), 45f), Axis(Vector3.up, 35f) * Axis(Vector3.right, 60f) * Inverse(Axis(Vector3.up, 35f)) })
        {
            Vector3 tiltedHead = head;
            Vector3 tiltedForward = swing * gaze;
            Vector3 tiltedRight = swing * Vector3.right;
            Vector3 tiltedSpot = PrivateViewTilt.ReadingSpot(tiltedHead, tiltedForward, tiltedRight, swing, 0.6f, 0.12f, 0.08f);
            Vector(t, tiltedSpot, head + swing * (spot - head), "hover spot is carried about the head into the player's frame");
            Vector(t, PrivateViewTilt.ToLevel(swing, tiltedForward), gaze, "inverse swing recovers original gaze");
            Vector(t, PrivateViewTilt.Up(swing), swing * Vector3.up, "private window up is the rig's tilted up");

            Vector3 anchor = new(0.3f, -0.2f, 0.8f);
            Vector3 levelDock = PrivateViewTilt.HeldDock(anchor, head, level, -1f, 0.15f, 0.05f, 2f);
            Vector3 tiltedAnchor = head + swing * (anchor - head);
            Vector3 dock = PrivateViewTilt.HeldDock(tiltedAnchor, head, swing, -1f, 0.15f, 0.05f, 2f);
            Vector(t, dock, head + swing * (levelDock - head), "held dock follows the anchor and player frame together");
            Vector3 away = new(0.2f, -0.3f, 0.5f);
            Vector3 forward = PrivateViewTilt.Forward(swing, swing * away);
            Vector(t, forward, swing * PrivateViewTilt.Forward(level, away), "yaw-only facing follows the swing");
            Near(t, Vector3.Dot(forward, PrivateViewTilt.Up(swing)), 0f, "tilted facing does not pitch in the player frame");
            Vector(t, PrivateViewTilt.Forward(swing, swing * Vector3.up), swing * Vector3.forward,
                "degenerate facing uses the player frame's forward");
        }

        t.Case("private pile fans: the owner's head-up and original pitch survive board anchoring");
        Vector3 pileAway = new(0.1f, -0.25f, 0.6f);
        CardFanLayout.ReadingFrame(pileAway, Vector3.up, out Vector3 baseForward, out Vector3 baseRight, out Vector3 baseUp);
        Vector(t, baseForward, pileAway.normalized, "pile forward still aims at the owner");
        Near(t, baseRight.y, 0f, "untilted pile right remains horizontal");
        Near(t, Vector3.Dot(baseUp, baseForward), 0f, "untilted pile up is perpendicular to the owner sight line");
        Quaternion headRoll = Axis(Vector3.right, 60f) * Axis(Vector3.forward, -35f);
        Vector3 ownerUp = headRoll * Vector3.up;
        CardFanLayout.ReadingFrame(pileAway, ownerUp, out Vector3 forwardTilted, out Vector3 rightTilted, out Vector3 upTilted);
        Vector(t, forwardTilted, baseForward, "owner head roll cannot change the fan's sight line");
        Vector(t, upTilted, Vector3.ProjectOnPlane(ownerUp, baseForward).normalized, "pile up follows owner head, not world up");
        Near(t, Vector3.Dot(rightTilted, upTilted), 0f, "rolled pile retains an orthogonal frame");
        t.True((upTilted - baseUp).sqrMagnitude > 0.1f, "negative control: the old world-up pile orientation differs visibly");

        string Read(string file) => File.ReadAllText(Path.Combine(root, "src", "GloomhavenVR", file));
        string hover = Read("WorldUI/Tooltips/HexHintFacing.cs");
        string stat = Read("WorldUI/Surfaces/StatPanelSurface.cs");
        string prop = Read("WorldUI/Surfaces/PropInfoSurface.cs");
        string pile = Read("Cards/Piles/PileFanShape.cs");
        string browser = Read("Net/Remote/RemoteBrowserFan.cs");
        string items = Read("Net/Remote/RemoteItemFan.cs");
        t.True(hover.Contains("PrivateViewTilt.ReadingSpot") && hover.Contains("PrivateViewTilt.Facing"),
            "hover target and rotation are bound to the private frame");
        t.True(stat.Contains("PrivateViewTilt.HeldDock") && stat.Contains("PrivateViewTilt.Facing"),
            "held figure dock and facing are bound to the private frame");
        t.True(prop.Contains("StatPanelSurface.TryComputeHeldPose"), "held props reuse the figure's private dock");
        t.True(pile.Contains("Facing(away, head.transform.up)") && pile.Contains("Quaternion.Euler(pitchDegrees, 0f, 0f)")
            && pile.Contains("ReadingPitchDegrees = -12f"), "local pile facing uses head up and retains -12 degree pitch");
        t.True(browser.Contains("PileFanShape.Facing(away, head.up, RemotePileFronts.FanReadingPitchDegrees)")
            && items.Contains("PileFanShape.Facing(away, head.up, RemotePileFronts.FanReadingPitchDegrees)"),
            "both remote pile fans read the owner's head and shared pitch");
        t.True(Read("Cards/Piles/PileBrowser.cs").Contains("PileFanShape.BoardAnchorLive(Vector3.zero)")
            && Read("Cards/Piles/ItemsPile.cs").Contains("PileFanShape.BoardAnchorLive(ItemFanOffset)"),
            "both local pile roots keep their board-local anchors");

        t.Case("world tilt: stick turns keep the fixed plane without re-aiming from an off-board head");
        Quaternion yaw = Axis(Vector3.up, 25f);
        Quaternion aim = Axis(Vector3.up, -35f);
        Quaternion worldTilt = Axis(yaw * aim * Vector3.right, 60f);
        Quaternion tiltedRig = worldTilt * yaw;
        foreach (float degrees in new[] { 0.5f, -0.5f, 45f, -45f })
        {
            Quaternion step = Axis(Vector3.up, degrees);
            Quaternion turned = step * tiltedRig;
            Quaternion turnedYaw = Axis(Vector3.up, 25f + degrees);
            Quaternion expected = Axis(turnedYaw * aim * Vector3.right, 60f) * turnedYaw;
            t.True(Quaternion.Angle(turned, expected) < 1e-4f, "world-up stick turn co-rotates the fixed aim without a plane snap");
            t.True(Mathf.Abs(Quaternion.Angle(turned * Inverse(tiltedRig), step)) < 1e-4f,
                "world-up stick turn leaves no extra rotation to heal");
        }
        string turn = Read("Rig/SnapTurn.cs");
        string turnBody = turn.Substring(turn.IndexOf("private static void Turn("));
        t.True(turnBody.Contains("rig.RotateAround(pivot, Vector3.up, degrees)")
            && !turnBody.Contains("NotifyTiltAxisSnap("), "stick turning rotates the rig without notifying a head re-aim");
        t.True(Read("Rig/VRRigDriver.Recenter.cs").Contains("NotifyTiltAxisSnap(\"recenter\")"),
            "explicit recenter remains an aim event");

        t.Case("phase banner: the announcement stands upright in the player's frame and follows the swing");
        Quaternion heading = Axis(Vector3.up, 40f);
        t.True(PrivateViewTilt.Carry(level, level, heading).Equals(heading),
            "an untilted session carries the placed facing through untouched");
        foreach (Quaternion placed in new[] { level, Axis(Vector3.right, 60f), Axis(new Vector3(0.6f, 0f, 0.8f), 45f) })
        {
            Quaternion placedFacing = placed * heading;
            // A stick turn co-rotates the swing, a tilt click resizes it, a recenter re-aims it.
            foreach (Quaternion now in new[] { level, Axis(Vector3.right, 60f), Axis(Vector3.right, 30f),
                Axis(Vector3.up, 50f) * Axis(Vector3.right, 60f) * Inverse(Axis(Vector3.up, 50f)) })
            {
                Quaternion carried = PrivateViewTilt.Carry(placed, now, placedFacing);
                t.True(Quaternion.Angle(carried, now * heading) < 1e-3f,
                    "the carried facing keeps its heading in the current player frame");
                Vector(t, carried * Vector3.up, PrivateViewTilt.Up(now), "the carried banner's up is the player's up");
                bool swingMoved = Quaternion.Angle(placed, now) > 1f;
                t.True(!swingMoved || (placedFacing * Vector3.up - PrivateViewTilt.Up(now)).sqrMagnitude > 1e-3f,
                    "negative control: a banner left at its placed facing leans once the swing moves");
            }
        }
        string banner = Read("WorldUI/Surfaces/PhaseBannerSurface.cs");
        t.True(banner.Contains("Vector3 up = PrivateViewTilt.Up(swing);")
            && banner.Contains("Quaternion.LookRotation(forward, up)")
            && banner.Contains("Vector3.ProjectOnPlane(position - eye.position, up)")
            && banner.Contains("eye.forward * 1.35f + up * .16f"),
            "the banner is seated and faced about the player's up");
        t.True(!banner.Contains("Quaternion.LookRotation(forward, Vector3.up)")
            && !banner.Contains("+ Vector3.up * .16f"), "no world-up facing or lift remains on the banner");
        t.True(banner.Contains("PrivateViewTilt.Carry(_placedSwing, WindowTilt.Swing, _placedFacing)")
            && banner.Contains("else if (WindowTilt.Engaged)"),
            "the banner follows the live swing only in a session that has tilted");
    }
}
