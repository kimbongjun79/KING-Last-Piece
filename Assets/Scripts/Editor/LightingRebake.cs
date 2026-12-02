using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// KING ▸ Setup ▸ Rebake Normal Mode Lighting: refreshes the piece materials (LookPass.RealisticPieces), applies the
    /// hall's current light (HallAmbience), bakes NormalMode's lightmaps (see <see cref="Configure"/>), then rebakes the
    /// board reflection probes (LookPass). A marker file in Temp runs it once on the next
    /// script reload, so a request from outside the editor is carried out as soon as it recompiles.
    /// NormalMode bakes with its own lighting settings in Subtractive mode: the moon (a mixed light) is baked into the
    /// board's lightmap, so the polished squares take its light and the pieces' shadows but never its highlight (a white
    /// blot wherever the camera faces the moon); the realtime lights (rim, gems) keep their highlights on the board.
    /// </summary>
    [InitializeOnLoad]
    static class LightingRebake
    {
        const string Marker = "Temp/KLP_RebakeLighting";
        const string NormalScene = "Assets/Scenes/NormalMode.unity";
        const string SharedSettings = "Assets/Settings/URP Lighting/URP_Lightmap_Baked.lighting";
        const string NormalSettings = "Assets/Settings/URP Lighting/NormalMode.lighting";

        /// <summary>The marker asked for the classroom too: it bakes once the hall is done (one bake at a time).</summary>
        static bool thenClassroom;

        static LightingRebake()
        {
            if (!File.Exists(Marker)) return;
            thenClassroom = File.ReadAllText(Marker).Contains("classroom");
            File.Delete(Marker);
            EditorApplication.delayCall += Run;
        }

        [MenuItem("KING/Setup/Rebake Normal Mode Lighting")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Lightmapping.isRunning)
            {
                Debug.LogWarning("[LightingRebake] Not now (play mode or a bake is already running).");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // The pieces' marble (roughness-driven polish) first: the board's reflection capture sees them.
            LookPass.RealisticPieces();
            var scene = EditorSceneManager.OpenScene(NormalScene, OpenSceneMode.Single);
            var hall = Object.FindFirstObjectByType<HallAmbience>();
            if (hall != null) hall.Apply();
            if (!AssetDatabase.LoadAssetAtPath<LightingSettings>(NormalSettings) && !AssetDatabase.CopyAsset(SharedSettings, NormalSettings))
            {
                Debug.LogError($"[LightingRebake] Could not create {NormalSettings}.");
                return;
            }
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(NormalSettings);
            Configure(settings);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
            Lightmapping.lightingSettings = settings;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Lightmapping.bakeCompleted += OnBaked;
            if (!Lightmapping.BakeAsync())
            {
                Lightmapping.bakeCompleted -= OnBaked;
                Debug.LogError("[LightingRebake] Could not start the lightmap bake.");
                return;
            }
            Debug.Log("[LightingRebake] Baking NormalMode lightmaps…");
        }

        /// <summary>
        /// The hall's bake [제안 - 개발 기본값]: Subtractive (see above); 2048 px atlases at 50 texels per unit (fewer, larger
        /// lightmaps: fewer seams and finer contact shading under the pieces' bases) and ambient occlusion out to 1 m, so
        /// the board's frame, the towers' feet and the floor's corners darken like real stone does.
        /// </summary>
        public static void Configure(LightingSettings settings)
        {
            settings.mixedBakeMode = MixedLightingMode.Subtractive;
            settings.lightmapMaxSize = 2048;
            settings.lightmapResolution = 50f;
            settings.ao = true;
            settings.aoMaxDistance = 1f;
        }

        static void OnBaked()
        {
            Lightmapping.bakeCompleted -= OnBaked;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[LightingRebake] Lightmaps baked. Rebaking the board reflection probes…");
            LookPass.PolishBoardReflections();
            if (!thenClassroom) return;
            thenClassroom = false;
            Debug.Log("[LightingRebake] Hall done. Baking the 무쌍 classroom next…");
            ClassroomAreaLights.RunFromMenu();
        }
    }
}
