using System;
using GloomhavenVR.Rig;
using UnityEngine;
using UnityEngine.UI;

namespace GloomhavenVR.WorldUI.Surfaces;

/// <summary>
/// Seats the game's animated phase paper in world space once per visible line.
///
/// <para>UPRIGHT FOR THE PLAYER UNDER A WORLD TILT (2026-12). REPORT (contributor, tilted headset
/// round, verbatim): "There are a few smaller temporary windows. They do not have a grab bar.
/// They announce things like 'Brute's Turn' or 'Round 1'. They are not oriented correctly when
/// the world is tiled [sic — tilted]."</para>
///
/// <para>CAUSE. The paper faced the head yaw-only about WORLD up, and its small lift above the
/// gaze was along world up too. With the rig tilted by T, world up is T⁻¹ away from the player's
/// own up, so the paper leaned by the whole tilt in his room — the same defect the floated
/// windows (<see cref="WindowTilt"/>) and the hover/held panels (<see cref="PrivateViewTilt"/>)
/// had. Both axes are now the player's up, <c>T · up</c>.</para>
///
/// <para>IT ALSO FOLLOWS THE SWING WHILE IT IS UP. The paper is placed ONCE per line and stays
/// for seconds; a stick turn co-rotates the swing, a tilt click changes its size and a recenter
/// re-aims it. A paper left alone would tip over mid-announcement, so the placed facing is
/// carried into the current swing each tick (<see cref="PrivateViewTilt.Carry"/>). Rotation only,
/// about the host origin: the paper keeps its world position exactly as it does at tilt 0.</para>
///
/// <para>WHAT IS NOT CHANGED. The board terms in <see cref="Opening"/> — stay above the board
/// plane, stay over its footprint — remain WORLD terms, because the board is a world object and
/// a tilt does not move it. The paper is local to this client (nothing mirrors it), so the 1:1
/// ruling is not involved. At tilt 0 every expression below reduces to the one it replaced:
/// <see cref="PrivateViewTilt.Up"/> returns exactly <c>Vector3.up</c> and the follow is gated on
/// <see cref="WindowTilt.Engaged"/>.</para>
///
/// <para>UNVERIFIED in a headset; checked numerically in <c>PrivateViewTiltVectors</c>.</para>
/// </summary>
internal sealed class PhaseBannerSurface
{
    private const float PixelsPerMeter = 1440f;
    private ConvertedPanel? _panel;
    private PhaseBannerHandler? _owner;
    private string? _line;

    /// <summary>The facing written when the current line was seated, and the tilt swing it stood
    /// upright in. Constant per line, so the follow is absolute and cannot accumulate drift.</summary>
    private Quaternion _placedFacing = Quaternion.identity;
    private Quaternion _placedSwing = Quaternion.identity;

    internal void Tick()
    {
        PhaseBannerHandler owner = Singleton<PhaseBannerHandler>.Instance;
        Camera? head = VRRigDriver.HeadCamera;
        if (!WorldUIConfig.ConversionActive || Choreographer.s_Choreographer == null || head == null
            || owner == null || !owner.gameObject.scene.isLoaded)
        {
            Release();
            return;
        }

        RectTransform? paper = owner.showAnimation != null ? owner.showAnimation.transform as RectTransform : null;
        if (_panel != null && (_owner != owner || !_panel.IsAlive || _panel.Target != paper
            || _panel.HostRect == null || paper == null || paper.parent != _panel.HostRect))
            Release();

        UIWindow window = owner.window;
        if (LoadingIndicator.FlatScreenSuppressed || window == null || !window.IsVisible
            || !window.gameObject.activeInHierarchy || owner.phaseText == null || paper == null)
        {
            _line = null;
            SetVisible(false);
            return;
        }

        if (_panel == null)
        {
            // Both scenario prefabs animate the Banner child. The UIWindow,
            // full-screen interaction blocker and onHidden callback stay native.
            if (!paper.IsChildOf(window.transform) || paper == window.transform
                || !owner.phaseText.transform.IsChildOf(paper) || paper.rect.width <= 1f
                || owner.interactionBlock == null || owner.interactionBlock.transform.IsChildOf(paper))
                return;

            Vector3 animatedScale = paper.localScale;
            _panel = CanvasConversion.Convert(paper, "PhaseBanner", pokeable: false, fitContent: false);
            if (_panel == null) return;
            _owner = owner;
            // Convert centers the root and normalizes scale. The running native
            // tween already owns scale, including on the very first frame.
            paper.localScale = animatedScale;
            _panel.MrBackingSuppressed = true;
        }

        RectTransform? host = _panel.HostRect;
        if (host == null) return;
        string line = owner.phaseText.text;
        if (!string.Equals(_line, line, StringComparison.Ordinal))
        {
            float scale = Mathf.Max(.001f, PanelLayout.WorldScale);
            Transform eye = head.transform;
            var cameraController = CameraController.s_CameraController;
            SpawnRing.Footprint board = default;
            if (cameraController != null)
                SpawnRing.TryFootprint(cameraController.FocusPoint.y, out board);
            // The player's own up: exactly Vector3.up while the world is not tilted.
            Quaternion swing = WindowTilt.Swing;
            Vector3 up = PrivateViewTilt.Up(swing);
            Vector3 position = Opening(eye, up, scale, board);
            Vector3 forward = Vector3.ProjectOnPlane(position - eye.position, up);
            Quaternion facing = forward.sqrMagnitude > .00001f
                ? Quaternion.LookRotation(forward, up)
                : PrivateViewTilt.IsLevel(swing)
                    ? Quaternion.Euler(0, eye.eulerAngles.y, 0)
                    : swing * Quaternion.Euler(0, (Quaternion.Inverse(swing) * eye.rotation).eulerAngles.y, 0);
            host.SetPositionAndRotation(position, facing);
            host.localScale = Vector3.one * (scale / PixelsPerMeter);
            _line = line;
            _placedFacing = facing;
            _placedSwing = swing;
        }
        else if (WindowTilt.Engaged)
        {
            Quaternion target = PrivateViewTilt.Carry(_placedSwing, WindowTilt.Swing, _placedFacing);
            if (Quaternion.Angle(host.rotation, target) > WindowTilt.WriteEpsilonDeg)
                host.rotation = target;
        }
        // Gate only the rendered turn paper. Enemy turns still advance through
        // the native animation completion callback even with the paper hidden.
        bool isTurn = owner.currentPhaseShown is PhaseBannerHandler.PhaseBanner.PLAYER_TURN
            or PhaseBannerHandler.PhaseBanner.ENEMY_TURN;
        SetVisible(!isTurn || WorldUIConfig.ShowTurnBanner.Value);
    }

    private static Vector3 Opening(Transform eye, Vector3 up, float scale, SpawnRing.Footprint board)
    {
        Vector3 preferred = eye.position + (eye.forward * 1.35f + up * .16f) * scale;
        if (!board.Valid) return preferred;
        preferred.y = Mathf.Max(preferred.y, board.Center.y + .18f * scale);
        Vector2 half = board.OuterHalfWorld;
        Vector3 aboveBoard = new(
            Mathf.Clamp(preferred.x, board.Center.x - half.x, board.Center.x + half.x), preferred.y,
            Mathf.Clamp(preferred.z, board.Center.z - half.y, board.Center.z + half.y));
        Vector3 fromEye = aboveBoard - eye.position;
        return Vector3.Dot(eye.forward, fromEye) >= .65f * scale
            && Vector3.Angle(eye.forward, fromEye) <= 36f ? aboveBoard : preferred;
    }

    private void SetVisible(bool visible)
    {
        if (_panel?.HostRaycaster != null && _panel.HostRaycaster.enabled)
            _panel.HostRaycaster.enabled = false;
        // The native CanvasGroup and tween still control the fade. Disabling only
        // the host canvas keeps the original animator running through native Hide.
        if (_panel?.HostCanvas != null && _panel.HostCanvas.enabled != visible)
            _panel.HostCanvas.enabled = visible;
    }

    internal void Release()
    {
        CanvasConversion.Release(_panel);
        _panel = null;
        _owner = null;
        _line = null;
    }
}
