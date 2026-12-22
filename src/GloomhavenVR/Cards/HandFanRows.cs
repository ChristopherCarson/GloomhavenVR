using System;
using System.Collections.Generic;

namespace GloomhavenVR.Cards;

/// <summary>
/// Multi-row palm card fan seat solver, ported from FrosthavenVR and shared by both the local
/// <see cref="CardFan"/> (scenario + 3D map room) and the multiplayer mirror (<c>Net.RemoteHandFan</c>).
/// Preserves exact single-row behavior when <see cref="Options.CardsPerRow"/> is 0.
/// </summary>
internal sealed class HandFanRows
{
    internal readonly struct Options
    {
        internal readonly int CardsPerRow;
        internal readonly int FullCurve;
        internal readonly int BowStartsAt;
        internal readonly float RowGap;
        internal readonly float RowSpread;
        internal readonly float Arc;
        internal readonly float Step;
        internal readonly float Radius;
        internal readonly float Arch;
        internal readonly float Tilt;
        internal readonly float Bow;
        internal readonly float BowPower;
        internal readonly bool CurveByFill;

        internal Options(int cardsPerRow, float rowGap, float rowSpread,
            float arc, float step, float radius, float arch, float tilt, bool curveByFill, int fullCurve,
            float bow, float bowPower, int bowStartsAt)
        {
            CardsPerRow = cardsPerRow;
            RowGap = rowGap;
            RowSpread = rowSpread;
            Arc = arc;
            Step = step;
            Radius = radius;
            Arch = arch;
            Tilt = tilt;
            CurveByFill = curveByFill;
            FullCurve = fullCurve;
            Bow = bow;
            BowPower = bowPower;
            BowStartsAt = bowStartsAt;
        }
    }

    internal readonly struct Row
    {
        internal readonly int First;
        internal readonly int Count;
        internal readonly float Step;
        internal readonly float Radius;
        internal readonly float Fill;
        internal readonly float Y;

        internal Row(int first, int count, float step, float radius, float fill, float y)
        {
            First = first;
            Count = count;
            Step = step;
            Radius = radius;
            Fill = fill;
            Y = y;
        }

        internal int End => First + Count;
        internal Row AtHeight(float height) => new Row(First, Count, Step, Radius, Fill, height);
    }

    internal readonly struct Gap
    {
        internal readonly int Index;
        internal readonly int RowIndex;
        internal readonly CardFanLayout.FanSeat Cue;

        internal Gap(int index, int rowIndex, CardFanLayout.FanSeat cue)
        {
            Index = index;
            RowIndex = rowIndex;
            Cue = cue;
        }
    }

    private readonly List<Row> _rows = new();
    private readonly List<int> _seatRows = new();
    private readonly List<CardFanLayout.FanSeat> _seats = new();
    private readonly List<CardFanLayout.FanSeat> _workingRow = new();
    private readonly List<(CardFanLayout.Plane Plane, float Roll)> _rowPlanes = new();
    private Options _options;
    private float _width;
    private float _aspect;
    private float _spread;
    private float _emptyY;
    private int _count;
    private int _limit;
    private bool _canAddUpperRow;

    internal int Count => _seats.Count;
    internal int RowCount => _rows.Count;
    internal CardFanLayout.FanSeat this[int index] => _seats[index];

    internal int RowIndexFor(int index)
        => (uint)index < (uint)_seatRows.Count ? _seatRows[index] : (_limit > 0 ? index / _limit : 0);

    internal Row RowFor(int index) => _rows[RowIndexFor(index)];

    internal Row RowAt(int rowIndex) => _rows[rowIndex];

    internal bool SharesRow(int first, int second)
        => (uint)first < (uint)Count && (uint)second < (uint)Count && RowIndexFor(first) == RowIndexFor(second);

    internal float SettledOpenSeconds(float revealDuration, float stagger)
    {
        int baseCount = _rows.Count > 0 ? _rows[0].Count : 0;
        return Math.Max(0.01f, revealDuration) + (baseCount / 2) * Math.Max(0f, stagger);
    }

    private bool IsFullRow(Row row) => _options.CardsPerRow > 0 && row.Count >= _limit;

    private bool HasVacancyBelow(int rowIndex)
    {
        if (_options.CardsPerRow <= 0)
            return false;
        for (int i = 0; i < rowIndex && i < _rows.Count; i++)
            if (_rows[i].Count < _limit)
                return true;
        return false;
    }

    internal void Begin(int count, float width, float aspect, Options options, int heldSlot = -1)
    {
        _options = options;
        _count = count;
        _width = width;
        _aspect = aspect;
        _limit = options.CardsPerRow > 0 ? options.CardsPerRow : Math.Max(1, count);
        _spread = options.CardsPerRow > 0 ? options.RowSpread : 1f;
        _emptyY = 0f;
        _seats.Clear();
        _rows.Clear();
        _seatRows.Clear();

        if (options.CardsPerRow > 0 && heldSlot >= 0 && heldSlot <= count && count > 0)
        {
            // Keep resting cards in their pre-pickup rows while a fan card is held,
            // leaving a vacancy in the held card's own row so upper-row cards do not
            // fly across rows until the held card is actually dropped or leaves the fan.
            int totalLogical = count + 1;
            int heldRow = heldSlot / _limit;
            int seated = 0;
            for (int logicalFirst = 0, rowIdx = 0; logicalFirst < totalLogical; logicalFirst += _limit, rowIdx++)
            {
                int rowCount = Math.Min(_limit, totalLogical - logicalFirst);
                if (rowIdx == heldRow)
                    rowCount--;
                if (rowIdx > 0 && rowCount == 0)
                    continue;
                int actualRow = _rows.Count;
                _rows.Add(Geometry(seated, rowCount));
                for (int k = 0; k < rowCount; k++)
                    _seatRows.Add(actualRow);
                seated += rowCount;
            }
            if (_rows.Count == 0)
                _rows.Add(Geometry(0, 0));
        }
        else
        {
            for (int first = 0; first < count || first == 0; first += _limit)
            {
                int rowCount = Math.Min(_limit, count - first);
                int actualRow = _rows.Count;
                _rows.Add(Geometry(first, rowCount));
                for (int k = 0; k < rowCount; k++)
                    _seatRows.Add(actualRow);
            }
        }

        bool allFull = _rows.Count > 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Count < _limit)
            {
                allFull = false;
                break;
            }
        }
        _canAddUpperRow = options.CardsPerRow > 0 && count > 0 && allFull;
    }

    private Row Geometry(int first, int count)
    {
        float step = CardFanLayout.Step(count, _options.Arc, _options.Step);
        float radius = CardFanLayout.Radius(_options.Radius, _width, _aspect, step);
        return new Row(first, count, step, radius, CardFanLayout.Fill(count, _options.CurveByFill, _options.FullCurve), 0f);
    }

    private float Bow(float index, int count) => CardFanLayout.BowDepth(
        index, count, _options.Bow, _options.BowPower, _options.BowStartsAt, _options.FullCurve);

    internal void Add(float aspect, float? bowOverride = null)
    {
        int index = _seats.Count;
        int rowIndex = RowIndexFor(index);
        Row row = _rows[rowIndex];
        int position = index - row.First;
        float bow = bowOverride ?? Bow(position, row.Count);
        // Anchor each row's base depth to its logical row index rather than row.First
        // so lifting a card from a lower row does not shift an upper row's Z plane.
        var seat = CardFanLayout.HandSeat(
            position, row.Count, row.Step, row.Radius, _options.Arch * row.Fill,
            _options.Tilt * row.Fill, _width, aspect,
            bow - rowIndex * _limit * CardFanLayout.DepthSpacing(_width));
        _seats.Add(seat.Offset(seat.X * (_spread - 1f), 0f));
    }

    internal void FinishRows()
    {
        // Order depth strictly within each row so adding/removing a card in an upper
        // row (with SideDepthCurve active) never shifts the Z plane of lower rows.
        for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            Row row = _rows[rowIndex];
            if (row.Count <= 1)
                continue;
            CopyRow(row);
            CardFanLayout.OrderDepth(_workingRow);
            for (int i = 0; i < row.Count; i++)
                _seats[row.First + i] = _workingRow[i];
        }
        if (_rows.Count == 1 && !_canAddUpperRow)
            return;

        float top = 0f;
        float gap = _width * _aspect * _options.RowGap;
        for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            Row row = _rows[rowIndex];
            float bottom = float.PositiveInfinity;
            float highest = float.NegativeInfinity;
            for (int i = row.First; i < row.End; i++)
            {
                CardFanLayout.FanSeat seat = _seats[i];
                float reach = seat.Extent(90f);
                bottom = Math.Min(bottom, seat.Y - reach);
                highest = Math.Max(highest, seat.Y + reach);
            }
            if (row.Count == 0)
                continue;
            float lift = rowIndex == 0 ? 0f : top + gap - bottom;
            _rows[rowIndex] = row.AtHeight(lift);
            top = highest + lift;
            if (lift == 0f)
                continue;
            for (int i = row.First; i < row.End; i++)
                _seats[i] = _seats[i].Offset(0f, lift);
        }
        _emptyY = top + gap + _width * _aspect * 0.5f;
    }

    internal bool TryInsertion(float x, float y, float z, float aspect, int preferredRow, out Gap result)
    {
        result = default;
        int winner = -1;
        float score = float.PositiveInfinity;
        float reach = 1.25f * _width * Math.Max(1f, aspect);
        float margin = 0.12f * _width;
        for (int i = 0; i < _rows.Count + (_canAddUpperRow ? 1 : 0); i++)
        {
            Row row = At(i);
            float distance = row.Count == 0
                ? DistanceSquared(0f, row.Y, -row.First * CardFanLayout.DepthSpacing(_width))
                : float.PositiveInfinity;
            for (int index = row.First; index < row.End; index++)
            {
                CardFanLayout.FanSeat card = _seats[index];
                distance = Math.Min(distance, DistanceSquared(card.X, card.Y, card.Z));
            }
            if (CardFanLayout.InsertionGapInReach(row.Count, row.First, distance, distance, reach) < 0)
                continue;
            float rank = (float)Math.Sqrt(distance) - (i == preferredRow ? margin : 0f);
            if (rank >= score)
                continue;
            winner = i;
            score = rank;
        }
        if (winner < 0)
            return false;

        Row target = At(winner);
        int gap = target.First;
        while (gap < target.End && _seats[gap].X < x)
            gap++;
        // A full multi-row hand row cannot accept drops at its outer left/right
        // edges (that would imply exceeding CardsPerRow). Only interior gaps
        // between cards are valid, overflowing the trailing card into the next row.
        if (IsFullRow(target) && (gap <= target.First || gap >= target.End))
            return false;
        // Do not offer the leading outer edge of an upper row while a lower row
        // has a vacancy: dropping before the first card of an upper row would land
        // at the trailing slot of the lower row after rebalancing, not in the upper row.
        if (winner > 0 && gap == target.First && HasVacancyBelow(winner))
            return false;

        result = BuildGapCue(winner, target, gap, aspect);
        return true;

        float DistanceSquared(float a, float b, float c)
            => (a - x) * (a - x) + (b - y) * (b - y) + (c - z) * (c - z);
    }

    /// <summary>
    /// Resolve a bare insertion gap index (<c>0..Count</c>, e.g. synced via extension record 71)
    /// into its owning row and exact cue pose so remote mirrors match the owner's multi-row outline.
    /// </summary>
    internal bool TryResolveGap(int gapIndex, float aspect, out Gap result)
    {
        result = default;
        if (gapIndex < 0 || gapIndex > _count || _rows.Count == 0)
            return false;

        int winner = -1;
        if (_count == 0)
        {
            winner = 0;
        }
        else if (gapIndex == _count && _canAddUpperRow)
        {
            winner = _rows.Count;
        }
        else
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                Row row = _rows[i];
                if (gapIndex < row.First || gapIndex > row.End)
                    continue;
                if (gapIndex == row.End && i + 1 < _rows.Count && IsFullRow(row))
                    continue;
                winner = i;
                break;
            }
            if (winner < 0)
                winner = _rows.Count - 1;
        }

        Row target = At(winner);
        result = BuildGapCue(winner, target, gapIndex, aspect);
        return true;
    }

    private Gap BuildGapCue(int winner, Row target, int gap, float aspect)
    {
        int column = gap - target.First;
        float angle = CardFanLayout.InsertionAngle(column, target.Count, target.Step, _options.Step);
        float radians = angle * (float)(Math.PI / 180.0);
        float cueX = (float)Math.Sin(radians) * target.Radius * _spread;
        if (target.Count > 0 && gap == target.First)
            cueX = Math.Min(cueX, _seats[gap].X - _width * 0.2f);
        if (target.Count > 0 && gap == target.End)
            cueX = Math.Max(cueX, _seats[gap - 1].X + _width * 0.2f);
        float cueY = target.Y + ((float)Math.Cos(radians) - 1f) * target.Radius * _options.Arch * target.Fill;
        float cueZ = Bow(column - 0.5f, target.Count) - (winner * _limit + column) * CardFanLayout.DepthSpacing(_width) - 0.006f;
        float width = _width * CardFanLayout.InsertionGlowScale;
        return new Gap(gap, winner, new CardFanLayout.FanSeat(cueX, cueY, cueZ, width, width * aspect, -angle * _options.Tilt * target.Fill));
    }

    private Row At(int index) => index < _rows.Count ? _rows[index] : Geometry(_count, 0).AtHeight(_emptyY);

    internal void OpenGap(Gap gap, float eyeZ, float falloff)
    {
        Row row = At(gap.RowIndex);
        if (row.Count == 0)
            return;
        CopyRow(row);
        CardFanLayout.SpreadInsertion(_workingRow, gap.Index - row.First, gap.Cue, eyeZ, falloff);
        for (int i = row.First; i < row.End; i++)
            _seats[i] = _workingRow[i - row.First];
    }

    internal void PlacePlanes(List<(CardFanLayout.Plane Plane, float Roll)> planes, float eyeZ, float facing,
        bool closing, float collapse, float elapsed, float revealDuration, float stagger, Gap? gap, float eyeY = 0f)
    {
        planes.Clear();
        if (_rows.Count == 0)
            return;
        Row baseRow = _rows[0];
        var collapsed = CardFanLayout.HandSeat(
            baseRow.Count / 2, baseRow.Count, baseRow.Step, baseRow.Radius,
            _options.Arch * baseRow.Fill, _options.Tilt * baseRow.Fill, _width, _aspect, 0f);
        collapsed = collapsed.Offset(collapsed.X * (_spread - 1f), 0f);
        float wantedFacing = facing;

        // Compute overlap-avoidance facing per row so lifting, inserting or returning
        // a card in an upper row NEVER alters the toe-in facing of lower rows.
        for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            Row row = _rows[rowIndex];
            if (row.Count == 0)
                continue;
            float rowFacing = wantedFacing;
            _rowPlanes.Clear();
            for (int i = row.First; i < row.End; i++)
            {
                float progress = closing
                    ? 1f - collapse
                    : CardFanLayout.OpenProgress(elapsed, i - row.First, row.Count, revealDuration, stagger);
                CardFanLayout.FanSeat seat = CardFanLayout.RevealSeat(_seats[i], collapsed, progress);
                _seats[i] = seat;
                var plane = new CardFanLayout.Plane(seat.X, seat.Y, seat.Z, seat.Width, seat.Height, eyeZ, eyeY);
                rowFacing = CardFanLayout.LimitFacing(_rowPlanes, plane, rowFacing);
                _rowPlanes.Add((plane, seat.Roll));
            }
            if (gap is Gap insertion && insertion.RowIndex == rowIndex)
            {
                CopyRow(row);
                rowFacing = CardFanLayout.LimitInsertionFacing(_workingRow, insertion.Index - row.First, insertion.Cue, eyeZ, rowFacing);
            }
            for (int i = 0; i < _rowPlanes.Count; i++)
                planes.Add((_rowPlanes[i].Plane.Facing(rowFacing), _rowPlanes[i].Roll));
        }

        if (!closing && _rows.Count > 1 && wantedFacing > 0f)
        {
            float settledSeconds = SettledOpenSeconds(revealDuration, stagger);
            ApplyReadingPitch(
                planes, eyeZ, eyeY,
                wantedFacing * CardFanLayout.SmoothStep((elapsed - settledSeconds) / 0.12f),
                skipFromRow: gap is Gap g ? g.RowIndex : int.MaxValue);
        }
    }

    // The fan root faces the eye from the palm. At close range the top row
    // turns about its own centre rather than swinging away around the palm.
    private void ApplyReadingPitch(List<(CardFanLayout.Plane Plane, float Roll)> planes, float eyeZ, float eyeY,
        float wantedFacing, int skipFromRow = int.MaxValue)
    {
        if (wantedFacing <= 0f)
            return;
        float below = float.NegativeInfinity;
        for (int rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            Row row = _rows[rowIndex];
            if (row.Count == 0)
                continue;
            float pivotZ = (_seats[row.First].Z + _seats[row.End - 1].Z) * 0.5f;
            float depth = pivotZ - eyeZ;
            float dy = row.Y - eyeY;
            float weight = rowIndex > 0 && rowIndex < skipFromRow && depth > 0f
                ? CardFanLayout.NearReadingWeight(dy, depth) : 0f;
            var middle = planes[row.First + row.Count / 2].Plane;
            float angle = weight > 0f
                ? (float)Math.Max(0.0, Math.Atan2(dy, depth) - Math.Atan(middle.SlopeY)) * weight * wantedFacing
                : 0f;
            var level = new CardFanLayout.RowPitch(0f);
            Measure(level, out float bottom, out float top);

            // The complete row rotates rigidly, preserving its depth order.
            // Only a collision with the row below may reduce its reading pitch.
            if (angle > 0f)
            {
                float lowest = Math.Min(bottom, below);
                var turn = new CardFanLayout.RowPitch(angle);
                Measure(turn, out float turnedBottom, out float turnedTop);
                if (turnedBottom < lowest)
                {
                    float clear = 0f;
                    float blocked = angle;
                    for (int i = 0; i < 6; i++)
                    {
                        float trial = (clear + blocked) * 0.5f;
                        Measure(new CardFanLayout.RowPitch(trial), out float edge, out _);
                        if (edge >= lowest) clear = trial;
                        else blocked = trial;
                    }
                    turn = new CardFanLayout.RowPitch(clear);
                    Measure(turn, out _, out turnedTop);
                }
                for (int i = row.First; i < row.End; i++)
                    planes[i] = (planes[i].Plane.TiltRow(row.Y, pivotZ, turn), planes[i].Roll);
                top = turnedTop;
            }
            below = Math.Max(below, top);

            void Measure(CardFanLayout.RowPitch turn, out float minimum, out float maximum)
            {
                minimum = float.PositiveInfinity;
                maximum = float.NegativeInfinity;
                for (int i = row.First; i < row.End; i++)
                {
                    var plane = planes[i].Plane;
                    float centre = plane.TiltedHeight(row.Y, pivotZ, turn);
                    float edge = plane.VerticalExtent(_seats[i], turn);
                    minimum = Math.Min(minimum, centre - edge);
                    maximum = Math.Max(maximum, centre + edge);
                }
            }
        }
    }

    internal float StripRadius(Row row) => row.Radius * _spread;

    private void CopyRow(Row row)
    {
        _workingRow.Clear();
        for (int i = row.First; i < row.End; i++)
            _workingRow.Add(_seats[i]);
    }
}
