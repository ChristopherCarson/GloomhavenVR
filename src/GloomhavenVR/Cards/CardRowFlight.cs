using System;

namespace GloomhavenVR.Cards;

/// <summary>
/// Local-space flight clock and arc trajectory for cards switching fan rows (or sliding between
/// seats during a multi-row reorder), ported from FrosthavenVR. Coordinates live in the fan root
/// frame so flights ride seamlessly with the player's hand.
/// </summary>
internal sealed class CardRowFlight
{
    internal const float CrossRowDuration = 0.34f;
    internal const float SameRowDuration = 0.20f;
    internal const float CrossRowArcDepth = 0.036f;

    private float _elapsed;
    private float _duration;
    private float _arcDepth;
    private float _startX;
    private float _startY;
    private float _startZ;
    private float _rotX;
    private float _rotY;
    private float _rotZ;
    private float _rotW = 1f;

    internal bool Active { get; private set; }
    internal bool CrossRow => Active && _arcDepth > 0f;
    internal float Progress => Active && _duration > 0f ? Math.Min(1f, Math.Max(0f, _elapsed / _duration)) : 1f;
    internal float StartX => _startX;
    internal float StartY => _startY;
    internal float StartZ => _startZ;
    internal float RotX => _rotX;
    internal float RotY => _rotY;
    internal float RotZ => _rotZ;
    internal float RotW => _rotW;

    internal void Begin(float startX, float startY, float startZ,
        float rotX, float rotY, float rotZ, float rotW, bool crossRow)
    {
        _startX = startX;
        _startY = startY;
        _startZ = startZ;
        _rotX = rotX;
        _rotY = rotY;
        _rotZ = rotZ;
        _rotW = rotW;
        _elapsed = 0f;
        _duration = crossRow ? CrossRowDuration : SameRowDuration;
        _arcDepth = crossRow ? CrossRowArcDepth : 0f;
        Active = true;
    }

    internal void Clear()
    {
        Active = false;
        _elapsed = 0f;
        _arcDepth = 0f;
    }

    internal float Tick(float dt, out float arcZOffset)
    {
        if (!Active)
        {
            arcZOffset = 0f;
            return 1f;
        }
        _elapsed += Math.Max(0f, Math.Min(0.05f, dt));
        float p = _duration > 0f ? Math.Min(1f, _elapsed / _duration) : 1f;
        float s = CardFanLayout.SmoothStep(p);
        // Negative Z in fan-root space is toward the eye, so a cross-row card
        // arcs cleanly in front of resting neighbours without Z-clipping.
        arcZOffset = _arcDepth > 0f ? -_arcDepth * (float)Math.Sin(Math.PI * s) : 0f;
        if (p >= 1f)
        {
            Active = false;
            _arcDepth = 0f;
            arcZOffset = 0f;
            return 1f;
        }
        return s;
    }
}
