using System;
using System.Collections.Generic;
using System.Linq;
using GloomhavenVR.Cards;
using GloomhavenVR.Net;
using UnityEngine;

namespace GloomhavenVR.WireTests;

/// <summary>
/// Multi-row hand fan choreography, insertion-gap bijection, close-range upper-row reading pitch,
/// cross-row <see cref="CardRowFlight"/> arc, <see cref="AvatarMirror"/> pitch recovery, and
/// byte-exact Record 28 golden vectors for the 5 Build 781 FrosthavenVR hand-fan parity fields
/// (ids 182, 183, 205, 240, 241).
/// </summary>
internal static class HandFanRowsVectors
{
    private const float Width = 0.0635f;
    private const float Aspect = 88f / 63.5f;

    private static void Near(Harness t, float actual, float expected, string what, float eps = 1e-4f)
        => t.True(Mathf.Abs(actual - expected) <= eps, $"{what}: {actual} != {expected}");

    private static HandFanRows BuildRows(int total, int cardsPerRow, float gap = 0.12f, float spread = 1f,
        float aspect = Aspect, float bow = -0.012f, int heldSlot = -1)
    {
        var rows = new HandFanRows();
        rows.Begin(total, Width, aspect, new HandFanRows.Options(
            cardsPerRow, gap, spread, 103f, 14f, 0.2192f, 0.55f, 0.85f, true, 10, bow, 2f, 3), heldSlot);
        for (int i = 0; i < total; i++)
            rows.Add(i % 2 == 0 ? aspect : aspect - 0.08f);
        rows.FinishRows();
        return rows;
    }

    internal static void Run(Harness t)
    {
        t.Case("hand-fan rows: single-row mode (CardsPerRow=0) preserves exact original fan");
        var oneRow = BuildRows(9, 0, gap: 0.65f, spread: 1.45f);
        float origStep = CardFanLayout.Step(9, 103f, 14f);
        float origFill = CardFanLayout.Fill(9, true, 10);
        float origRadius = CardFanLayout.Radius(0.2192f, Width, Aspect, origStep);
        var origSeat0 = CardFanLayout.HandSeat(0, 9, origStep, origRadius, 0.55f * origFill, 0.85f * origFill,
            Width, Aspect, CardFanLayout.BowDepth(0, 9, -0.012f, 2f, 3, 10));
        t.Equal(1, oneRow.RowCount, "disabled multi-row keeps exactly one row");
        t.Equal(9, oneRow.RowFor(8).End, "all 9 cards stay in row 0");
        Near(t, oneRow[0].X, origSeat0.X, "row spread ignored when multi-row disabled");
        Near(t, oneRow[0].Y, origSeat0.Y, "row gap ignored when multi-row disabled");
        t.True(oneRow.TryInsertion(oneRow[0].X - 0.02f, oneRow[0].Y, oneRow[0].Z, Aspect, -1, out var sLeft) && sLeft.Index == 0,
            "single-row preserves outer left insertion");
        t.True(oneRow.TryInsertion(oneRow[8].X + 0.02f, oneRow[8].Y, oneRow[8].Z, Aspect, -1, out var sRight) && sRight.Index == 9,
            "single-row preserves outer right insertion");

        t.Case("hand-fan rows: multi-row splitting, gap, spread, virtual upper row & full-row guards");
        var rows11 = BuildRows(11, 5);
        t.Equal(3, rows11.RowCount, "11 cards at 5/row produces 3 rows (5+5+1)");
        t.Equal(5, rows11.RowFor(0).End, "row 0 ends at 5");
        t.Equal(10, rows11.RowFor(5).End, "row 1 ends at 10");
        t.Equal(1, rows11.RowFor(10).Count, "row 2 holds the overflow card");
        float lowestAbove = Enumerable.Range(5, 5).Min(i => rows11[i].Y - rows11[i].Extent(90f));
        float highestBelow = Enumerable.Range(0, 5).Max(i => rows11[i].Y + rows11[i].Extent(90f));
        Near(t, lowestAbove - highestBelow, Width * Aspect * 0.12f, "vertical row gap exact across rolled silhouettes");
        Near(t, BuildRows(11, 5, gap: 0.30f)[7].Y - rows11[7].Y, Width * Aspect * 0.18f, "row gap changes vertical lift linearly");
        Near(t, BuildRows(11, 5, spread: 1.25f)[5].X, rows11[5].X * 1.25f, "row spread scales upper rows identically");

        // Row-2 insertion gap does not shift row-0 resting X.
        t.True(rows11.TryInsertion(rows11[7].X + 0.001f, rows11[7].Y, rows11[7].Z, Aspect, -1, out var upperGap)
            && upperGap.RowIndex == 1 && upperGap.Index == 8, "row-1 aim selects row-1 gap");
        float lowerX0 = rows11[0].X;
        float upperX7 = rows11[7].X;
        rows11.OpenGap(upperGap, -0.45f, 1.6f);
        Near(t, rows11[0].X, lowerX0, "opening row-1 gap leaves row-0 resting X untouched");
        t.True(Mathf.Abs(rows11[7].X - upperX7) > 0.005f, "row-1 spreads around its insertion cue");

        // Virtual upper row above a full single row + empty hand.
        var full5 = BuildRows(5, 5);
        float handTop = Enumerable.Range(0, 5).Max(i => full5[i].Y + full5[i].Extent(90f));
        float aboveY = handTop + Width * Aspect * 0.62f;
        t.True(full5.TryInsertion(0f, aboveY, -0.02f, Aspect, -1, out var newUpper)
            && newUpper.RowIndex == 1 && newUpper.Index == 5, "full row offers prospective virtual upper row");
        t.True(!full5.TryInsertion(1f, aboveY, 0f, Aspect, 1, out _), "out-of-reach space rejected");
        t.True(BuildRows(0, 5).TryInsertion(0f, 0f, 0f, Aspect, -1, out var emptyFirst)
            && emptyFirst.Index == 0 && emptyFirst.RowIndex == 0, "empty multi-row hand accepts first card");

        // Full-row outer-edge rejection vs interior acceptance.
        var twoRows9 = BuildRows(9, 5); // row 0 full (5), row 1 partial (4)
        t.True(!twoRows9.TryInsertion(twoRows9[0].X - 0.02f, twoRows9[0].Y, twoRows9[0].Z, Aspect, -1, out _),
            "full row outer left edge rejected");
        t.True(!twoRows9.TryInsertion(twoRows9[4].X + 0.02f, twoRows9[4].Y, twoRows9[4].Z, Aspect, -1, out _),
            "full row outer right edge rejected");
        t.True(twoRows9.TryInsertion((twoRows9[1].X + twoRows9[2].X) * 0.5f, twoRows9[1].Y, twoRows9[1].Z, Aspect, -1, out var midFull)
            && midFull.RowIndex == 0 && midFull.Index == 2, "full row interior gap accepted");
        t.True(twoRows9.TryInsertion(twoRows9[5].X - 0.02f, twoRows9[5].Y, twoRows9[5].Z, Aspect, -1, out var topL)
            && topL.RowIndex == 1 && topL.Index == 5, "partial upper row outer left accepted");
        t.True(twoRows9.TryInsertion(twoRows9[8].X + 0.02f, twoRows9[8].Y, twoRows9[8].Z, Aspect, -1, out var topR)
            && topR.RowIndex == 1 && topR.Index == 9, "partial upper row outer right accepted");

        t.Case("hand-fan rows: held-slot vacancy preservation & zero lower-row twitch");
        var optsVac = new HandFanRows.Options(5, 0.05f, 1.0f, 40f, 14f, 0.20f, 0.55f, 0.85f, true, 10, -0.03f, 2f, 3);
        var rest10 = new HandFanRows();
        rest10.Begin(10, Width, Aspect, optsVac);
        for (int i = 0; i < 10; i++) rest10.Add(Aspect);
        rest10.FinishRows();

        var lowerHeld = new HandFanRows();
        lowerHeld.Begin(9, Width, Aspect, optsVac, heldSlot: 2);
        for (int i = 0; i < 9; i++) lowerHeld.Add(Aspect);
        lowerHeld.FinishRows();
        t.Equal(0, lowerHeld.RowIndexFor(3), "lower-row tail stays in row 0 while row-0 card held");
        t.Equal(1, lowerHeld.RowIndexFor(4), "former card 5 stays in row 1 instead of compacting down");
        t.True(!lowerHeld.SharesRow(3, 4), "row 0 tail and row 1 head do not share a row");
        Near(t, lowerHeld[4].Z, rest10[5].Z, "upper row Z plane unchanged when lower-row card lifted");
        t.True(lowerHeld.TryInsertion(lowerHeld[0].X - Width, lowerHeld[0].Y, lowerHeld[0].Z, Aspect, 0, out var gL)
            && gL.RowIndex == 0 && gL.Index == 0, "vacated lower row accepts outer left re-insertion");
        t.True(lowerHeld.TryInsertion(lowerHeld[3].X + Width, lowerHeld[3].Y, lowerHeld[3].Z, Aspect, 0, out var gR)
            && gR.RowIndex == 0 && gR.Index == 4, "vacated lower row accepts outer right re-insertion");
        t.True(!lowerHeld.TryInsertion(lowerHeld[4].X - Width, lowerHeld[4].Y, lowerHeld[4].Z, Aspect, 1, out _),
            "upper row leading edge rejected while lower row has vacancy");

        // Zero lower-row twitch when lifting / inserting in upper row across bow signs.
        foreach (float bow in new[] { -0.06f, -0.03f, 0f, 0.04f })
        {
            var bOpts = new HandFanRows.Options(5, 0.05f, 1f, 40f, 14f, 0.20f, 0.55f, 0.85f, true, 10, bow, 2f, 3);
            var r10 = new HandFanRows();
            r10.Begin(10, Width, Aspect, bOpts);
            for (int i = 0; i < 10; i++) r10.Add(Aspect);
            r10.FinishRows();
            var p10 = new List<(CardFanLayout.Plane Plane, float Roll)>();
            r10.PlacePlanes(p10, -0.28f, 1f, false, 0f, 5f, 0.14f, 0.02f, null);

            var uHeld = new HandFanRows();
            uHeld.Begin(9, Width, Aspect, bOpts, heldSlot: 7);
            for (int i = 0; i < 9; i++) uHeld.Add(Aspect);
            uHeld.FinishRows();
            t.True(uHeld.TryInsertion((uHeld[6].X + uHeld[7].X) * 0.5f, uHeld[6].Y, uHeld[6].Z, Aspect, 1, out var uGap)
                && uGap.RowIndex == 1, "upper-row insertion gap found for bow " + bow);
            uHeld.OpenGap(uGap, -0.28f, 1.6f);
            var pGap = new List<(CardFanLayout.Plane Plane, float Roll)>();
            uHeld.PlacePlanes(pGap, -0.28f, 1f, false, 0f, 5f, 0.14f, 0.02f, uGap);

            for (int i = 0; i < 5; i++)
            {
                Near(t, pGap[i].Plane.X, p10[i].Plane.X, $"lower-row X bit-stable (bow={bow}, i={i})", 1e-5f);
                Near(t, pGap[i].Plane.Y, p10[i].Plane.Y, $"lower-row Y bit-stable (bow={bow}, i={i})", 1e-5f);
                Near(t, pGap[i].Plane.Z, p10[i].Plane.Z, $"lower-row Z bit-stable (bow={bow}, i={i})", 1e-5f);
                Near(t, pGap[i].Plane.SlopeX, p10[i].Plane.SlopeX, $"lower-row SlopeX bit-stable (bow={bow}, i={i})", 1e-5f);
                Near(t, pGap[i].Plane.ReadingPitch, p10[i].Plane.ReadingPitch, $"lower-row ReadingPitch bit-stable (bow={bow}, i={i})", 1e-5f);
                Near(t, pGap[i].Roll, p10[i].Roll, $"lower-row Roll bit-stable (bow={bow}, i={i})", 1e-5f);
            }
        }

        t.Case("hand-fan rows: close-range upper-row reading pitch stays collision-free");
        const float tallAspect = 550f / 316f;
        foreach (float depth in new[] { 0.14f, 0.22f, 0.50f })
        {
            var reading = BuildRows(10, 5, aspect: tallAspect);
            var homes = Enumerable.Range(0, reading.Count).Select(i => reading[i]).ToList();
            var planes = new List<(CardFanLayout.Plane Plane, float Roll)>();
            reading.PlacePlanes(planes, -depth, 1f, false, 0f, 1f, 0.14f, 0.02f, null);
            if (depth >= 0.50f)
            {
                for (int i = 0; i < homes.Count; i++)
                    Near(t, planes[i].Plane.ReadingPitch, 0f, "ordinary distance keeps zero reading pitch", 1e-5f);
                continue;
            }
            t.True(planes[7].Plane.ReadingPitch < -10f, "close range tilts upper row toward eye at depth " + depth);
            float lowerTop = Enumerable.Range(0, 5).Max(i => planes[i].Plane.Y
                + planes[i].Plane.VerticalExtent(homes[i], new CardFanLayout.RowPitch(0f)));
            float upperBottom = Enumerable.Range(5, 5).Min(i => planes[i].Plane.Y
                - planes[i].Plane.VerticalExtent(homes[i], new CardFanLayout.RowPitch(-planes[i].Plane.ReadingPitch * Mathf.Deg2Rad)));
            t.True(upperBottom >= lowerTop - 1e-4f, $"tilted upper row clears lower row at depth {depth}");
        }

        t.Case("hand-fan rows: CardRowFlight cross-row arc, hitch cap & same-row zero-arc slide");
        var flight = new CardRowFlight();
        t.True(!flight.Active && !flight.CrossRow, "fresh CardRowFlight starts inactive");
        flight.Begin(0.1f, 0f, -0.02f, 0f, 0f, 0f, 1f, crossRow: true);
        t.True(flight.Active && flight.CrossRow, "cross-row flight activates");
        float midS = 0f, peakArc = 0f;
        for (int k = 0; k < 4; k++)
        {
            midS = flight.Tick(0.0425f, out float arcZ); // 4 * 0.0425 = 0.17s = midpoint of 0.34s
            peakArc = Mathf.Min(peakArc, arcZ);
        }
        Near(t, midS, 0.5f, "cross-row flight hits midpoint at half duration", 1e-4f);
        t.True(peakArc < -0.035f, "cross-row flight arcs -36 mm toward eye");
        float afterHitch = flight.Tick(5.0f, out _);
        t.True(flight.Active && afterHitch < 1f, "5s hitch clamped to 50ms cannot teleport flight");
        for (int k = 0; k < 6 && flight.Active; k++) flight.Tick(0.05f, out _);
        t.True(!flight.Active && !flight.CrossRow, "cross-row flight completes cleanly");
        flight.Begin(0f, 0f, 0f, 0f, 0f, 0f, 1f, crossRow: false);
        flight.Tick(0.05f, out float sameArc);
        t.True(flight.Active && !flight.CrossRow, "same-row slide runs without cross-row flag");
        Near(t, sameArc, 0f, "same-row slide keeps zero Z arc", 1e-6f);

        t.Case("hand-fan rows: exhaustive Record-71 TryResolveGap bijection with TryInsertion");
        int bijectionChecked = 0;
        foreach (int perRow in new[] { 0, 2, 3, 4, 5, 7 })
        {
            for (int count = 0; count <= 12; count++)
            {
                for (int heldSlot = -1; heldSlot <= count; heldSlot++)
                {
                    if (heldSlot >= 0 && (perRow == 0 || count == 0)) continue;
                    var fan = BuildRows(count, perRow, gap: 0.14f, spread: 1.12f, heldSlot: heldSlot);
                    // Probe every possible x/y around every existing card + outer edges + virtual upper row!
                    var probes = new List<(float X, float Y, float Z, int Pref)>();
                    if (count == 0)
                    {
                        probes.Add((0f, 0f, 0f, 0));
                    }
                    else
                    {
                        for (int r = 0; r < fan.RowCount; r++)
                        {
                            var row = fan.RowAt(r);
                            if (row.Count == 0) continue;
                            probes.Add((fan[row.First].X - Width * 0.5f, fan[row.First].Y, fan[row.First].Z, r));
                            probes.Add((fan[row.End - 1].X + Width * 0.5f, fan[row.End - 1].Y, fan[row.End - 1].Z, r));
                            for (int idx = row.First; idx < row.End - 1; idx++)
                                probes.Add(((fan[idx].X + fan[idx + 1].X) * 0.5f, fan[idx].Y, fan[idx].Z, r));
                        }
                        float topY = Enumerable.Range(0, count).Max(i => fan[i].Y + fan[i].Extent(90f));
                        probes.Add((0f, topY + Width * Aspect * 0.62f, -0.02f, fan.RowCount));
                    }
                    foreach (var p in probes)
                    {
                        if (!fan.TryInsertion(p.X, p.Y, p.Z, Aspect, p.Pref, out var inserted))
                            continue;
                        t.True(fan.TryResolveGap(inserted.Index, Aspect, out var resolved),
                            $"TryResolveGap must succeed for owner-emitted gap {inserted.Index} (perRow={perRow}, count={count}, held={heldSlot})");
                        t.Equal(inserted.RowIndex, resolved.RowIndex,
                            $"remote Record-71 row matches owner row (perRow={perRow}, count={count}, held={heldSlot}, gap={inserted.Index})");
                        t.Equal(inserted.Index, resolved.Index, "gap index preserved");
                        Near(t, resolved.Cue.X, inserted.Cue.X, "remote cue X matches owner cue X", 1e-5f);
                        Near(t, resolved.Cue.Y, inserted.Cue.Y, "remote cue Y matches owner cue Y", 1e-5f);
                        Near(t, resolved.Cue.Z, inserted.Cue.Z, "remote cue Z matches owner cue Z", 1e-5f);
                        Near(t, resolved.Cue.Width, inserted.Cue.Width, "remote cue Width matches owner cue Width", 1e-5f);
                        Near(t, resolved.Cue.Height, inserted.Cue.Height, "remote cue Height matches owner cue Height", 1e-5f);
                        Near(t, resolved.Cue.Roll, inserted.Cue.Roll, "remote cue Roll matches owner cue Roll", 1e-5f);
                        bijectionChecked++;
                    }
                }
            }
        }
        t.True(bijectionChecked > 2500, $"exhaustive TryResolveGap bijection checked {bijectionChecked} multi-row insertion states");

        t.Case("hand-fan multiplayer: Record 28 byte-exact golden vectors for ids 182, 183, 205, 240, 241");
        t.Equal(2, NetProtocol.BoardTuneFieldWidth(NetProtocol.TuneFanRowGap), "id 182 is 2-byte FACTOR");
        t.Equal(2, NetProtocol.BoardTuneFieldWidth(NetProtocol.TuneFanRowSpread), "id 183 is 2-byte FACTOR");
        t.Equal(2, NetProtocol.BoardTuneFieldWidth(NetProtocol.TuneFanPitchDegrees), "id 205 is 2-byte ANGLE");
        t.Equal(1, NetProtocol.BoardTuneFieldWidth(NetProtocol.TuneFanRowsEnabledOn), "id 240 is 1-byte COUNT/BOOL");
        t.Equal(1, NetProtocol.BoardTuneFieldWidth(NetProtocol.TuneFanCardsPerRow), "id 241 is 1-byte COUNT");

        // Hand-derived golden field stream in strictly ascending ID order:
        //   182 (0xB6) : Factor 0.16   -> round(160)   = 0x00A0 -> A0 00
        //   183 (0xB7) : Factor 1.18   -> round(1180)  = 0x049C -> 9C 04
        //   205 (0xCD) : Angle +28.00° -> round(2800)  = 0x0AF0 -> F0 0A (0.01°/LSB)
        //   240 (0xF0) : Bool true     -> 01
        //   241 (0xF1) : Count 4       -> 04
        byte[] goldenFields = Hex.Bytes("B6 A0 00  B7 9C 04  CD F0 0A  F0 01  F1 04");
        byte[] goldenAssembled = Hex.Bytes("05  B6 A0 00  B7 9C 04  CD F0 0A  F0 01  F1 04");
        var page = new byte[256];
        ushort sig = BoardTunePages.Signature(goldenFields, 0, goldenFields.Length);
        int pageLen = BoardTunePages.WritePage(goldenFields, goldenFields.Length, 0, sig, page);
        var state = new PresenceState
        {
            HandCardCount = 9,
            DominantRight = true,
            HasBoardTuning = true,
            BoardTuningBytes = page,
            BoardTuningLength = pageLen,
        };
        var wire = new byte[PresenceSerializer.MaxSize];
        int wireLen = PresenceSerializer.Write(in state, wire);
        t.True(PresenceSerializer.TryRead(wire, wireLen, out PresenceState decoded), "Record 28 packet with 5 new fan fields parses");
        t.True(decoded.HasBoardTuning, "decoded packet carries Record 28");
        var asm = new BoardTunePageAssembler();
        t.True(asm.Accept(decoded.BoardTuningBytes, 0, decoded.BoardTuningLength), "single-page tuning assembles immediately");
        byte[] assembled = asm.Assembled;
        int asmLen = asm.AssembledLength;
        t.Wire(goldenAssembled, assembled, asmLen, "assembled bytes match hand-derived golden vector for ids 182/183/205/240/241");
        Near(t, NetProtocol.BoardTuneFactor(assembled, 0, asmLen, NetProtocol.TuneFanRowGap, 0.12f), 0.16f, "decoded TuneFanRowGap == 0.16");
        Near(t, NetProtocol.BoardTuneFactor(assembled, 0, asmLen, NetProtocol.TuneFanRowSpread, 1.0f), 1.18f, "decoded TuneFanRowSpread == 1.18");
        Near(t, NetProtocol.BoardTuneAngle(assembled, 0, asmLen, NetProtocol.TuneFanPitchDegrees, 20f), 28f, "decoded TuneFanPitchDegrees == +28°");
        t.Equal(1, NetProtocol.BoardTuneCount(assembled, 0, asmLen, NetProtocol.TuneFanRowsEnabledOn, 1), "decoded TuneFanRowsEnabledOn == 1");
        t.Equal(4, NetProtocol.BoardTuneCount(assembled, 0, asmLen, NetProtocol.TuneFanCardsPerRow, 5), "decoded TuneFanCardsPerRow == 4");

        // Negative pitch golden vector: -18.00° -> round(-1800) = -1800 = 0xF8F8 (LE: F8 F8), prefixed by field count 01.
        byte[] negPitch = Hex.Bytes("01 CD F8 F8");
        Near(t, NetProtocol.BoardTuneAngle(negPitch, 0, negPitch.Length, NetProtocol.TuneFanPitchDegrees, 20f), -18f,
            "negative pitch -18.0° decodes exact from signed int16 0xF8F8");

        // Absent fields resolve to shipped defaults (20°, true, 5, 0.12, 1.0).
        Near(t, NetProtocol.BoardTuneAngle(Array.Empty<byte>(), 0, 0, NetProtocol.TuneFanPitchDegrees, 20f), 20f, "absent pitch defaults to 20°");
        t.Equal(1, NetProtocol.BoardTuneCount(Array.Empty<byte>(), 0, 0, NetProtocol.TuneFanRowsEnabledOn, 1), "absent rows defaults to true");
        t.Equal(5, NetProtocol.BoardTuneCount(Array.Empty<byte>(), 0, 0, NetProtocol.TuneFanCardsPerRow, 5), "absent cards-per-row defaults to 5");
        Near(t, NetProtocol.BoardTuneFactor(Array.Empty<byte>(), 0, 0, NetProtocol.TuneFanRowGap, 0.12f), 0.12f, "absent row-gap defaults to 0.12");
        Near(t, NetProtocol.BoardTuneFactor(Array.Empty<byte>(), 0, 0, NetProtocol.TuneFanRowSpread, 1.0f), 1.0f, "absent row-spread defaults to 1.0");

        t.Case("hand-fan pitch & AvatarMirror reflection recovery across pitch x biasYaw grid");
        Vector3 away = new Vector3(0.15f, -0.20f, 0.50f).normalized;
        foreach (float pitch in new[] { -45f, -18f, 0f, 12f, 20f, 28f, 45f })
        {
            foreach (float biasYaw in new[] { -20f, 0f, 20f })
            {
                foreach (float headRoll in new[] { 0f, -35f, 35f, 60f })
                {
                    Vector3 headUp = RotateAround(Vector3.up, Vector3.forward, headRoll * Mathf.Deg2Rad);
                    CardFanLayout.ReadingFrame(away, headUp, out Vector3 baseFwd, out Vector3 baseRight, out Vector3 baseUp);
                    Vector3 unpitchedFwd = RotateAround(baseFwd, headUp, biasYaw * Mathf.Deg2Rad);
                    Vector3 unpitchedRight = RotateAround(baseRight, headUp, biasYaw * Mathf.Deg2Rad);
                    Vector3 rootFwd = RotateAround(unpitchedFwd, unpitchedRight, -pitch * Mathf.Deg2Rad);
                    Vector3 rootUp = RotateAround(RotateAround(baseUp, headUp, biasYaw * Mathf.Deg2Rad),
                        unpitchedRight, -pitch * Mathf.Deg2Rad);

                    CardFanLayout.ReadingAngles(away, headUp, rootFwd, unpitchedRight,
                        out float recoveredBias, out float recoveredPitch);
                    Near(t, recoveredBias, biasYaw, $"AvatarMirror recovers bias={biasYaw} pitch={pitch} head roll={headRoll}", 0.05f);
                    Near(t, recoveredPitch, pitch, $"AvatarMirror recovers pitch={pitch} bias={biasYaw} head roll={headRoll}", 0.05f);

                    Vector3 mirrorNormal = Vector3.forward;
                    Vector3 reflectedAway = Reflect(away, mirrorNormal);
                    Vector3 reflectedHeadUp = Reflect(headUp, mirrorNormal);
                    CardFanLayout.ReadingFrame(reflectedAway, reflectedHeadUp, out Vector3 mirrorFwd,
                        out Vector3 mirrorRight, out Vector3 mirrorUp);
                    mirrorFwd = RotateAround(mirrorFwd, reflectedHeadUp, -biasYaw * Mathf.Deg2Rad);
                    mirrorRight = RotateAround(mirrorRight, reflectedHeadUp, -biasYaw * Mathf.Deg2Rad);
                    mirrorUp = RotateAround(mirrorUp, reflectedHeadUp, -biasYaw * Mathf.Deg2Rad);
                    mirrorFwd = RotateAround(mirrorFwd, mirrorRight, -pitch * Mathf.Deg2Rad);
                    mirrorUp = RotateAround(mirrorUp, mirrorRight, -pitch * Mathf.Deg2Rad);
                    Near(t, (mirrorFwd - Reflect(rootFwd, mirrorNormal)).sqrMagnitude, 0f,
                        $"mirror forward reflects the pitched fan at head roll={headRoll}", 1e-5f);
                    Near(t, (mirrorUp - Reflect(rootUp, mirrorNormal)).sqrMagnitude, 0f,
                        $"mirror up reflects the pitched fan at head roll={headRoll}", 1e-5f);
                }
            }
        }

        t.Case("hand-fan reading: head roll/tilt, upright baseline and parallel sight-line fallback");
        Vector3 levelAway = new Vector3(0.2f, -0.15f, 0.5f);
        CardFanLayout.ReadingFrame(levelAway, Vector3.up, out Vector3 levelFwd, out Vector3 levelRight, out Vector3 levelUp);
        Near(t, (levelFwd - levelAway.normalized).sqrMagnitude, 0f, "upright forward remains head-to-fan");
        Near(t, levelRight.y, 0f, "upright right remains horizontal");
        Near(t, levelUp.y, Mathf.Sqrt(1f - levelAway.y * levelAway.y / levelAway.sqrMagnitude),
            "upright frame retains world-up projection");
        foreach (float degrees in new[] { -60f, -35f, 0f, 35f, 60f })
        {
            Vector3 headUp = RotateAround(Vector3.up, Vector3.forward, degrees * Mathf.Deg2Rad);
            CardFanLayout.ReadingFrame(levelAway, headUp, out Vector3 forward, out Vector3 right, out Vector3 up);
            Near(t, (forward - levelFwd).sqrMagnitude, 0f, "head roll never changes fan-to-eye direction");
            Near(t, Vector3.Dot(right, forward), 0f, "head-rolled right is perpendicular to sight line");
            Near(t, Vector3.Dot(up, forward), 0f, "head-rolled up is perpendicular to sight line");
            Near(t, (up - Vector3.ProjectOnPlane(headUp, forward).normalized).sqrMagnitude, 0f,
                "head-rolled up is the head's own up projected to the reading plane");
            Near(t, Vector3.Dot(up, headUp), Vector3.ProjectOnPlane(headUp, forward).magnitude,
                "head-rolled up preserves the head's up component");
        }
        Vector3 tiltedHeadUp = RotateAround(Vector3.up, Vector3.right, 60f * Mathf.Deg2Rad);
        CardFanLayout.ReadingFrame(levelAway, tiltedHeadUp, out _, out _, out Vector3 tiltedUp);
        Near(t, (tiltedUp - Vector3.ProjectOnPlane(tiltedHeadUp, levelAway.normalized).normalized).sqrMagnitude, 0f,
            "world tilt follows the head's tilted up axis");
        CardFanLayout.ReadingFrame(Vector3.up, Vector3.up, out Vector3 overheadFwd, out Vector3 overheadRight, out Vector3 overheadUp);
        Near(t, overheadRight.sqrMagnitude, 1f, "parallel head and sight-line still produce unit right");
        Near(t, overheadUp.sqrMagnitude, 1f, "parallel head and sight-line still produce unit up");
        Near(t, Vector3.Dot(overheadFwd, overheadUp), 0f, "parallel fallback remains orthogonal");
        CardFanLayout.ReadingAngles(Vector3.zero, Vector3.up, Vector3.zero, Vector3.zero, out float zeroBias, out float zeroPitch);
        Near(t, zeroBias, 0f, "degenerate sight line yields zero bias");
        Near(t, zeroPitch, 0f, "degenerate sight line yields zero pitch");

        t.Case("hand-fan multiplayer: FanReflowMap.Remap carries per-card flight history across reorder & row overflow");
        // 7-card hand (4 in row 0, 3 in row 1) inserts a returned card at index 1 in row 0 -> 8 cards:
        //   i=0 <- 0 (row 0 -> 0), i=1 <- -1 (new), i=2 <- 1 (row 0 -> 0, shifted),
        //   i=3 <- 2 (row 0 -> 0, shifted), i=4 <- 3 (row 0 -> 1 CROSS-ROW!), i=5..7 <- 4..6 (row 1 -> 1, shifted).
        int[] oldOrder7 = { 0, 1, 2, 3, 4, 6, 7 };
        int[] newOrder8 = { 0, 5, 1, 2, 3, 4, 6, 7 };
        var reflow = new int[12];
        t.True(FanReflowMap.TryJoin(oldOrder7, 7, newOrder8, 8, NetProtocol.FanArcOrderMaxSeats, reflow),
            "TryJoin maps 7->8 insertion reorder cleanly");

        var flights = new CardRowFlight?[12];
        var flightsScratch = new CardRowFlight?[12];
        var rowsHist = new int[12];
        var rowsScratch = new int[12];
        var idxHist = new int[12];
        var idxScratch = new int[12];
        var posHist = new Vector3[12];
        var posScratch = new Vector3[12];
        for (int i = 0; i < 12; i++) { rowsHist[i] = -1; idxHist[i] = -1; }
        for (int i = 0; i < 7; i++)
        {
            flights[i] = new CardRowFlight();
            rowsHist[i] = i < 4 ? 0 : 1;
            idxHist[i] = i;
            posHist[i] = new Vector3(i * 0.05f, i < 4 ? 0f : 0.11f, 0f);
        }
        CardRowFlight? oldSlot3Flight = flights[3];

        FanReflowMap.Remap(flights, flightsScratch, 7, 8, reflow, null, unique: true);
        FanReflowMap.Remap(rowsHist, rowsScratch, 7, 8, reflow, -1);
        FanReflowMap.Remap(idxHist, idxScratch, 7, 8, reflow, -1);
        FanReflowMap.Remap(posHist, posScratch, 7, 8, reflow, default);

        t.Equal(-1, rowsHist[1], "newly inserted slot 1 resets prior row history");
        t.Equal(-1, idxHist[1], "newly inserted slot 1 resets prior index history");
        t.True(flights[1] == null, "newly inserted slot 1 gets fresh flight slot");
        t.Equal(0, rowsHist[2], "shifted row-0 neighbor at slot 2 keeps row 0");
        t.Equal(1, idxHist[2], "shifted row-0 neighbor at slot 2 keeps old index 1 != 2 (triggers within-row slide)");
        Near(t, posHist[2].x, 0.05f, "shifted row-0 neighbor starts slide from old slot 1 position");
        t.Equal(0, rowsHist[4], "overflow card at slot 4 keeps old row 0 != new row 1 (triggers cross-row arc flight)");
        t.Equal(3, idxHist[4], "overflow card at slot 4 keeps old index 3");
        Near(t, posHist[4].y, 0f, "overflow card at slot 4 lifts off from row 0 Y, not old slot 4 row 1 Y");
        t.True(ReferenceEquals(flights[4], oldSlot3Flight), "overflow card carries its own CardRowFlight instance");
        t.Equal(1, rowsHist[5], "shifted row-1 neighbor at slot 5 keeps row 1");
        t.Equal(4, idxHist[5], "shifted row-1 neighbor at slot 5 keeps old index 4 != 5 (triggers within-row slide)");
        t.True(flightsScratch.All(f => f == null), "unique remap leaves no lingering flight refs in scratch");

        // Same-count within-row reorder (move seat 1 -> seat 3 in row 0) preserves row 1 untouched & shifts row 0.
        int[] beforeSame = { 0, 1, 2, 3, 4, 5, 6, 7 };
        int[] afterSame = { 0, 2, 3, 1, 4, 5, 6, 7 };
        t.True(FanReflowMap.TryJoin(beforeSame, 8, afterSame, 8, NetProtocol.FanArcOrderMaxSeats, reflow),
            "TryJoin maps same-count within-row reorder");
        for (int i = 0; i < 8; i++) { rowsHist[i] = i < 4 ? 0 : 1; idxHist[i] = i; }
        FanReflowMap.Remap(rowsHist, rowsScratch, 8, 8, reflow, -1);
        FanReflowMap.Remap(idxHist, idxScratch, 8, 8, reflow, -1);
        t.Equal(0, idxHist[0], "unmoved card 0 keeps index 0 == 0");
        t.Equal(2, idxHist[1], "card shifted 2->1 carries old index 2 != 1");
        t.Equal(3, idxHist[2], "card shifted 3->2 carries old index 3 != 2");
        t.Equal(1, idxHist[3], "reordered card 1->3 carries old index 1 != 3");
        for (int i = 4; i < 8; i++)
            t.Equal(i, idxHist[i], $"untouched row-1 card {i} stays at index {i} (zero spurious flight)");
    }

    private static Vector3 RotateAround(Vector3 v, Vector3 axis, float radians)
    {
        float c = Mathf.Cos(radians);
        float s = Mathf.Sin(radians);
        return v * c + Vector3.Cross(axis, v) * s + axis * (Vector3.Dot(axis, v) * (1f - c));
    }

    private static Vector3 Reflect(Vector3 value, Vector3 normal)
        => value - normal * (2f * Vector3.Dot(value, normal));
}
