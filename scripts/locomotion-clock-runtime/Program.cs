using System;
using System.Reflection;
using GloomhavenVR;
using GloomhavenVR.Hands;
using GloomhavenVR.Hands.Interact;
using GloomhavenVR.Rig;
using UnityEngine;

public static class ClockProgram
{
    private static int _checks;
    private static Comfort? _transientObserver;
    private static void Check(bool condition, string message)
    { _checks++; if (!condition) throw new InvalidOperationException(message); }
    private static void Tick(MonoBehaviour component) => component.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);
    public static void BeginTransientClock()
    {
        _checks = 0;
        GloomhavenVR.Core.VRLog.WantsDebug = true;
        GloomhavenVR.Core.VRLog.Messages.Clear();
        RigTarget.Current = new GameObject("TransientRigRoot").transform;
        VRHands.Left = new GameObject("TransientTrackedLeft").AddComponent<VRHand>();
        VRHands.Left.ThumbstickClick = true;
        VRHands.Right = null;
        _transientObserver = new GameObject("TransientClockObserver").AddComponent<Comfort>();
        _transientObserver.enabled = false;
        typeof(Comfort).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_transientObserver, null);
    }
    public static int CheckTransientClock()
    {
        Check(Time.timeScale == 1f && Time.deltaTime > 0f, "native Unity resumed frame has a live scaled clock");
        MethodInfo sample = typeof(Comfort).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo nextAt = typeof(Comfort).GetField("_nextMotionSampleAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        nextAt.SetValue(_transientObserver, Time.unscaledTime - 1f);
        sample.Invoke(_transientObserver, null);
        string observation = GloomhavenVR.Core.VRLog.Messages[0];
        Check(observation.Contains("unityTimeScale=1.000") && observation.Contains("zeroScaledRequestFrames=1 ")
            && observation.Contains("minRequestedTimeScale=0.000 "),
            "bounded window retains a requested zero-clock interval after the clock resumes");
        nextAt.SetValue(_transientObserver, Time.unscaledTime - 1f);
        sample.Invoke(_transientObserver, null);
        observation = GloomhavenVR.Core.VRLog.Messages[1];
        Check(observation.Contains("zeroScaledRequestFrames=0 ") && observation.Contains("minRequestedTimeScale=1.000 "),
            "transient clock counters reset with the existing diagnostic window");
        return _checks;
    }
    public static int Run()
    {
        Check(Application.isPlaying && Time.timeScale == 0f && Time.deltaTime == 0f && Time.unscaledDeltaTime > 0f,
            "native Unity paused frame has a live tracking clock");
        var root = new GameObject("RigRoot");
        RigTarget.Current = root.transform; RigTarget.IsDevProxy = false;
        var left = new GameObject("TrackedLeft").AddComponent<VRHand>();
        var right = new GameObject("TrackedRight").AddComponent<VRHand>();
        left.Side = HandSide.Left; right.Side = HandSide.Right;
        left.transform.SetParent(root.transform, false); right.transform.SetParent(root.transform, false);
        VRHands.Left = left; VRHands.Right = right;
        var head = new GameObject("HeadCamera").AddComponent<Camera>();
        head.enabled = false; head.transform.SetParent(root.transform, false); head.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        VRRigDriver.HeadCamera = head;
        var grab = new GameObject("WorldGrabDriver").AddComponent<WorldGrab>(); grab.enabled = false;
        VRModeStateMachine.CurrentMode = VRMode.TableIdle;
        left.ThumbstickClick = left.ThumbstickClickDown = true;
        left.Grabber.Held = new object(); // Carrying a card/window never owns this distinct button.
        Tick(grab); left.ThumbstickClickDown = false;
        Check(grab.IsHandGrabbing(left) && grab.IsGrabbing, "held object preserves the world's distinct stick click");
        left.transform.localPosition += new Vector3(.2f, .15f, .1f);
        Vector3 before = root.transform.position;
        Tick(grab);
        Check(Vector3.Distance(before, root.transform.position) > .001f, "paused one-hand drag remains movable");
        Check(root.transform.position.y < before.y, "paused world drag retains its vertical component");
        left.ThumbstickClick = false; Tick(grab);
        Check(!grab.IsGrabbing && !grab.IsHandGrabbing(left), "release immediately relinquishes flight stick ownership");

        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        left.transform.localPosition = new Vector3(-.2f, 1f, 0f); right.transform.localPosition = new Vector3(.2f, 1f, 0f);
        left.ThumbstickClick = left.ThumbstickClickDown = right.ThumbstickClick = right.ThumbstickClickDown = true;
        Tick(grab); left.ThumbstickClickDown = right.ThumbstickClickDown = false;
        left.transform.localPosition = new Vector3(-.3f, 1f, -.2f); right.transform.localPosition = new Vector3(.3f, 1f, .2f);
        Tick(grab);
        Check(root.transform.localScale.x < .999f && Quaternion.Angle(root.transform.rotation, Quaternion.identity) > .1f,
            "paused two-hand rotate and scale remain movable");
        left.HasPose = right.HasPose = false; Tick(grab);
        Check(!grab.IsGrabbing && !grab.IsHandGrabbing(left) && !grab.IsHandGrabbing(right), "tracking loss releases both world ownership slots");
        left.HasPose = right.HasPose = true;
        left.ThumbstickClick = true; left.ThumbstickClickDown = true;
        right.ThumbstickClick = right.ThumbstickClickDown = false; Tick(grab);
        Check(grab.IsHandGrabbing(left), "restored tracking and a real click can engage again");
        left.ThumbstickClick = false; Tick(grab);

        var turn = new GameObject("SnapTurnDriver").AddComponent<SnapTurn>(); turn.enabled = false;
        right.Thumbstick = new Vector2(.6f, 0f);
        Quaternion beforeTurn = root.transform.rotation;
        Vector3 pivot = head.transform.position;
        Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, beforeTurn) > .1f, "paused smooth turn remains movable");
        Check(Vector3.Distance(pivot, head.transform.position) < .0001f, "turn preserves the tracked head pivot");
        VRModeStateMachine.CurrentMode = VRMode.ModalUI; beforeTurn = root.transform.rotation;
        Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, beforeTurn) > .1f, "floating modal UI preserves comfort turning");
        VRModeStateMachine.CurrentMode = VRMode.Menu2D; beforeTurn = root.transform.rotation;
        Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, beforeTurn) < .001f, "flat main menu retains its original no-world turn gate");
        VRModeStateMachine.CurrentMode = VRMode.TableIdle;
        UiScrollFocus.NoteScrollHover(right, root, "fixture original list");
        right.Thumbstick = new Vector2(.4f, 1f); beforeTurn = root.transform.rotation; Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, beforeTurn) < .001f && turn.ScrollBlocked,
            "a real scroll keeps incidental sideways motion blocked");
        right.Thumbstick = new Vector2(.9f, .2f); Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, beforeTurn) > .1f,
            "deliberate sideways override cannot strand the scroll gate");
        // The real hover is still stamped this same frame. Override relinquishes
        // to its owner on the first rest tick; the next rest evaluation opens it.
        right.Thumbstick = Vector2.zero; Tick(turn); Tick(turn);
        Check(!turn.ScrollBlocked, "released stick resets the scroll latch");
        Check(!UiScrollFocus.IsScrolling(left), "one player's other hand never inherits a scroll claim");

        VRModeStateMachine.CurrentMode = VRMode.TableIdle;
        right.Thumbstick = Vector2.zero; Tick(turn);
        left.ThumbstickClick = false; Tick(grab);
        root.transform.SetPositionAndRotation(new Vector3(.4f, .2f, -.3f), Quaternion.identity);
        root.transform.localScale = Vector3.one;
        head.transform.localRotation = Quaternion.Euler(0f, 42f, 0f);
        Quaternion yaw = Quaternion.Euler(0f, 25f, 0f);
        Quaternion aim = Quaternion.Euler(0f, -35f, 0f);
        Quaternion tilt = Quaternion.AngleAxis(60f, (yaw * aim) * Vector3.right);
        Quaternion tilted = tilt * yaw;
        Vector3 headPivot = head.transform.position;
        VRRigDriver.WorldTiltActive = true;
        VRRigDriver.TiltAxisSnapCalls = 0;
        right.Thumbstick = new Vector2(.3f, 0f);
        root.transform.rotation = tilted;
        Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, tilted) < .0001f,
            "tilted smooth turn preserves its incidental-stick deadzone");
        for (int frame = 0; frame < 3; frame++)
        {
            right.Thumbstick = new Vector2(frame == 1 ? -.6f : .6f, 0f);
            Quaternion beforeTiltTurn = root.transform.rotation;
            Vector3 beforeUp = beforeTiltTurn * Vector3.up;
            Tick(turn);
            Quaternion actual = root.transform.rotation;
            float direction = frame == 1 ? -1f : 1f;
            Quaternion step = actual * Quaternion.Inverse(beforeTiltTurn);
            Check(Quaternion.Angle(actual, beforeTiltTurn) > .1f && Quaternion.Angle(actual, beforeTiltTurn) < 5f,
                "tilted smooth turn starts at its existing plane with no initial snap");
            Check(Mathf.Abs(step.y) > .0001f && Mathf.Abs(step.x) < .0001f && Mathf.Abs(step.z) < .0001f,
                "tilted smooth turn rotates only about world up");
            Check(Vector3.Dot(Vector3.Cross(beforeUp, actual * Vector3.up), Vector3.up) * direction > 0f,
                "tilted smooth turn reverses direction without reversing the fixed plane");
            Check(Vector3.Distance(headPivot, head.transform.position) < .0001f,
                "tilted smooth turn preserves the head pivot");
            Check(VRRigDriver.TiltAxisSnapCalls == 0, "stick turn must not re-aim the existing world tilt at the head");
        }
        right.Thumbstick = Vector2.zero; Tick(turn);
        ComfortSettings.Turn.Value = TurnMode.Snap;
        foreach (float x in new[] { .8f, -.8f })
        {
            root.transform.rotation = tilted;
            right.Thumbstick = Vector2.zero; Tick(turn);
            Quaternion beforeTiltTurn = root.transform.rotation;
            right.Thumbstick = new Vector2(x, 0f); Tick(turn);
            Quaternion actual = root.transform.rotation;
            Check(Quaternion.Angle(actual, beforeTiltTurn) > 44.9f && Quaternion.Angle(actual, beforeTiltTurn) < 45.1f,
                "tilted snap turn performs its configured step without an extra re-aim");
            Quaternion step = actual * Quaternion.Inverse(beforeTiltTurn);
            Check(Quaternion.Angle(step, Quaternion.AngleAxis(Mathf.Sign(x) * 45f, Vector3.up)) < .01f,
                "tilted snap turn remains exactly about world up");
            Check(VRRigDriver.TiltAxisSnapCalls == 0, "snap stick turn must not re-aim the existing world tilt at the head");
        }
        VRRigDriver.WorldTiltActive = false;
        ComfortSettings.Turn.Value = TurnMode.Smooth;
        head.transform.localRotation = Quaternion.identity;
        root.transform.rotation = Quaternion.identity;
        right.Thumbstick = new Vector2(.25f, 0f); Tick(turn);
        Check(Quaternion.Angle(root.transform.rotation, Quaternion.identity) > .1f,
            "flat smooth turn retains its original deadzone");
        right.Thumbstick = Vector2.zero; Tick(turn);

        VRModeStateMachine.CurrentMode = VRMode.ModalUI;
        left.ThumbstickClick = left.ThumbstickClickDown = true; Tick(grab);
        left.ThumbstickClickDown = false; left.transform.localPosition += Vector3.right * .15f; before = root.transform.position;
        Tick(grab);
        Check(Vector3.Distance(before, root.transform.position) > .001f, "floating modal UI preserves world dragging");
        ComfortSettings.WorldGrabEnabled.Value = false; Tick(grab);
        Check(!grab.IsGrabbing && !grab.IsHandGrabbing(left), "explicit disabled world-grab releases its ownership");

        var observer = new GameObject("MotionObserver").AddComponent<Comfort>(); observer.enabled = false;
        MethodInfo sample = typeof(Comfort).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo nextAt = typeof(Comfort).GetField("_nextMotionSampleAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo sampledRig = typeof(Comfort).GetField("_motionSampleRig", BindingFlags.Instance | BindingFlags.NonPublic)!;
        GloomhavenVR.Core.VRLog.Messages.Clear();
        sample.Invoke(observer, null);
        Check(GloomhavenVR.Core.VRLog.Messages.Count == 0, "initial observer does not allocate a diagnostic line per frame");
        Vector3 sampleStart = root.transform.position;
        root.transform.position += Vector3.right * .5f; sample.Invoke(observer, null);
        root.transform.position = sampleStart;
        nextAt.SetValue(observer, Time.unscaledTime - 1f); sample.Invoke(observer, null);
        Check(GloomhavenVR.Core.VRLog.Messages.Count == 1, "diagnostic emits one bounded requested-input sample");
        string observation = GloomhavenVR.Core.VRLog.Messages[0];
        Check(observation.Contains("phase=Comfort.LateUpdate") && observation.Contains("net=0")
            && observation.Contains("sampledTravel=") && !observation.Contains("sampledTravel=0"),
            "sampled reversal reports zero net progress separately from accumulated travel");
        Check(observation.Contains("unityTimeScale=0") && observation.Contains("click=True/False")
            && observation.Contains("pose=True") && observation.Contains("worldGrab=False"),
            "diagnostic observes current clock click pose and actual ownership gates");
        sample.Invoke(observer, null);
        Check(GloomhavenVR.Core.VRLog.Messages.Count == 1, "same-frame observation cannot bypass its sample throttle");
        GloomhavenVR.Core.VRLog.WantsDebug = false;
        nextAt.SetValue(observer, Time.unscaledTime - 1f); sample.Invoke(observer, null);
        Check(GloomhavenVR.Core.VRLog.Messages.Count == 1 && sampledRig.GetValue(observer) == null,
            "normal log level bypasses all motion sampling and string construction");
        UnityEngine.Object.DestroyImmediate(observer.gameObject);
        UnityEngine.Object.DestroyImmediate(grab.gameObject); UnityEngine.Object.DestroyImmediate(turn.gameObject);
        UnityEngine.Object.DestroyImmediate(root);
        return _checks;
    }
}
