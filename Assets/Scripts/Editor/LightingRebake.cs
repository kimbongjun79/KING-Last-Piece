using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// KING ▸ Setup ▸ Rebake Normal Mode Lighting: applies the hall's current light (HallAmbience), bakes NormalMode's
    /// lightmaps, then rebakes the board reflection probes (LookPass). A marker file in Temp runs it once on the next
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

        static LightingRebake()
        {
            if (!File.Exists(Marker)) return;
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
            var scene = EditorSceneManager.OpenScene(NormalScene, OpenSceneMode.Single);
            var hall = Object.FindFirstObjectByType<HallAmbience>();
            if (hall != null) hall.Apply();
            if (!AssetDatabase.LoadAssetAtPath<LightingSettings>(NormalSettings) && !AssetDatabase.CopyAsset(SharedSettings, NormalSettings))
            {
                Debug.LogError($"[LightingRebake] Could not create {NormalSettings}.");
                return;
            }
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(NormalSettings);
            settings.mixedBakeMode = MixedLightingMode.Subtractive;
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

        static void OnBaked()
        {
            Lightmapping.bakeCompleted -= OnBaked;
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            Debug.Log("[LightingRebake] Lightmaps baked. Rebaking the board reflection probes…");
            LookPass.PolishBoardReflections();
        }
    }
}
