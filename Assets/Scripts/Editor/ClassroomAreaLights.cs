using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// KING ▸ Setup ▸ Bake Classroom Area Lights: the EndlessMode classroom is lit by baked Rectangle area lights
    /// (URP has no realtime area lights) —
    /// · the window area light in front of the King (the "Area Light" on the +Z window wall) gets the sunset colour;
    /// · the two LED panels nearest the board's centre get a downward-facing Rectangle light the size of their emissive
    ///   face (the other panels stay glowing models without a light, to keep the bake cheap);
    /// · a light probe group over the battlefield lets the moving pieces pick up the baked light;
    /// · the one directional light is a realtime sun that only casts the pieces' shadows.
    /// Baked area lights light NOTHING until the lightmaps are baked, so this pass also bakes them — with its own,
    /// lighting settings: the room is ~360 m across (36× real size), so the default 40 texels per unit made
    /// 159 lightmaps (half an hour+); here the room gets 4 texels per unit, the front window wall 8, and the board, its
    /// frame and the table 24. The invisible "Light-Blocking" boxes take light probes, not lightmaps.
    /// Runs once by itself after it is first compiled (then only from the menu).
    /// </summary>
    [InitializeOnLoad]
    public static class ClassroomAreaLights
    {
        const int Version = 11;
        const string PrefKey = "KLP.ClassroomAreaLights.Version";
        const string ScenePath = "Assets/Scenes/EndlessMode.unity";
        const string CubePath = "Assets/Materials/Baked/Reflections/EndlessMode.exr";
        const string SettingsPath = "Assets/Settings/URP Lighting/Classroom_Area_Lightmap.lighting";
        const string WindowLightName = "Area Light", WindowLightRenamed = "Window Area Light (sunset)";
        const string PanelLightName = "Panel Area Light";

        /// <summary>Soft warm sunset (a deep orange tired the eyes and hid the attack warnings; near-white lost the mood).</summary>
        static readonly Color Sunset = new Color(1f, 0.80f, 0.62f);
        static readonly Color Fluorescent = new Color(0.82f, 0.90f, 1f);
        /// <summary>Baked strengths: the window (sunset) and each lit panel.</summary>
        const float WindowIntensity = 43f, PanelIntensity = 33f;
        /// <summary>How many LED panels (the ones nearest the board's centre) carry a light; the rest are glowing models only.</summary>
        const int LitPanels = 2;
        /// <summary>Lightmap texels per unit: the room 4 (window bars and light shapes were smeared at 1), the front window
        /// wall 2× that, the board, frame and table 6× (24).</summary>
        const float RoomTexelsPerUnit = 4f, WindowScaleInLightmap = 2f, BoardScaleInLightmap = 6f;

        static bool baking;
        static string backScene;

        static ClassroomAreaLights()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorPrefs.GetInt(PrefKey, 0) >= Version) return;
                Run(interactive: false);
            };
        }

        [MenuItem("KING/Setup/Bake Classroom Area Lights")]
        public static void RunFromMenu() => Run(interactive: true);

        static void Run(bool interactive)
        {
            if (baking) return;
            if (interactive)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }
            else
            {
                // Never raise a dialog by itself: only unsaved changes to EndlessMode itself (which this pass opens
                // anyway) are saved; any other unsaved scene makes it wait for the menu item.
                for (int i = 0; i < EditorSceneManager.sceneCount; i++)
                {
                    var open = EditorSceneManager.GetSceneAt(i);
                    if (!open.isDirty) continue;
                    if (open.path != ScenePath) return;
                    EditorSceneManager.SaveScene(open);
                }
            }
            backScene = EditorSceneManager.GetActiveScene().path;
            BoardSlots.SetSize(8);   // the scenes hold the 8×8 board
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var board = Object.FindFirstObjectByType<ArenaBoard>();
            var old = Object.FindFirstObjectByType<ClassroomAmbience>();
            if (old == null || board == null)
            {
                Debug.LogError("[ClassroomAreaLights] EndlessMode has no classroom / board.");
                return;
            }

            // A fresh component: serialized values from earlier passes would override the current defaults.
            var root = old.gameObject;
            var skybox = old.skybox;
            Object.DestroyImmediate(old);
            var pieceLights = root.GetComponent<PieceLights>();
            if (pieceLights != null) Object.DestroyImmediate(pieceLights);   // likewise; Apply adds it back with the defaults
            var ambience = root.AddComponent<ClassroomAmbience>();
            ambience.skybox = skybox;
            ambience.fixtureDiffuser = LookPass.ClassroomDiffuser();
            ambience.Apply();
            EditorUtility.SetDirty(ambience);

            Sun();
            WindowLight();
            int panels = PanelLights(ambience);
            BattlefieldProbes(board);
            int cheap = CutBakeCost(board);
            Lightmapping.lightingSettings = BakeSettings();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ClassroomAreaLights] Window light + {panels} panel area lights placed ({cheap} renderers off the lightmaps); baking.");

            baking = true;
            Lightmapping.bakeCompleted += OnBaked;
            if (!Lightmapping.BakeAsync())
            {
                Lightmapping.bakeCompleted -= OnBaked;
                baking = false;
                Debug.LogError("[ClassroomAreaLights] Lightmapping.BakeAsync could not start.");
            }
        }

        static void OnBaked()
        {
            Lightmapping.bakeCompleted -= OnBaked;
            baking = false;
            var board = Object.FindFirstObjectByType<ArenaBoard>();
            var scene = EditorSceneManager.GetActiveScene();
            BoardSlots.SetSize(8);
            if (board == null || !LookPass.BakeBoardProbe(board, CubePath, true))
            {
                Debug.LogError("[ClassroomAreaLights] Lightmaps baked, but the board reflection probe could not be rebaked.");
                return;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            EditorPrefs.SetInt(PrefKey, Version);
            Debug.Log("[ClassroomAreaLights] Lightmaps and the board reflection probe baked, EndlessMode saved.");
            if (!string.IsNullOrEmpty(backScene) && backScene != ScenePath && File.Exists(backScene))
                EditorSceneManager.OpenScene(backScene, OpenSceneMode.Single);
        }

        /// <summary>The realtime sun: it is not baked (the area lights carry the baked light), it only shades the pieces.</summary>
        static void Sun()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type != LightType.Directional) continue;
                l.lightmapBakeType = LightmapBakeType.Realtime;
                EditorUtility.SetDirty(l);
            }
        }

        /// <summary>The user's rectangle light on the +Z window wall: warm sunset colour, baked, facing the room.</summary>
        static void WindowLight()
        {
            Light window = null;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Rectangle && (l.name == WindowLightName || l.name == WindowLightRenamed)) { window = l; break; }
            if (window == null)
            {
                // The window band of the +Z wall, just outside it.
                float half = ClassroomBlockout.M(5f), thick = ClassroomBlockout.M(0.15f);
                float sill = ClassroomBlockout.M(0.85f), top = ClassroomBlockout.M(2.35f);
                var go = new GameObject(WindowLightName);
                go.transform.position = new Vector3(0f, ClassroomBlockout.Floor + (sill + top) / 2f, half + thick * 0.5f + 1f);
                go.transform.rotation = Quaternion.LookRotation(Vector3.back);
                window = go.AddComponent<Light>();
                window.areaSize = new Vector2(half * 2f, top - sill);
                window.range = 280f;
            }
            window.name = WindowLightRenamed;
            window.type = LightType.Rectangle;
            window.lightmapBakeType = LightmapBakeType.Baked;
            window.useColorTemperature = false;
            window.color = Sunset;
            window.shadows = LightShadows.Soft;
            window.intensity = WindowIntensity;
            EditorUtility.SetDirty(window);
        }

        /// <summary>
        /// A baked Rectangle light under each of the <see cref="LitPanels"/> LED panels nearest the board's centre, as large
        /// as the panel's emissive face; the other panels keep only their glowing face (a model, no light), which is
        /// cheaper for the bake. The old spots go.
        /// </summary>
        static int PanelLights(ClassroomAmbience ambience)
        {
            var panels = ambience.transform.Find("Room/LED Panels");
            if (panels == null) return 0;
            var found = new List<(Transform panel, Bounds face)>();
            foreach (Transform panel in panels)
            {
                var spot = panel.Find("Fluorescent Light");
                if (spot != null) Object.DestroyImmediate(spot.gameObject);
                var face = panel.Find("Fluorescent Diffuser");
                var renderer = face != null ? face.GetComponent<Renderer>() : null;
                if (renderer != null) found.Add((panel, renderer.bounds));
            }
            found.Sort((a, b) => new Vector2(a.face.center.x, a.face.center.z).sqrMagnitude
                .CompareTo(new Vector2(b.face.center.x, b.face.center.z).sqrMagnitude));

            int made = 0;
            for (int i = 0; i < found.Count; i++)
            {
                var (panel, b) = found[i];
                var holder = panel.Find(PanelLightName);
                if (i >= LitPanels)
                {
                    if (holder != null) Object.DestroyImmediate(holder.gameObject);
                    continue;
                }
                if (holder == null)
                {
                    holder = new GameObject(PanelLightName).transform;
                    holder.SetParent(panel, false);
                }
                var light = holder.GetComponent<Light>();
                if (light == null) light = holder.gameObject.AddComponent<Light>();
                light.type = LightType.Rectangle;
                light.lightmapBakeType = LightmapBakeType.Baked;
                light.areaSize = new Vector2(b.size.x, b.size.z);
                // Facing straight down; the light's right axis runs along world X, its up axis along world Z.
                holder.SetPositionAndRotation(new Vector3(b.center.x, b.center.y - 0.05f, b.center.z),
                    Quaternion.LookRotation(Vector3.down, Vector3.forward));
                light.useColorTemperature = false;
                light.color = Fluorescent;
                light.intensity = PanelIntensity;
                light.range = 260f;
                light.shadows = LightShadows.Soft;
                EditorUtility.SetDirty(light);
                made++;
            }
            return made;
        }

        /// <summary>Probes over the battlefield: the moving pieces and the King take the baked area light from them.</summary>
        static void BattlefieldProbes(ArenaBoard board)
        {
            var t = board.transform.Find("Battlefield Light Probes");
            if (t == null)
            {
                t = new GameObject("Battlefield Light Probes").transform;
                t.SetParent(board.transform, false);
            }
            t.localPosition = Vector3.zero;
            var group = t.GetComponent<LightProbeGroup>();
            if (group == null) group = t.gameObject.AddComponent<LightProbeGroup>();
            var positions = new List<Vector3>();
            float[] heights = { 0.8f, 3f, 7f };
            for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
            foreach (float y in heights)
                positions.Add(new Vector3(x * 6f, y, z * 6f));
            group.probePositions = positions.ToArray();
            EditorUtility.SetDirty(group);
        }

        /// <summary>
        /// Keeps the bake affordable: the invisible shadow-only "Light-Blocking" boxes (370 m each) still block light but
        /// take light probes instead of lightmap space; the board, its frame and the table, and the front window wall get
        /// a denser lightmap than the rest of the room.
        /// </summary>
        static int CutBakeCost(ArenaBoard board)
        {
            var dense = new HashSet<Transform>();
            var squares = board.squares != null && board.squares.Length > 0 && board.squares[0] != null ? board.squares[0].parent : null;
            if (squares != null) dense.Add(squares);
            foreach (Transform child in board.transform)
                if (child.name.StartsWith("Frame") || child.name == "Chess Table") dense.Add(child);
            var table = board.transform.Find("Classroom/Chess Table");
            if (table != null) dense.Add(table);

            float windowBand = ClassroomBlockout.M(5f) - ClassroomBlockout.M(0.6f);
            int cut = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var so = new SerializedObject(r);
                var scale = so.FindProperty("m_ScaleInLightmap");
                var receive = so.FindProperty("m_ReceiveGI");
                if (r.name.StartsWith("Light-Blocking"))
                {
                    receive.intValue = 2;   // light probes: no lightmap UV space, still contributes (blocks light)
                    cut++;
                }
                else
                {
                    bool isDense = false;
                    for (var p = r.transform; p != null && !isDense; p = p.parent) isDense = dense.Contains(p);
                    // Wholly inside the front window wall's strip (+Z: its openings, frames and arches); the floor, ceiling
                    // and side walls also reach it but span the whole room, so they stay at the room's density.
                    bool window = r.bounds.min.z > windowBand;
                    scale.floatValue = isDense ? BoardScaleInLightmap : window ? WindowScaleInLightmap : 1f;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return cut;
        }

        /// <summary>This scene's own lighting settings (the shared one stays as it is): few samples, big texels.</summary>
        static LightingSettings BakeSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
            if (s == null)
            {
                s = new LightingSettings { name = "Classroom_Area_Lightmap" };
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                AssetDatabase.CreateAsset(s, SettingsPath);
            }
            s.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            s.bakedGI = true;
            s.realtimeGI = false;
            s.autoGenerate = false;
            s.lightmapResolution = RoomTexelsPerUnit;
            s.lightmapMaxSize = 2048;   // the 360 m floor at 4 texels/unit needs ~1460 texels: 1024 would shrink it
            s.directSampleCount = 64;
            s.indirectSampleCount = 128;
            s.environmentSampleCount = 64;
            s.maxBounces = 2;
            s.ao = false;
            s.directionalityMode = LightmapsMode.NonDirectional;
            s.lightmapCompression = LightmapCompression.None;
            EditorUtility.SetDirty(s);
            AssetDatabase.SaveAssets();
            return s;
        }
    }
}
