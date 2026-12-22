using UnityEngine;

namespace GloomhavenVR.Cards;

/// <summary>
/// Pure control-board arrival geometry: player-facing heading and scenario-map exclusion so a
/// spawning or arrival-reseated board never lands inside the dungeon footprint or walls.
/// </summary>
internal static class BoardPlacementPose
{
    /// <summary>Outer wall/prop margin outside the hex tile footprint, world units.</summary>
    internal const float DefaultWallMarginWorld = 1.0f;

    /// <summary>Dungeon wall clearance above the scenario hex plane, world units (matches
    /// <c>ModalFallback</c>'s measured 3.4–3.7 wu stone wall ceiling).</summary>
    internal const float DefaultScenarioWallTopWorld = 4.2f;

    /// <summary>Default horizontal board front-to-back clearance radius, real metres. Sized for
    /// the angled control board (~0.50 m wide) plus its docked right-side pile stacks so neither
    /// the frame nor the discard/burn/items stacks graze dungeon stone walls.</summary>
    internal const float DefaultBoardClearanceMeters = 0.22f;

    /// <summary>Small extra horizontal push past the exclusion boundary (5 mm) so a cleared board
    /// is strictly outside <see cref="IsInsideScenarioMap"/> without float boundary chatter.</summary>
    internal const float ClearancePushEpsilonMeters = 0.005f;

    /// <summary>Default vertical clearance below the tilted board centre, real metres.</summary>
    internal const float DefaultBoardBottomMeters = 0.16f;

    private const float MaxPullBackBehindHeadMeters = 0.05f;
    private const float MinSideReachMeters = 0.38f;
    private const float MaxClearedReachMeters = 0.90f;

    /// <summary>Single shared horizontal clearance radius for a board of the given apparent width
    /// (real metres), used identically by placement (<c>PlayTray.PlaceAtHead</c>) and arrival
    /// inspection (<c>PlayTray.IsBoardInsideScenarioMap</c>).</summary>
    internal static float ClearanceRadiusForApparentWidth(float apparentWidthMeters) =>
        Mathf.Clamp(apparentWidthMeters * 0.44f, 0.18f, 0.28f);

    internal static Quaternion FacePlayer(Vector3 head, Vector3 board, Vector3 fallbackForward,
        float pitchDegrees)
        => Quaternion.LookRotation(Heading(head, board, fallbackForward), Vector3.up)
            * Quaternion.Euler(pitchDegrees, 0f, 0f);

    internal static Vector3 Heading(Vector3 head, Vector3 board, Vector3 fallbackForward)
    {
        Vector3 heading = board - head;
        heading.y = 0f;
        if (heading.sqrMagnitude < 1e-8f)
        {
            heading = fallbackForward;
            heading.y = 0f;
        }
        if (heading.sqrMagnitude < 1e-8f) heading = Vector3.forward;
        return heading.normalized;
    }

    /// <summary>
    /// True when a board centred at <paramref name="boardPos"/> horizontally penetrates the
    /// expanded scenario map footprint (<paramref name="mapOuterHalfWorld"/> + outer dungeon wall
    /// margin + board radius) AND its bottom edge sits below the dungeon wall clearance height.
    /// </summary>
    internal static bool IsInsideScenarioMap(
        Vector3 boardPos, Vector3 mapCenter, Vector2 mapOuterHalfWorld,
        float rigScale, out float penetrationMeters,
        float boardRadiusMeters = DefaultBoardClearanceMeters,
        float boardHalfHeightMeters = DefaultBoardBottomMeters,
        float wallClearanceWorld = DefaultScenarioWallTopWorld)
    {
        penetrationMeters = 0f;
        float scale = Mathf.Max(rigScale, 1e-4f);
        float expandWorld = DefaultWallMarginWorld + Mathf.Max(0f, boardRadiusMeters) * scale;
        float exX = Mathf.Max(0f, mapOuterHalfWorld.x) + expandWorld;
        float exZ = Mathf.Max(0f, mapOuterHalfWorld.y) + expandWorld;
        float penX = exX - Mathf.Abs(boardPos.x - mapCenter.x);
        float penZ = exZ - Mathf.Abs(boardPos.z - mapCenter.z);
        if (penX <= 0f || penZ <= 0f)
            return false;
        float boardBottomY = boardPos.y - Mathf.Max(0f, boardHalfHeightMeters) * scale;
        if (boardBottomY >= mapCenter.y + wallClearanceWorld)
            return false;
        penetrationMeters = Mathf.Min(penX, penZ) / scale;
        return true;
    }

    /// <summary>
    /// Keep a spawning control board clear of the scenario map footprint and dungeon walls.
    /// Prefers pulling the board horizontally back to the player's own side of the map edge
    /// (keeping comfortable side reach without pushing behind the player); falls back to lifting
    /// vertically above the floor/wall plane when the player's head itself is over the map or
    /// zoomed too close for a horizontal pull-back. Returns true only when <paramref name="boardPos"/>
    /// was adjusted.
    /// </summary>
    internal static bool KeepClearOfScenarioMap(
        Vector3 headPos, ref Vector3 boardPos, Vector3 mapCenter, Vector2 mapOuterHalfWorld,
        float rigScale, out float penetrationMeters,
        float boardRadiusMeters = DefaultBoardClearanceMeters,
        float boardHalfHeightMeters = DefaultBoardBottomMeters,
        float wallClearanceWorld = DefaultScenarioWallTopWorld)
    {
        if (!IsInsideScenarioMap(boardPos, mapCenter, mapOuterHalfWorld, rigScale,
                out penetrationMeters, boardRadiusMeters, boardHalfHeightMeters, wallClearanceWorld))
            return false;

        float scale = Mathf.Max(rigScale, 1e-4f);
        float expandWorld = DefaultWallMarginWorld + Mathf.Max(0f, boardRadiusMeters) * scale;
        float pushEpsWorld = ClearancePushEpsilonMeters * scale;
        float exX = Mathf.Max(0f, mapOuterHalfWorld.x) + expandWorld;
        float exZ = Mathf.Max(0f, mapOuterHalfWorld.y) + expandWorld;

        float hx = headPos.x - mapCenter.x;
        float hz = headPos.z - mapCenter.z;
        float headOutX = Mathf.Abs(hx) - mapOuterHalfWorld.x;
        float headOutZ = Mathf.Abs(hz) - mapOuterHalfWorld.y;

        if (headOutX > 0f || headOutZ > 0f)
        {
            Vector3 candidate = boardPos;
            Vector3 tangent;
            if (headOutZ >= headOutX)
            {
                float signZ = hz >= 0f ? 1f : -1f;
                candidate.z = mapCenter.z + signZ * (exZ + pushEpsWorld);
                // Left tangent for a player facing the map along (0, 0, -signZ).
                tangent = new Vector3(signZ, 0f, 0f);
            }
            else
            {
                float signX = hx >= 0f ? 1f : -1f;
                candidate.x = mapCenter.x + signX * (exX + pushEpsWorld);
                // Left tangent for a player facing the map along (-signX, 0, 0).
                tangent = new Vector3(0f, 0f, -signX);
            }

            Vector3 flatDelta = new Vector3(candidate.x - headPos.x, 0f, candidate.z - headPos.z);
            float reachMeters = flatDelta.magnitude / scale;
            if (reachMeters < MinSideReachMeters)
            {
                float sideProj = Vector3.Dot(flatDelta, tangent);
                Vector3 slideDir = sideProj < -1e-4f ? -tangent : tangent;
                float need = MinSideReachMeters * scale;
                float along = Vector3.Dot(flatDelta, slideDir);
                Vector3 perp = flatDelta - slideDir * along;
                float perpSq = perp.sqrMagnitude;
                float targetAlong = perpSq < need * need ? Mathf.Sqrt(need * need - perpSq) : along;
                candidate += slideDir * (targetAlong - along);
                flatDelta = new Vector3(candidate.x - headPos.x, 0f, candidate.z - headPos.z);
                reachMeters = flatDelta.magnitude / scale;
            }

            Vector3 headOutFlat = new Vector3(hx, 0f, hz);
            float behindHeadMeters = headOutFlat.sqrMagnitude > 1e-6f
                ? Vector3.Dot(flatDelta, headOutFlat.normalized) / scale
                : 0f;

            if (reachMeters <= MaxClearedReachMeters && behindHeadMeters <= MaxPullBackBehindHeadMeters)
            {
                boardPos = candidate;
                return true;
            }
        }

        float neededCenterY = mapCenter.y + wallClearanceWorld + Mathf.Max(0f, boardHalfHeightMeters) * scale;
        float floorClearY = mapCenter.y + Mathf.Max(0f, boardHalfHeightMeters) * scale;
        float ceilingY = headPos.y + 0.08f * scale;
        float targetY = Mathf.Min(neededCenterY, ceilingY);
        if (targetY < floorClearY)
            targetY = Mathf.Min(floorClearY, headPos.y + 0.20f * scale);
        if (targetY > boardPos.y)
            boardPos.y = targetY;
        return true;
    }
}
