using System;
using System.Collections.Generic;
using UnityEngine;

namespace GloomhavenVR.Cards;

/// <summary>
/// Pure scalar layout math for the palm card fan (single-row and multi-row), ported from
/// FrosthavenVR so local (<see cref="CardFan"/>), remote (<c>Net.RemoteHandFan</c>) and unit
/// harnesses share one geometry implementation with zero Unity scene coupling.
/// </summary>
internal static class CardFanLayout
{
    internal const float DepthStep = 0.004f;
    internal const float DepthClearance = 0.002f;
    internal const float ReferenceAspect = 88f / 63.5f;
    internal const float InsertionGlowScale = 1.07f;
    private const float HalfEyeSeparation = 0.035f;

    /// <summary>
    /// The fan's reading frame. Its forward is away from the eye; its up follows the head,
    /// not the world or the palm. The world-up fallback only applies when the head-up axis
    /// is parallel to the sight line (directly overhead); a second fallback handles a
    /// world-upright head looking straight up. Keep this vector math shared with the mirror
    /// and standalone tests: Quaternion.LookRotation itself is a Unity native ECall.
    /// </summary>
    internal static void ReadingFrame(Vector3 away, Vector3 headUp, out Vector3 forward,
        out Vector3 right, out Vector3 up)
    {
        forward = away.normalized;
        headUp = headUp.sqrMagnitude > 1e-8f ? headUp.normalized : Vector3.up;
        right = Vector3.Cross(headUp, forward);
        if (right.sqrMagnitude <= 1e-6f)
            right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude <= 1e-6f)
            right = Vector3.Cross(Vector3.forward, forward);
        right.Normalize();
        up = Vector3.Cross(forward, right);
    }

    internal static Vector3 ReadingUp(Vector3 headUp)
        => headUp.sqrMagnitude > 1e-8f ? headUp.normalized : Vector3.up;

    /// <summary>Recover the fan's optional gaze yaw and signed reading pitch from its live
    /// basis. The mirror applies the opposite yaw and the same pitch to its reflected head.</summary>
    internal static void ReadingAngles(Vector3 away, Vector3 headUp, Vector3 fanForward, Vector3 fanRight,
        out float biasYaw, out float pitch)
    {
        biasYaw = 0f;
        pitch = 0f;
        if (away.sqrMagnitude <= 1e-6f)
            return;
        ReadingFrame(away, headUp, out Vector3 forward, out Vector3 right, out _);
        headUp = ReadingUp(headUp);
        if (Mathf.Abs(Vector3.Dot(forward, headUp)) > 0.9995f)
            return;
        Vector3 baseRightH = Vector3.ProjectOnPlane(right, headUp);
        Vector3 rootRightH = Vector3.ProjectOnPlane(fanRight, headUp);
        if (baseRightH.sqrMagnitude <= 1e-6f || rootRightH.sqrMagnitude <= 1e-6f)
            return;
        biasYaw = Vector3.SignedAngle(baseRightH, rootRightH, headUp);
        Vector3 unpitchedFwd = Rotate(forward, headUp, biasYaw * Mathf.Deg2Rad);
        Vector3 unpitchedRight = Rotate(right, headUp, biasYaw * Mathf.Deg2Rad);
        pitch = -Vector3.SignedAngle(unpitchedFwd, fanForward, unpitchedRight);
    }

    private static Vector3 Rotate(Vector3 value, Vector3 axis, float radians)
    {
        float c = Mathf.Cos(radians);
        float s = Mathf.Sin(radians);
        return value * c + Vector3.Cross(axis, value) * s + axis * (Vector3.Dot(axis, value) * (1f - c));
    }

    private static float Clearance(float width) => Math.Max(DepthClearance, width * (0.00155f / 0.0635f));

    internal static float DepthSpacing(float width) => Math.Max(DepthStep, Clearance(width) * 1.75f);

    internal static float NearReadingWeight(float height, float depth)
        => SmoothStep((0.36f - (float)Math.Sqrt(height * height + depth * depth)) / 0.18f);

    internal static float SmoothStep(float amount)
    {
        float t = Math.Max(0f, Math.Min(1f, amount));
        return t * t * (3f - 2f * t);
    }

    internal readonly struct RowPitch
    {
        internal readonly float Degrees;
        internal readonly float Sin;
        internal readonly float Cos;

        internal RowPitch(float angle)
        {
            Degrees = -angle * (float)(180.0 / Math.PI);
            Sin = (float)Math.Sin(angle);
            Cos = (float)Math.Cos(angle);
        }
    }

    internal static float Radius(float radius, float width, float aspect, float step)
    {
        float safeRadius = Math.Max(0.02f, radius);
        float scale = Math.Max(1f, Math.Min(2f, aspect / ReferenceAspect));
        float chord = 2f * (float)Math.Sin(Math.Max(0f, step) * Math.PI / 360.0);
        float overlapLimit = chord > 0.00001f ? Math.Max(safeRadius, width * 0.95f / chord) : safeRadius * scale;
        return Math.Min(safeRadius * scale, overlapLimit);
    }

    internal static float Step(int count, float arc, float cap)
        => count > 1
            ? Math.Min(Math.Max(1f, Math.Min(60f, cap)), Math.Max(5f, Math.Min(180f, arc)) / (count - 1))
            : 0f;

    internal static float Fill(int count, bool byFill, int maximum)
        => byFill ? Math.Min(1f, Math.Max(0f, (float)count / Math.Max(1, maximum))) : 1f;

    internal static float Angle(int index, int count, float step)
        => (index - (count - 1) * 0.5f) * step;

    internal static FanSeat HandSeat(int index, int count, float step, float radius, float curvature, float tilt,
        float width, float aspect, float bow)
    {
        float angle = Angle(index, count, step);
        float radians = angle * (float)(Math.PI / 180.0);
        return new FanSeat(
            (float)Math.Sin(radians) * radius,
            ((float)Math.Cos(radians) - 1f) * radius * curvature,
            bow - index * DepthSpacing(width),
            width,
            width * aspect,
            -angle * tilt);
    }

    internal static FanSeat RevealSeat(FanSeat seat, FanSeat collapsed, float reveal)
        => new FanSeat(
            collapsed.X + (seat.X - collapsed.X) * reveal,
            collapsed.Y + (seat.Y - collapsed.Y) * reveal,
            seat.Z,
            seat.Width,
            seat.Height,
            collapsed.Roll + (seat.Roll - collapsed.Roll) * reveal);

    internal static void OrderDepth(List<FanSeat> seats)
    {
        // Preserve the nearest face. A curved fan can otherwise overtake the
        // resting depth order, even after adjacent faces stop toeing in.
        for (int i = seats.Count - 2; i >= 0; i--)
        {
            FanSeat farther = seats[i];
            FanSeat nearer = seats[i + 1];
            float depth = nearer.Z + DepthSpacing(Math.Max(farther.Width, nearer.Width));
            if (farther.Z < depth)
                seats[i] = new FanSeat(farther.X, farther.Y, depth, farther.Width, farther.Height, farther.Roll);
        }
    }

    internal static float LimitFacing(List<(Plane Plane, float Roll)> seats, Plane plane, float facing)
    {
        if (facing > 0f)
        {
            for (int i = 0; i < seats.Count; i++)
                facing = seats[i].Plane.LimitFacing(plane, facing);
        }
        return facing;
    }

    internal static float BowDepth(float index, int count, float curve, float power, int minimum, int maximum)
    {
        int low = Math.Max(1, Math.Min(64, minimum));
        if (count <= low || curve == 0f)
            return 0f;
        float half = (count - 1) * 0.5f;
        if (half <= 0f)
            return 0f;
        float fraction = Math.Min(1f, Math.Abs(index - half) / half);
        float fill = Math.Min(1f, (float)(count - low) / (Math.Max(low + 1, maximum) - low));
        return curve * (float)Math.Pow(fraction, Math.Max(0.5f, Math.Min(4f, power))) * fill;
    }

    internal static float OpenProgress(float elapsed, int index, int count, float duration, float stagger)
    {
        float delay = Math.Abs(index - count / 2) * Math.Max(0f, stagger);
        float p = Math.Min(1f, Math.Max(0f, (elapsed - delay) / Math.Max(0.01f, duration)));
        float inv = 1f - p;
        return 1f - inv * inv * inv;
    }

    internal static float CloseProgress(float elapsed, float duration)
    {
        float t = Math.Min(1f, Math.Max(0f, elapsed / Math.Max(0.01f, duration)));
        return t * t;
    }

    internal static float SettleFactor(float seconds)
        => 1f - (float)Math.Exp(-14.0 * Math.Max(0f, Math.Min(0.05f, seconds)));

    internal static float InsertionAngle(int gap, int count, float step, float singleStep)
        => count <= 1 ? (count == 1 ? (gap - 0.5f) * singleStep : 0f) : Angle(gap, count, step) - step * 0.5f;

    internal static int InsertionGapInReach(int count, int gap, float nearestSquared, float centerSquared, float reach)
        => count == 0 ? (centerSquared <= reach * reach ? 0 : -1) : (nearestSquared <= reach * reach ? gap : -1);

    internal static float InsertionOffset(int index, int gap, float cardWidth, float falloff)
    {
        int distance = index < gap ? gap - index : index - gap + 1;
        float x = (distance - 1) / Math.Max(0.0001f, falloff);
        return (index < gap ? -1f : 1f) * cardWidth * 0.45f * (float)Math.Exp(-x * x);
    }

    internal readonly struct FanSeat
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Z;
        internal readonly float Width;
        internal readonly float Height;
        internal readonly float Roll;

        internal FanSeat(float x, float y, float z, float width, float height, float roll)
        {
            X = x;
            Y = y;
            Z = z;
            Width = width;
            Height = height;
            Roll = roll;
        }

        internal float Depth(float eyeZ) => Math.Max(0.01f, Z - eyeZ);

        internal FanSeat Offset(float dx, float dy) => new FanSeat(X + dx, Y + dy, Z, Width, Height, Roll);

        internal float Extent(float axis)
        {
            float angle = (Roll - axis) * (float)(Math.PI / 180.0);
            return (Width * Math.Abs((float)Math.Cos(angle)) + Height * Math.Abs((float)Math.Sin(angle))) * 0.5f;
        }
    }

    internal static void SpreadInsertion(List<FanSeat> seats, int gap, FanSeat cue, float eyeZ, float falloff)
    {
        float axis = InsertionAxis(cue.Roll);
        float radians = axis * (float)(Math.PI / 180.0);
        float axisX = (float)Math.Cos(radians);
        float axisY = (float)Math.Sin(radians);
        float cueCenter = cue.X * axisX + cue.Y * axisY;
        float cueExtent = cue.Extent(axis);
        float cueDepth = cue.Depth(eyeZ);
        SpreadSide(gap - 1, -1, -1);
        SpreadSide(gap, seats.Count, 1);

        void SpreadSide(int first, int end, int side)
        {
            FanSeat inner = default;
            float innerShift = 0f;
            for (int index = first; index != end; index += side)
            {
                FanSeat home = seats[index];
                float depth = home.Depth(eyeZ);
                float roll = home.Roll * (float)(Math.PI / 180.0);
                float slide = InsertionOffset(index, gap, home.Width, falloff);
                float dx = slide * (float)Math.Cos(roll);
                float dy = slide * (float)Math.Sin(roll);
                float seatCenter = (home.X + dx) * axisX + (home.Y + dy) * axisY;
                float seatExtent = home.Extent(axis) + home.Width * 0.04f;
                float clearance = seatExtent + cueExtent - side * (seatCenter - cueCenter);
                float depthRatio = depth / cueDepth;
                float stereoMargin = HalfEyeSeparation * axisX * Math.Abs(depthRatio - 1f);
                float apparentClearance = seatExtent + (cueExtent + side * cueCenter) * depthRatio - side * seatCenter + stereoMargin;
                float shift = Math.Max(0f, side * dx + Math.Max(0f, Math.Max(clearance, apparentClearance)) / axisX);
                if (index != first)
                {
                    float innerDepth = inner.Depth(eyeZ);
                    float pitch = side * (home.X / depth - inner.X / innerDepth);
                    float strip = pitch - Math.Abs(home.Extent(0f) / depth - inner.Extent(0f) / innerDepth);
                    float readable = 0.6f * Math.Min(home.Width / depth, inner.Width / innerDepth);
                    float spare = Math.Max(0f, Math.Min(0.12f * strip, strip - readable));
                    shift = Math.Max(shift, (innerShift - spare) * depth);
                }
                seats[index] = home.Offset(side * shift, dy);
                inner = home;
                innerShift = shift / depth;
            }
        }
    }

    private static float InsertionAxis(float roll) => Math.Abs(roll) <= 60f ? roll : 0f;

    internal static float LimitInsertionFacing(List<FanSeat> seats, int gap, FanSeat cue, float eyeZ, float facing)
    {
        if (facing <= 0f)
            return facing;
        float axis = InsertionAxis(cue.Roll);
        float radians = axis * (float)(Math.PI / 180.0);
        float axisX = (float)Math.Cos(radians);
        float axisY = (float)Math.Sin(radians);
        float cueCenter = cue.X * axisX + cue.Y * axisY;
        float cueExtent = cue.Extent(axis);
        float cueDepth = cue.Depth(eyeZ);
        if (Exposed(facing))
            return facing;
        float clear = 0f;
        float covered = facing;
        for (int step = 0; step < 5; step++)
        {
            float trial = (clear + covered) * 0.5f;
            if (Exposed(trial)) clear = trial;
            else covered = trial;
        }
        return clear;

        bool Exposed(float amount)
        {
            for (int i = 0; i < seats.Count; i++)
            {
                FanSeat seat = seats[i];
                float depth = seat.Depth(eyeZ);
                float diskX = seat.X / depth * amount;
                float diskY = seat.Y / depth * amount;
                float cosToe = 1f / (float)Math.Sqrt(1f + diskX * diskX + diskY * diskY);
                float turnX = -diskY * cosToe;
                float turnY = diskX * cosToe;
                float angle = seat.Roll * (float)(Math.PI / 180.0);
                float cosRoll = (float)Math.Cos(angle);
                float sinRoll = (float)Math.Sin(angle);
                float center = seat.X * axisX + seat.Y * axisY;
                float turnAlong = (axisX * turnX + axisY * turnY) / (1f + cosToe);
                int side = i < gap ? -1 : 1;
                float cueEdge = cueCenter + side * cueExtent;
                for (int dx = -1; dx <= 1; dx += 2)
                {
                    for (int dy = -1; dy <= 1; dy += 2)
                    {
                        float x = dx * seat.Width * 0.5f;
                        float y = dy * seat.Height * 0.5f;
                        float vx = x * cosRoll - y * sinRoll;
                        float vy = x * sinRoll + y * cosRoll;
                        float cornerDepthRatio = Math.Max(0.01f, depth + turnX * vy - turnY * vx) / cueDepth;
                        float edge = center + (axisX * vx + axisY * vy) * cosToe + (turnX * vx + turnY * vy) * turnAlong;
                        float parallax = HalfEyeSeparation * axisX * Math.Abs(cornerDepthRatio - 1f);
                        if (side * (edge - cueEdge * cornerDepthRatio) < parallax)
                            return false;
                    }
                }
            }
            return true;
        }
    }

    internal readonly struct Plane
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Z;
        internal readonly float SlopeX;
        internal readonly float SlopeY;
        internal readonly float ReadingPitch;
        private readonly float _radius;
        private readonly float _clearance;

        internal Plane(float x, float y, float z, float width, float height, float eyeZ, float eyeY = 0f)
        {
            X = x;
            Y = y;
            Z = z;
            float depth = Math.Max(0.01f, z - eyeZ);
            SlopeX = x / depth;
            SlopeY = (y - eyeY) / depth;
            ReadingPitch = 0f;
            float clearance = Clearance(width);
            _radius = 0.5f * (float)Math.Sqrt(width * width + height * height) + clearance;
            _clearance = clearance * 1.5f;
        }

        private Plane(Plane plane, float y, float z, float facing, float readingPitch)
        {
            X = plane.X;
            Y = y;
            Z = z;
            SlopeX = plane.SlopeX * facing;
            SlopeY = plane.SlopeY * facing;
            ReadingPitch = readingPitch;
            _radius = plane._radius;
            _clearance = plane._clearance;
        }

        internal Plane Facing(float amount) => new Plane(this, Y, Z, amount, 0f);

        internal Plane TiltRow(float pivotY, float pivotZ, RowPitch turn)
            => new Plane(
                this,
                TiltedHeight(pivotY, pivotZ, turn),
                pivotZ + (Z - pivotZ) * turn.Cos - (Y - pivotY) * turn.Sin,
                1f,
                turn.Degrees);

        internal float TiltedHeight(float pivotY, float pivotZ, RowPitch turn)
            => pivotY + (Y - pivotY) * turn.Cos + (Z - pivotZ) * turn.Sin;

        internal float VerticalExtent(FanSeat seat, RowPitch turn)
        {
            float normalZ = 1f / (float)Math.Sqrt(1f + SlopeX * SlopeX + SlopeY * SlopeY);
            float normalX = SlopeX * normalZ;
            float normalY = SlopeY * normalZ;
            float right = -normalX * (turn.Cos * normalY / (1f + normalZ) + turn.Sin);
            float up = turn.Cos * (1f - normalY * normalY / (1f + normalZ)) - turn.Sin * normalY;
            float roll = seat.Roll * (float)(Math.PI / 180.0);
            float sin = (float)Math.Sin(roll);
            float cos = (float)Math.Cos(roll);
            return 0.5f * (Math.Abs(right * cos + up * sin) * seat.Width
                + Math.Abs(up * cos - right * sin) * seat.Height + Clearance(seat.Width));
        }

        internal float LimitFacing(Plane nearer, float fraction)
        {
            float left = Math.Max(X - _radius, nearer.X - nearer._radius);
            float bottom = Math.Max(Y - _radius, nearer.Y - nearer._radius);
            float right = Math.Min(X + _radius, nearer.X + nearer._radius);
            float top = Math.Min(Y + _radius, nearer.Y + nearer._radius);
            if (left >= right || bottom >= top)
                return fraction;
            float closingX = SlopeX - nearer.SlopeX;
            float closingY = SlopeY - nearer.SlopeY;
            float closing = SlopeX * ((closingX >= 0f ? right : left) - X)
                + SlopeY * ((closingY >= 0f ? top : bottom) - Y)
                - nearer.SlopeX * ((closingX >= 0f ? right : left) - nearer.X)
                - nearer.SlopeY * ((closingY >= 0f ? top : bottom) - nearer.Y);
            return closing > 0f
                ? Math.Min(fraction, Math.Max(0f, Z - nearer.Z - Math.Max(_clearance, nearer._clearance)) / closing)
                : fraction;
        }
    }
}
