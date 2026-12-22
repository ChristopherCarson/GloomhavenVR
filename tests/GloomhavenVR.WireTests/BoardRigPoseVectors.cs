using System;
using GloomhavenVR.Cards;
using GloomhavenVR.Net;
using UnityEngine;

namespace GloomhavenVR.WireTests;

internal static class BoardRigPoseVectors
{
    internal static void Run(Harness t)
    {
        t.Case("board rig pose: additive bytes retain the complete legacy prefix");
        var legacy = new AvatarState { WorldScale = 1 };
        var bytes = new byte[AvatarSerializer.MaxSize];
        int prefixLength = AvatarSerializer.Write(in legacy, bytes);
        var prefix = new byte[prefixLength];
        Array.Copy(bytes, prefix, prefixLength);
        var state = legacy;
        state.HasBoardPose = true;
        state.HasBoard = true;
        state.BoardPose = Pose(1, 2, 3);
        state.BoardScale = 2;
        int length = AvatarSerializer.Write(in state, bytes);
        var expected = new byte[prefix.Length + 27];
        Array.Copy(prefix, expected, prefix.Length);
        byte[] tail = Hex.Bytes("46 19 01 00 00 80 3F 00 00 00 40 00 00 40 40 00 00 00 00 00 00 FF 7F 00 00 00 40");
        Array.Copy(tail, 0, expected, prefix.Length, tail.Length);
        t.Wire(expected, bytes, length, "record70 has flag, float positions, quantized rotation and exact scale");
        t.True(AvatarSerializer.TryRead(bytes, length, out AvatarState read), "new board packet reads");
        t.True(read.HasBoardPose && read.HasBoard, "explicit modern presence survives");
        t.Equal(3f, read.BoardPose.Position.z, "sampled world position survives");
        t.Equal(2f, read.BoardScale, "board scale is independent of rig scale");
        t.True(AvatarSerializer.TryRead(prefix, prefix.Length, out read) && !read.HasBoardPose,
            "legacy rig remains accepted without pretending the board is absent");

        t.Case("board rig pose: malformed atomic records cannot supply partial motion");
        for (int n = prefixLength + 1; n < length; n++)
            t.True(!AvatarSerializer.TryRead(bytes, n, out _), "every known-record truncation rejects at " + n);
        foreach (byte bad in new byte[] { 0, 2, 24, 26, 255 })
        {
            var broken = (byte[])bytes.Clone();
            broken[prefixLength + 1] = bad;
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "invalid payload length rejects " + bad);
        }
        foreach (byte bad in new byte[] { 0, 2, 255 })
        {
            var broken = (byte[])bytes.Clone();
            broken[prefixLength + 2] = bad;
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "flags must match exact payload " + bad);
        }
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f, -1f })
        {
            var broken = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(bad), 0, broken, length - 4, 4);
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "invalid scale rejects " + bad);
        }
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            var broken = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(bad), 0, broken, prefixLength + 3, 4);
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "nonfinite position rejects " + bad);
        }
        var duplicate = new byte[length + tail.Length];
        Array.Copy(bytes, duplicate, length);
        Array.Copy(tail, 0, duplicate, length, tail.Length);
        t.True(!AvatarSerializer.TryRead(duplicate, duplicate.Length, out _), "ambiguous duplicate board records reject");
        var future = new byte[length + 4];
        Array.Copy(bytes, future, prefixLength);
        future[prefixLength] = 250; future[prefixLength + 1] = 2;
        future[prefixLength + 2] = 7; future[prefixLength + 3] = 8;
        Array.Copy(tail, 0, future, prefixLength + 4, tail.Length);
        t.True(AvatarSerializer.TryRead(future, future.Length, out read) && read.HasBoard,
            "unknown preceding TLV skips by length without swallowing the board record");
        state.HasBoard = false;
        length = AvatarSerializer.Write(in state, bytes);
        t.Equal(prefixLength + 3, length, "explicit despawn costs three bytes");
        t.True(AvatarSerializer.TryRead(bytes, length, out read) && read.HasBoardPose && !read.HasBoard,
            "despawn is distinct from a legacy packet");

        t.Case("board wrist attachment: additive owner flags share the existing pose clock");
        state.HasBoard = true;
        int ordinaryLength = AvatarSerializer.Write(in state, bytes);
        var ordinary = new byte[ordinaryLength]; Array.Copy(bytes, ordinary, ordinaryLength);
        state.WristBoard = true;
        length = AvatarSerializer.Write(in state, bytes);
        var wristExpected = new byte[ordinaryLength + 3]; Array.Copy(ordinary, wristExpected, ordinaryLength);
        wristExpected[ordinaryLength] = 100; wristExpected[ordinaryLength + 1] = 1; wristExpected[ordinaryLength + 2] = 1;
        t.Wire(wristExpected, bytes, length, "record100 adds only exact 64 01 01 after the untouched original rig/board prefix");
        t.True(AvatarSerializer.TryRead(bytes, length, out read) && read.WristBoard && read.HasBoard,
            "wrist visibility and the same sampled original board pose arrive atomically");
        for (int n = ordinaryLength + 1; n < length; n++)
            t.True(!AvatarSerializer.TryRead(bytes, n, out _), "known wrist record truncation rejects " + n);
        foreach (byte bad in new byte[] { 0, 2, 255 })
        {
            var broken = (byte[])bytes.Clone(); broken[ordinaryLength + 1] = bad;
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "wrist grammar rejects invalid payload length " + bad);
        }
        foreach (byte bad in new byte[] { 2, 255 })
        {
            var broken = (byte[])bytes.Clone(); broken[ordinaryLength + 2] = bad;
            t.True(!AvatarSerializer.TryRead(broken, length, out _), "wrist grammar rejects invalid flag " + bad);
        }
        bytes[ordinaryLength + 2] = 0;
        t.True(AvatarSerializer.TryRead(bytes, length, out read) && !read.WristBoard,
            "explicit ordinary flag is accepted without inventing a wrist attachment");
        var doubled = new byte[length + 3]; Array.Copy(bytes, doubled, length);
        doubled[length] = 100; doubled[length + 1] = 1; doubled[length + 2] = 1;
        t.True(!AvatarSerializer.TryRead(doubled, doubled.Length, out _), "conflicting duplicate wrist records reject");
        var missingBoard = new byte[prefixLength + 3]; Array.Copy(prefix, missingBoard, prefixLength);
        missingBoard[prefixLength] = 100; missingBoard[prefixLength + 1] = 1; missingBoard[prefixLength + 2] = 1;
        t.True(!AvatarSerializer.TryRead(missingBoard, missingBoard.Length, out _), "wrist state cannot precede a missing atomic board statement");
        state.WristBoard = false;
        length = AvatarSerializer.Write(in state, bytes);
        t.Wire(ordinary, bytes, length, "switching wrist mode off restores the exact pre-wrist packet");
        t.True(AvatarSerializer.TryRead(bytes, length, out read) && !read.WristBoard,
            "optional absence clears the earlier owner's wrist state");

        t.Case("board rig pose: delayed extras cannot rewind or revive modern motion");
        var target = new RemoteBoardPoseState();
        var extras = new PresenceState { HasBoard = true, Board = Pose(2, 0, 0), BoardScale = 1 };
        target.AcceptPresence(in extras);
        t.True(target.HasBoard && target.Pose.Position.x == 2, "legacy/join fallback remains available");
        state.HasBoard = true; state.BoardPose = Pose(4, 0, 0); state.BoardScale = 3;
        state.WristBoard = true;
        target.AcceptRig(in state);
        target.AcceptPresence(in extras);
        t.True(target.WristBoard, "slow fragmented presence cannot unhide fast owner wrist controls");
        state.WristBoard = false; target.AcceptRig(in state);
        t.True(!target.WristBoard, "the next owner ordinary rig sample restores controls without viewer settings");
        t.True(target.HasBoard && target.Pose.Position.x == 4 && target.Scale == 3,
            "earlier fragmented presence cannot replace the head-aligned pose or scale");
        state.HasBoard = false;
        target.AcceptRig(in state);
        target.AcceptPresence(in extras);
        t.True(!target.HasBoard, "delayed presence cannot revive despawned board");
        target.AcceptRig(in legacy);
        target.AcceptPresence(in extras);
        t.True(!target.HasBoard, "legacy packet after modern ownership cannot reopen fallback");
        state.HasBoard = true; state.BoardPose = Pose(-5, 6, 7);
        target.AcceptRig(in state);
        t.True(target.HasBoard && target.Pose.Position.x == -5, "recenter/new spawn adopts exact owner pose");
        for (int frame = 0; frame < 20; frame++)
        {
            // Follow/fixed are deliberately absent from this contract: actual owner poses
            // supply motion. An assumed head attachment would move the fixed case wrongly.
            state.Head = Pose(frame * 2, 1, 0);
            state.BoardPose = Pose(frame < 10 ? frame : 9, 0, 0);
            target.AcceptRig(in state);
            target.AcceptPresence(in extras);
            t.Equal(frame < 10 ? (float)frame : 9f, target.Pose.Position.x,
                "follow motion and fixed pose retain each atomic target " + frame);
        }
        var reconnect = new RemoteBoardPoseState();
        reconnect.AcceptPresence(in extras);
        t.True(reconnect.HasBoard && reconnect.Pose.Position.x == 2, "new peer lifetime restores legacy fallback");

        t.Case("board arrival: actual seat faces player horizontally regardless of height");
        Vector3 head = new(10, 20, 30);
        foreach (Vector3 seat in new[] { new Vector3(-2, -3, 1), new Vector3(2, -8, 1),
                     new Vector3(0, 4, -2), new Vector3(-40, -200, -10) })
        {
            Vector3 heading = BoardPlacementPose.Heading(head, head + seat, Vector3.forward);
            Vector3 towardSeat = new Vector3(seat.x, 0, seat.z).normalized;
            t.True(Vector3.Dot(heading, towardSeat) > .99999f,
                "left/right/behind/scaled arrival points the board's player edge toward the head");
            t.Equal(0f, heading.y, "spawn heading adds neither pitch nor roll");
        }
        Vector3 fallback = BoardPlacementPose.Heading(head, head + Vector3.up, Vector3.right);
        t.True(fallback.x == 1 && fallback.y == 0, "degenerate seat retains valid head heading");
        fallback = BoardPlacementPose.Heading(head, head, Vector3.up);
        t.True(fallback.z == 1, "vertical head and coincident board retain finite fallback");

        t.Case("board arrival: scenario map exclusion keeps spawning control board clear of map and walls");
        t.Equal(0.18f, BoardPlacementPose.ClearanceRadiusForApparentWidth(0.30f), "small board clamps clearance radius to 0.18m floor");
        t.True(Mathf.Abs(BoardPlacementPose.ClearanceRadiusForApparentWidth(0.50f) - 0.22f) < 1e-4f,
            "standard 0.50m board maps to 0.22m clearance radius matching DefaultBoardClearanceMeters");
        t.Equal(0.28f, BoardPlacementPose.ClearanceRadiusForApparentWidth(0.90f), "large board clamps clearance radius to 0.28m ceiling");
        Vector3 mapCenter = new(0f, 0f, 0f);
        Vector2 mapHalf = new(10f, 8f);
        float scale = 10f; // 1 m = 10 wu; SpawnRing seats player 0.35 m outside -> z = -11.5, y = 6.5

        // 1. Default SpawnRing seat (-0.45 left, -0.32 down, +0.28 forward) puts board at z = -8.7 (only 0.07 m outside hexes, inside wall/board margin).
        Vector3 southHead = new(0f, 6.5f, -11.5f);
        Vector3 defaultSeat = new(-4.5f, 3.3f, -8.7f);
        t.True(BoardPlacementPose.IsInsideScenarioMap(defaultSeat, mapCenter, mapHalf, scale, out float penDefault) && penDefault > 0.20f,
            "default forward seat at 0.35m SpawnRing clearance overlaps expanded map/wall zone");
        t.True(BoardPlacementPose.KeepClearOfScenarioMap(southHead, ref defaultSeat, mapCenter, mapHalf, scale, out _),
            "KeepClearOfScenarioMap adjusts overlapping default spawn seat");
        t.True(!BoardPlacementPose.IsInsideScenarioMap(defaultSeat, mapCenter, mapHalf, scale, out float penAfter) && penAfter == 0f,
            "adjusted default spawn seat is strictly clear of map and walls with zero penetration");
        float southReach = new Vector2(defaultSeat.x - southHead.x, defaultSeat.z - southHead.z).magnitude / scale;
        t.True(southReach >= 0.38f && southReach <= 0.70f,
            $"adjusted seat stays within comfortable reach ({southReach:F2}m)");
        t.True(defaultSeat.z > southHead.z - 0.6f, "adjusted seat is not pushed behind the player");

        // 2. Player looked 35° left during load -> candidate lands deep inside the hexes (-2.1, 3.3, -6.7).
        Vector3 obliqueSeat = new(-2.1f, 3.3f, -6.7f);
        t.True(BoardPlacementPose.KeepClearOfScenarioMap(southHead, ref obliqueSeat, mapCenter, mapHalf, scale, out _),
            "oblique head-yaw spawn deep inside hexes is pulled out");
        t.True(!BoardPlacementPose.IsInsideScenarioMap(obliqueSeat, mapCenter, mapHalf, scale, out _),
            "oblique spawn clears map footprint");
        float obliqueReach = new Vector2(obliqueSeat.x - southHead.x, obliqueSeat.z - southHead.z).magnitude / scale;
        t.True(obliqueReach >= 0.37f && obliqueReach <= 0.75f,
            $"oblique pull-out preserves comfortable side reach instead of landing in face ({obliqueReach:F2}m)");

        // 3. West-side seat with head looking straight sideways (candidate directly inside map at x=-6.0, z=0).
        Vector3 westHead = new(-13.5f, 6.5f, 0f);
        Vector3 westSeat = new(-6.0f, 3.3f, 0f);
        t.True(BoardPlacementPose.KeepClearOfScenarioMap(westHead, ref westSeat, mapCenter, mapHalf, scale, out _),
            "west-side in-map candidate clears map");
        t.True(!BoardPlacementPose.IsInsideScenarioMap(westSeat, mapCenter, mapHalf, scale, out _),
            "west-side adjusted seat is outside expanded X boundary");
        t.True(westSeat.x <= -(mapHalf.x + BoardPlacementPose.DefaultWallMarginWorld + (BoardPlacementPose.DefaultBoardClearanceMeters + BoardPlacementPose.ClearancePushEpsilonMeters) * scale) + 1e-4f,
            "west-side board exits onto player's own west side with safety epsilon (never across the map)");

        // 4. Already clear seat (outside footprint or above wall height) is untouched.
        Vector3 clearOutside = new(-4.5f, 3.3f, -11.5f);
        Vector3 clearBefore = clearOutside;
        t.True(!BoardPlacementPose.KeepClearOfScenarioMap(southHead, ref clearOutside, mapCenter, mapHalf, scale, out _),
            "already-clear seat outside map is untouched");
        t.Equal(clearBefore, clearOutside, "untouched seat keeps exact coordinates");
        Vector3 clearAbove = new(0f, 7.0f, 0f);
        t.True(!BoardPlacementPose.IsInsideScenarioMap(clearAbove, mapCenter, mapHalf, scale, out _),
            "board floating above wall clearance height is already clear");

        // 5. Head hovering over the map (pre-SpawnRing board-blind fallback, head y=3.0, board y=-0.2 underground): lifts cleanly above floor/walls.
        Vector3 overMapHead = new(0f, 6.5f, 0f);
        Vector3 undergroundBoard = new(-2.5f, -0.2f, 1.5f);
        t.True(BoardPlacementPose.KeepClearOfScenarioMap(overMapHead, ref undergroundBoard, mapCenter, mapHalf, scale, out _),
            "over-map underground spawn triggers vertical clearance fallback");
        t.True(undergroundBoard.y >= mapCenter.y + BoardPlacementPose.DefaultScenarioWallTopWorld + BoardPlacementPose.DefaultBoardBottomMeters * scale - 1e-3f
            || undergroundBoard.y >= overMapHead.y + 0.08f * scale - 1e-3f,
            $"over-map fallback lifts board cleanly above walls/floor (y={undergroundBoard.y:F2})");
    }

    private static RigPose Pose(float x, float y, float z) => new()
        { Position = new Vector3(x, y, z), Rotation = Quaternion.identity };
}
