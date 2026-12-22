using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using GloomhavenVR.WorldUI;

public static class BackingDepthRunner
{
    [Serializable] public sealed class NativeGeometry { public string visibleRectPath; public Node[] nodes; }
    [Serializable] public sealed class Node
    {
        public string path, parent; public Vector3 position, scale; public Quaternion rotation;
        public Vector2 anchorMin, anchorMax, anchoredPosition, sizeDelta, pivot;
    }
    private static int _checks;
    private static readonly List<GameObject> Owned = new List<GameObject>();
    private static string _output;
    private static void Check(bool condition, string reason)
    { _checks++; if (!condition) throw new Exception("MR depth assertion: " + reason); }
    private static GameObject New(string name, bool rect = false)
    { var go = rect ? new GameObject(name, typeof(RectTransform)) : new GameObject(name); Owned.Add(go); return go; }
    private static string Argument(string name)
    { var args = Environment.GetCommandLineArgs(); return args[Array.IndexOf(args, name) + 1]; }

    public static void Run()
    {
        _output = Argument("-mrDepthOutput");
        try
        {
            var geometry = JsonUtility.FromJson<NativeGeometry>(File.ReadAllText(Argument("-nativeInitiativeGeometry")));
            foreach (float worldScale in new[] { 1f, 12.01f, 25.69f })
            foreach (bool remote in new[] { false, true })
            foreach (bool native in new[] { false, true })
                Case(geometry, worldScale, remote, native);
            MenuDepthPassthroughCase();
            File.WriteAllText(_output + "/result.txt", "MR backing depth: " + _checks + " actual Unity assertions passed.\n");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        { Debug.LogException(ex); File.WriteAllText(_output + "/result.txt", ex.ToString()); EditorApplication.Exit(1); }
    }

    private static void Case(NativeGeometry geometry, float worldScale, bool remote, bool native)
    {
        var board = New(remote ? "RemoteBoard" : "LocalBoard").transform;
        board.localScale = Vector3.one * worldScale;
        board.rotation = Quaternion.Euler(15, 45, 0);
        var mount = New("InitiativeMount").transform; mount.SetParent(board, false);
        mount.localPosition = new Vector3(0, .172f, -.008f);
        var host = (RectTransform)New("GloomhavenVR.Panel_InitiativeTrack", true).transform;
        host.sizeDelta = new Vector2(1028, 171);
        var canvas = host.gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.sortingOrder = 300;
        var dock = new DockProbe(host, mount); dock.Apply();
        Check(Mathf.Abs(host.lossyScale.x - worldScale / 2400f) < 1e-5f, "original dock density includes board/world scale");
        var target = (RectTransform)New("InitiativeModule", true).transform; target.SetParent(host, false);
        var holder = (RectTransform)New("InitiativeTrack", true).transform; holder.SetParent(target, false);
        holder.gameObject.AddComponent<Canvas>().overrideSorting = false;
        var nodes = new Dictionary<string, RectTransform>(); RectTransform entry = null;
        foreach (Node node in geometry.nodes)
        {
            var rect = (RectTransform)New(node.path, true).transform;
            rect.SetParent(string.IsNullOrEmpty(node.parent) ? holder : nodes[node.parent], false);
            rect.anchorMin = node.anchorMin; rect.anchorMax = node.anchorMax; rect.pivot = node.pivot;
            rect.sizeDelta = node.sizeDelta; rect.anchoredPosition = node.anchoredPosition;
            rect.localRotation = node.rotation; rect.localScale = node.scale;
            rect.localPosition = new Vector3(rect.localPosition.x, rect.localPosition.y, node.position.z);
            nodes[node.path] = rect;
            if (entry == null)
            {
                entry = rect;
                // The original HorizontalLayoutGroup owns these resolved root values. Its
                // dynamic slot is zero here; every descendant remains exact native geometry.
                entry.sizeDelta = new Vector2(134, 130); entry.anchoredPosition = Vector2.zero;
            }
        }
        RectTransform portrait = nodes[geometry.visibleRectPath];
        portrait.gameObject.AddComponent<Image>().color = Color.red;
        var camera = New("Head").AddComponent<Camera>(); canvas.worldCamera = camera;
        camera.nearClipPlane = .0001f * worldScale; camera.farClipPlane = 10 * worldScale;
        camera.orthographic = true; camera.orthographicSize = .12f * worldScale;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = native ? Color.clear : Color.green;
        var plate = GameObject.CreatePrimitive(PrimitiveType.Quad); Owned.Add(plate); plate.transform.SetParent(host, false);
        var material = new Material(Shader.Find("GloomhavenVR/Overlay")); material.color = new Color(.12f,.11f,.10f,1);
        material.SetInt("_ZWrite",1); material.SetInt("_ZTest",4); material.SetInt("_Cull",0);
        material.SetInt("_SrcBlend",1); material.SetInt("_DstBlend",0); material.renderQueue = 2998;
        plate.GetComponent<MeshRenderer>().sharedMaterial = material; plate.GetComponent<MeshRenderer>().sortingOrder = canvas.sortingOrder;
        PanelLayout.Scale = worldScale;
        Rect bounds; float backZ;
        Check(PanelInkBounds.Measure(host, portrait, out bounds, out backZ) && Mathf.Abs(backZ) < .001f,
            "exact original native portrait chain initially lies on host plane");
        MrBacking.Apply(plate.transform, host, bounds.size + new Vector2(16,16), bounds.center, backZ);
        PointCamera(camera, host, portrait, worldScale);
        Check(Render(camera, "", false).r > .9f, "coplanar original initiative remains visible");
        // Exact original AnimateInitiativeReorder/LeanTween.moveX write: change only WORLD x.
        // The hardware log records 31.51px foreign drift during this native world-X handoff.
        // Under the production rotated dock this is real out-of-plane geometry, not an
        // invented child local-z offset; NormalizeDepth deliberately excludes entry roots.
        float xForZ = host.InverseTransformVector(Vector3.right).z;
        Vector3 world = entry.position; world.x += 31.51f / xForZ; entry.position = world;
        Check(PanelInkBounds.Measure(host, portrait, out bounds, out backZ) && Mathf.Abs(backZ - 31.51f) < .01f,
            "native world-X update under original dock rotation produces measured child depth");
        MrBacking.Apply(plate.transform, host, bounds.size + new Vector2(16,16), bounds.center, backZ);
        PointCamera(camera, host, portrait, worldScale);
        string label = (remote ? "remote" : "local") + (native ? "-native" : "-chroma") + "-" + worldScale.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        Check(Render(camera, label, true).r > .9f, "depth-bearing original initiative remains in front of opaque backing");
        float physicalGap = (plate.transform.localPosition.z - backZ) * host.lossyScale.z / worldScale;
        Check(Mathf.Abs(physicalGap - .002f) < .00001f, "actual original plate separation remains two tracking millimetres");
        // MR off never moves the native widget; its RGB remains the original canvas output.
        plate.SetActive(false);
        Check(Render(camera, "", false).r > .9f && Mathf.Abs(host.InverseTransformPoint(entry.position).z - backZ) < .01f,
            "MR off restores ordinary UI without changing original portrait pose");
        plate.SetActive(true);
        // A genuinely nearer depth-writing object must retain physical occlusion.
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); Owned.Add(cube);
        cube.transform.rotation = host.rotation;
        cube.transform.position = portrait.TransformPoint(portrait.rect.center) - host.forward * .01f * worldScale;
        cube.transform.localScale = new Vector3(.03f,.03f,.002f) * worldScale;
        var blocker = new Material(Shader.Find("Unlit/Color")); blocker.color = Color.cyan; cube.GetComponent<MeshRenderer>().sharedMaterial = blocker;
        Color occluded = Render(camera, "", false);
        Check(occluded.g > .9f && occluded.r < .1f, "honest nearer geometry still occludes MR UI and backing");
        UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(blocker);
        foreach (var owned in Owned) if (owned != null) UnityEngine.Object.DestroyImmediate(owned); Owned.Clear();
    }

    // Issue #31 regression: recessed MenuDepth artwork over coplanar parchment must not be clipped
    // by the opaque MR backing plate's depth write, while opaque coverage and nearer occlusion hold.
    private static void MenuDepthPassthroughCase()
    {
        float worldScale = 12f;
        PanelLayout.Scale = worldScale;
        var host = (RectTransform)New("GloomhavenVR.Panel_UIEventPanel", true).transform;
        host.sizeDelta = new Vector2(1000, 700);
        host.localScale = Vector3.one * (0.001f * worldScale); // 1.0m x 0.7m world window
        var canvas = host.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 300;

        // Sibling 1: coplanar native parchment plate at z = 0 (UI/Default, ZWrite Off).
        var parchmentGo = New("Parchment", true);
        var parchmentRect = (RectTransform)parchmentGo.transform;
        parchmentRect.SetParent(host, false);
        parchmentRect.sizeDelta = new Vector2(760, 560);
        parchmentRect.anchoredPosition = Vector2.zero;
        var parchmentImage = parchmentGo.AddComponent<Image>();
        parchmentImage.color = new Color(0.92f, 0.84f, 0.62f, 1f);

        // Sibling 2: recessed MenuDepthGraphic-shaded Image (+30 px = +30 mm behind z = 0, behind the +2 mm MR plate).
        var insetGo = New("EventImageDepth", true);
        var insetRect = (RectTransform)insetGo.transform;
        insetRect.SetParent(host, false);
        insetRect.sizeDelta = new Vector2(460, 420);
        insetRect.anchoredPosition3D = new Vector3(0f, 0f, 30f); // matches UIEventPanel.eventImage (+0.03 * rect.width)
        var inset = insetGo.AddComponent<Image>();
        inset.color = new Color(0.05f, 0.72f, 0.95f, 1f);
        Shader depthShader = Shader.Find("GloomhavenVR/MenuDepthGraphic");
        Check(depthShader != null, "MenuDepthGraphic shader is compiled and supported");
        var depthMat = new Material(depthShader);
        depthMat.SetFloat("_GvrMenuDepthSrcBlend", 1f);
        inset.material = depthMat;

        // Farther window behind this modal (lower sortingOrder, bright magenta) to verify Blend One Zero coverage.
        var farHost = (RectTransform)New("FarWindow", true).transform;
        farHost.sizeDelta = new Vector2(1200, 900);
        farHost.localScale = host.localScale;
        farHost.position = host.position + host.forward * (0.08f * worldScale);
        var farCanvas = farHost.gameObject.AddComponent<Canvas>();
        farCanvas.renderMode = RenderMode.WorldSpace;
        farCanvas.sortingOrder = 200;
        var farImg = farHost.gameObject.AddComponent<Image>();
        farImg.color = Color.magenta;

        // Opaque MR backing plate seated +2 mm behind z = 0 using production Fit + material selection.
        var plate = GameObject.CreatePrimitive(PrimitiveType.Quad); Owned.Add(plate);
        plate.transform.SetParent(host, false);
        var plateMr = plate.GetComponent<MeshRenderer>();
        plateMr.sortingOrder = canvas.sortingOrder;
        MrBacking.Apply(plate.transform, host, host.sizeDelta, Vector2.zero, 0f);

        var panel = new ConvertedPanel { HostGo = host.gameObject, HostRect = host };
        GloomhavenVR.WorldUI.MenuDepth.MenuDepthSources.ResetTest();
        MrBacking.ResetMenuDepthTest(panel, plate.transform, plateMr);
        Check(plateMr.sharedMaterial != null && plateMr.sharedMaterial.GetInt("_ZWrite") == 1,
            "ordinary non-MenuDepth panel retains depth-writing opaque MR backing");

        var camera = New("Head").AddComponent<Camera>();
        canvas.worldCamera = camera;
        farCanvas.worldCamera = camera;
        camera.fieldOfView = 45f;
        camera.nearClipPlane = 0.05f * worldScale;
        camera.farClipPlane = 20f * worldScale;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0.85f, 0f, 1f); // chroma-key green
        camera.transform.position = host.position - host.forward * (1.5f * worldScale);
        camera.transform.rotation = host.rotation;

        // Late-arriving async MenuDepth source: registered right before capture, synced via BeforeAnyCapture.
        Material originalMat = plateMr.sharedMaterial;
        GloomhavenVR.WorldUI.MenuDepth.MenuDepthSources.SetHasContent(host, true);
        GloomhavenVR.WorldUI.MenuDepth.MenuDepthSources.InvokeBeforeAnyCapture();
        Check(plateMr.sharedMaterial != null && !ReferenceEquals(plateMr.sharedMaterial, originalMat),
            "BeforeAnyCapture switches MR backing to depthless opaque material before first MenuDepth render");

        Color center, parchmentPx, backingCorner;
        RenderSamples(camera, "menu-depth-mr-fixed", out center, out parchmentPx, out backingCorner);
        Check(center.b > 0.7f && center.g > 0.5f && center.r < 0.25f,
            "recessed MenuDepth artwork renders unclipped over parchment when MR backing is active (got " + center + ")");
        Check(plateMr.sharedMaterial.GetInt("_ZWrite") == 0,
            "MenuDepth MR backing material disables depth writes while staying opaque");
        Check(parchmentPx.r > 0.75f && parchmentPx.g > 0.65f && parchmentPx.b > 0.45f,
            "coplanar parchment outside recessed inset stays intact (got " + parchmentPx + ")");
        Check(backingCorner.r < 0.25f && backingCorner.g < 0.25f && backingCorner.b < 0.25f,
            "depthless Blend One Zero MR backing still covers chroma-key background and farther windows (got " + backingCorner + ")");

        // Physical nearer object (hand/card) in front of z = 0 must still occlude both inset and backing.
        var hand = GameObject.CreatePrimitive(PrimitiveType.Cube); Owned.Add(hand);
        hand.transform.position = host.position - host.forward * (0.02f * worldScale);
        hand.transform.rotation = host.rotation;
        hand.transform.localScale = new Vector3(0.15f, 0.15f, 0.005f) * worldScale;
        var handMat = new Material(Shader.Find("Unlit/Color")); handMat.color = Color.red;
        hand.GetComponent<MeshRenderer>().sharedMaterial = handMat;
        RenderSamples(camera, "", out Color occludedCenter, out _, out _);
        Check(occludedCenter.r > 0.85f && occludedCenter.b < 0.15f,
            "nearer physical geometry still occludes recessed MenuDepth window with depthless MR backing");

        // Leaving MenuDepth restores the ordinary _ZWrite = 1 plate material.
        GloomhavenVR.WorldUI.MenuDepth.MenuDepthSources.SetHasContent(host, false);
        GloomhavenVR.WorldUI.MenuDepth.MenuDepthSources.InvokeBeforeAnyCapture();
        Check(plateMr.sharedMaterial != null && plateMr.sharedMaterial.GetInt("_ZWrite") == 1,
            "leaving MenuDepth content restores depth-writing opaque MR backing");

        MrBacking.CleanupMenuDepthTest();
        UnityEngine.Object.DestroyImmediate(depthMat);
        UnityEngine.Object.DestroyImmediate(handMat);
        foreach (var owned in Owned) if (owned != null) UnityEngine.Object.DestroyImmediate(owned); Owned.Clear();
    }

    private static void RenderSamples(Camera camera, string label,
        out Color center, out Color parchment, out Color backingCorner)
    {
        Canvas.ForceUpdateCanvases();
        var rt = new RenderTexture(384, 384, 24, RenderTextureFormat.ARGB32); rt.Create();
        camera.targetTexture = rt; camera.Render();
        var previous = RenderTexture.active; RenderTexture.active = rt;
        var texture = new Texture2D(384, 384, TextureFormat.RGBA32, false);
        texture.ReadPixels(new Rect(0, 0, 384, 384), 0, 0); texture.Apply();
        center = texture.GetPixel(192, 192);
        parchment = texture.GetPixel(192 + 95, 192);     // over parchment outside recessed inset
        backingCorner = texture.GetPixel(192 + 135, 192); // over MR backing outside parchment, over far magenta window
        if (!string.IsNullOrEmpty(label))
            File.WriteAllBytes(_output + "/" + label + ".png", texture.EncodeToPNG());
        RenderTexture.active = previous; camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
    }

    private static void PointCamera(Camera camera, Transform host, RectTransform portrait, float scale)
    {
        Vector3 center = portrait.TransformPoint(portrait.rect.center);
        camera.transform.position = center - host.forward * 2 * scale;
        camera.transform.rotation = host.rotation;
    }

    private static Color Render(Camera camera, string label, bool save)
    {
        Canvas.ForceUpdateCanvases();
        var rt = new RenderTexture(384,384,24,RenderTextureFormat.ARGB32); rt.Create();
        camera.targetTexture = rt; camera.Render();
        var previous = RenderTexture.active; RenderTexture.active = rt;
        var texture = new Texture2D(384,384,TextureFormat.RGBA32,false); texture.ReadPixels(new Rect(0,0,384,384),0,0); texture.Apply();
        Color result = texture.GetPixel(192,192);
        if (save) File.WriteAllBytes(_output + "/" + label + ".png", texture.EncodeToPNG());
        RenderTexture.active = previous; camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        return result;
    }
}

namespace GloomhavenVR.WorldUI
{
    internal static class PanelLayout { internal static float Scale; internal static float WorldScale => Scale; }
    internal sealed class ConvertedPanel
    {
        internal GameObject HostGo; internal RectTransform HostRect; internal object OrderCluster;
        internal Transform HostTransform => HostGo.transform;
    }
    internal static class WorldUIAssets
    {
        internal static Material CreateFlatMaterial(Color color, bool overlay = false)
        {
            var m = new Material(Shader.Find(overlay ? "GloomhavenVR/Overlay" : "Unlit/Color"));
            m.color = color;
            return m;
        }
    }
    namespace MenuDepth
    {
        internal static class MenuDepthSources
        {
            private static Transform _contentRoot;
            internal static event Action BeforeAnyCapture;
            internal static void ResetTest() { _contentRoot = null; }
            internal static void SetHasContent(Transform root, bool active) { _contentRoot = active ? root : null; }
            internal static bool HasContent(Transform root) => root != null && ReferenceEquals(root, _contentRoot);
            internal static bool HasRegisteredContent(Transform root) => HasContent(root);
            internal static void InvokeBeforeAnyCapture() => BeforeAnyCapture?.Invoke();
        }
    }
    internal static class PlayTray { internal static readonly object Current = new object(); internal const float TrayPixelsPerMeter = 2400; }
    internal class SlotPanelSurface { protected virtual void Place() { } }
    internal partial class TrayMountedPanelSurface : SlotPanelSurface
    {
        protected ConvertedPanel Panel; protected Transform Mount;
        private int _dockLoggedMountId, _mountVisibleFrame;
        private const int MountHideGraceFrames = 2;
        protected float DensityScale => 1; protected float MountMaxHeight => .14f;
        protected bool FitWidthToMount => true; protected float MountWidth => .56f;
        protected Vector2 GrowDirection => Vector2.up; protected Vector3 MountOffset => Vector3.zero;
        private const float MinDensityScale = .5f, MaxDensityScale = 1;
        internal float AppliedFitScale, AppliedMetersPerPixel, AppliedHeightMeters;
        private void LogDockedRect(Transform mount) { }
    }
    internal sealed class DockProbe : TrayMountedPanelSurface
    {
        internal DockProbe(RectTransform host, Transform mount) { Panel = new ConvertedPanel { HostGo = host.gameObject, HostRect = host }; Mount = mount; }
        internal void Apply() { Place(); }
    }
}
