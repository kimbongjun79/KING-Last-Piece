using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// KING ▸ Setup ▸ Apply Look Pass To Scenes: writes the look pass into the scenes themselves, so the scene view
    /// shows what the game shows —
    /// · the board squares each take a different tile of the Tiles074 marble texture (18 light and 18 dark tile
    ///   materials, each square turned a random quarter as well), in every scene;
    /// · Normal mode: the gem towers in place of the stone pillars;
    /// · Endless mode: the papered walls, the score sheet and pen, the filing cabinet and the LED panels.
    /// Runs once by itself after it is first compiled (then only from the menu). Generated materials and meshes are
    /// saved under Assets/Materials/Baked/Look.
    /// </summary>
    [InitializeOnLoad]
    public static class LookPass
    {
        // 2: the new models' embedded textures are extracted first, and their objects rebuilt with them.
        // 3: marble is not metal — the piece materials lose their metallic sheen (the King looked black).
        // 4: the chess clock moves a little further out from the board.
        // 5: placed against the 8×8 board (a play session can leave the static board size at 12), props rebuilt there.
        // 6: the dark hall's light in NormalMode (HallAmbience + its post-processing profile).
        // 7: the gem towers rebuilt with glowing gems (emission map), no crown lights.
        // 8: the board's polished marble gets a scene-specific baked reflection cubemap.
        // 9: moonlight replaces the hall hotspot, the reflection probes dim, and distance fog frames the arena.
        // 10: brighter moonlit pieces and red gem spill; sunset and glowing rectangular fixtures in the classroom.
        // 11: tune the cool fill hues in the baked hall and refresh its reflection capture.
        const int Version = 11;
        static readonly string[] NewModels =
        {
            "Black_Gothic_Gem_Tower_v01_with VARCO", "Metal_Filing_Cabinet_v01_with VARCO",
            "Rectangular_Light_Panel_v01_with VARCO", "Silver_Ballpoint_Pen_v01_with VARCO",
        };
        /// <summary>Objects made from the new models (rebuilt on every pass so they pick up the textures).</summary>
        static readonly string[] Rebuilt = { "Gem Tower", "Props", "Score Sheet", "Metal_Filing_Cabinet_v01", "LED Panels" };
        const string PrefKey = "KLP.LookPass.Version";
        const string Dir = "Assets/Materials/Baked/Look";
        const string TileDir = "Assets/Materials/Baked/Tiles";
        const string LightBase = "Assets/Materials/Baked/KLP_BDB29E.mat", DarkBase = "Assets/Materials/Baked/KLP_421F19.mat";
        const int Tiles = 6;   // the texture is 6 × 6 marble tiles, its top-left one light

        static readonly string[] Scenes =
        {
            "Assets/Scenes/NormalMode.unity", "Assets/Scenes/EndlessMode.unity",
            "Assets/Scenes/Practice.unity",
        };

        static LookPass()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorPrefs.GetInt(PrefKey, 0) >= Version) return;
                if (ApplyBoardPolish()) EditorPrefs.SetInt(PrefKey, Version);
            };
        }

        [MenuItem("KING/Setup/Apply Look Pass To Scenes")]
        public static void Apply()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string back = EditorSceneManager.GetActiveScene().path;
            BoardSlots.SetSize(8);   // the scenes hold the 8×8 board
            AssetDatabase.Refresh();
            ClassroomBake.EnsureTextures(NewModels);
            // The previous pass's model materials (saved without textures) go; the objects are rebuilt below.
            if (AssetDatabase.IsValidFolder(Dir))
                foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { Dir }))
                    AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            RealisticPieces();   // the White King's greyer white marble and the black pieces' dark marble
            var (lights, darks) = TileMaterials();
            foreach (var path in Scenes)
            {
                if (!File.Exists(path)) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var board = Object.FindFirstObjectByType<ArenaBoard>();
                if (board == null) continue;
                VaryTiles(board, lights, darks);
                var stale = new List<GameObject>();
                foreach (var t in board.GetComponentsInChildren<Transform>(true))
                    if (System.Array.IndexOf(Rebuilt, t.name) >= 0) stale.Add(t.gameObject);
                foreach (var go in stale) if (go != null) Object.DestroyImmediate(go);
                if (path.EndsWith("NormalMode.unity"))
                {
                    WorldBuilder.GemTowers(board.transform);
                    HallLook(board);
                }
                var classroom = board.transform.Find(ClassroomBlockout.RootName);
                if (classroom != null)
                {
                    ClassroomBlockout.Dress(classroom);
                    var fit = classroom.GetComponentInChildren<ChessTableFit>(true);
                    if (fit != null)
                    {
                        // The clock (static: it cannot move in play) and the score sheet stand beside the 무쌍 board
                        // (its squares are the normal mode's size, not the baked 2 m).
                        fit.Fit(MusouDirector.BoardSize * GameManager.TileSizeFor(GameManager.Mode.Endless) * 0.5f);
                        EditorUtility.SetDirty(fit);
                    }
                }
                SaveMeshes();
                WorldBake.SaveMaterials(board.gameObject, Dir);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(back) && File.Exists(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
            Debug.Log("[LookPass] Board tiles, gem towers and the classroom dressing written into the scenes.");
        }

        [MenuItem("KING/Setup/Polish Board Reflections")]
        public static void PolishBoardReflections() => ApplyBoardPolish();

        /// <summary>Refresh lighting and board probes without rebuilding scene props.</summary>
        static bool ApplyBoardPolish()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            string back = EditorSceneManager.GetActiveScene().path;
            BoardSlots.SetSize(8);
            var (lights, darks) = TileMaterials();
            if (lights.Count == 0 || darks.Count == 0) return false;
            const string probeDir = "Assets/Materials/Baked/Reflections";
            Directory.CreateDirectory(probeDir);
            AssetDatabase.Refresh();
            foreach (string path in Scenes)
            {
                if (!File.Exists(path)) continue;
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var board = Object.FindFirstObjectByType<ArenaBoard>();
                if (board == null) return false;
                if (path.EndsWith("NormalMode.unity")) HallLook(board);
                if (path.EndsWith("EndlessMode.unity")) continue;   // its light, lightmaps and probe: ClassroomAreaLights
                string cubePath = $"{probeDir}/{Path.GetFileNameWithoutExtension(path)}.exr";
                if (!BakeBoardProbe(board, cubePath, path.EndsWith("EndlessMode.unity"))) return false;
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            if (!string.IsNullOrEmpty(back) && File.Exists(back)) EditorSceneManager.OpenScene(back, OpenSceneMode.Single);
            Debug.Log("[LookPass] Scene lighting, polished tile materials and reflection probes saved.");
            return true;
        }

        internal static bool BakeBoardProbe(ArenaBoard board, string cubePath, bool endless)
        {
            var root = board.transform.Find("Board Reflection Probe");
            if (root == null)
            {
                root = new GameObject("Board Reflection Probe").transform;
                root.SetParent(board.transform, false);
            }
            root.localPosition = new Vector3(0f, 2f, 0f);
            var probe = root.GetComponent<ReflectionProbe>();
            if (probe == null) probe = root.gameObject.AddComponent<ReflectionProbe>();
            float half = (endless ? MusouDirector.BoardSize : 8) * GameManager.BaseTileSize * 0.5f;   // the baked board (refitted at runtime)
            probe.size = new Vector3(half * 2f + 2f, 8f, half * 2f + 2f);
            probe.blendDistance = 0.5f;
            probe.boxProjection = true;
            // The hall's polished board shows the probe sharply (512), the classroom's 256 [제안 - 개발 기본값].
            probe.resolution = endless ? 256 : 512;
            probe.hdr = true;
            probe.intensity = endless ? 1f : 0.42f;   // the classroom's play-time strength comes from ClassroomAmbience.boardSheen
            probe.importance = 2;
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
            var king = GameObject.Find("WhiteKing");
            bool kingActive = king != null && king.activeSelf;
            // The lights' highlights on the board and its frame must not be imprinted: the board reflects this probe, so a
            // baked highlight comes back as a fixed white blot on the squares wherever the camera stands.
            var dulled = new List<Material>();
            foreach (var r in board.GetComponentsInChildren<Renderer>(true))
            {
                bool floor = (r.transform.parent != null && r.transform.parent.name == "Squares") || r.name.StartsWith("Frame ") || r.name == "Hall Floor";
                if (!floor) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_SpecularHighlights") || m.IsKeywordEnabled("_SPECULARHIGHLIGHTS_OFF") || dulled.Contains(m)) continue;
                    m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                    dulled.Add(m);
                }
            }
            try
            {
                // The King is animated; do not imprint a stationary ghost into the static environment.
                if (king != null) king.SetActive(false);
                if (!Lightmapping.BakeReflectionProbe(probe, cubePath))
                {
                    Debug.LogError($"[LookPass] Could not bake {cubePath}");
                    return false;
                }
            }
            finally
            {
                if (king != null) king.SetActive(kingActive);
                foreach (var m in dulled) m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }
            var importer = AssetImporter.GetAtPath(cubePath) as TextureImporter;
            if (importer != null && (importer.textureShape != TextureImporterShape.TextureCube || importer.sRGBTexture))
            {
                importer.textureShape = TextureImporterShape.TextureCube;
                importer.sRGBTexture = false;   // HDR EXR radiance is already linear.
                importer.SaveAndReimport();
            }
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(cubePath);
            if (cube == null)
            {
                Debug.LogError($"[LookPass] Reflection bake is not a cubemap: {cubePath}");
                return false;
            }
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom;
            probe.customBakedTexture = cube;
            EditorUtility.SetDirty(probe);
            return true;
        }

        /// <summary>
        /// Puts a marble set (Assets/Textures/&lt;name&gt;_2K-JPG: colour, normal and roughness maps) on a piece material.
        /// The smoothness follows the scan's roughness (veins and pores duller than the polished stone around them) through
        /// a generated metallic-smoothness map, instead of one flat smoothness over the whole piece.
        /// </summary>
        /// <param name="openGLNormal">Use the set's OpenGL normal map (Unity's convention) instead of the DirectX one.</param>
        /// <param name="tint">Base colour over the marble (white when not given).</param>
        static void Marble(string path, string name, bool openGLNormal = false, Color? tint = null)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{name}_2K-JPG/{name}_2K-JPG_Color.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{name}_2K-JPG/{name}_2K-JPG_Normal{(openGLNormal ? "GL" : "DX")}.jpg");
            if (m == null || color == null) return;
            m.SetTexture("_BaseMap", color);
            m.SetTexture("_MainTex", color);
            m.SetColor("_BaseColor", tint ?? Color.white);
            m.SetFloat("_Metallic", 0f);
            var gloss = PolishMap(name);
            if (gloss != null)
            {
                // URP Lit: smoothness = the map's alpha × _Smoothness, metallic = its red (0: marble is not metal).
                m.SetTexture("_MetallicGlossMap", gloss);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                m.SetFloat("_Smoothness", 1f);
            }
            else m.SetFloat("_Smoothness", 0.55f);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(m);
        }

        /// <summary>Polished-stone smoothness range the roughness scan is remapped into [제안 - 개발 기본값].</summary>
        const float PolishMin = 0.5f, PolishMax = 0.9f;

        /// <summary>
        /// The set's metallic-smoothness map (black RGB, alpha = smoothness), made once from its roughness scan:
        /// smoothness = lerp(<see cref="PolishMin"/>, <see cref="PolishMax"/>, 1 − roughness). Null when the set has no scan.
        /// </summary>
        static Texture2D PolishMap(string name)
        {
            string dir = $"Assets/Textures/{name}_2K-JPG";
            string src = $"{dir}/{name}_2K-JPG_Roughness.jpg", dst = $"{dir}/{name}_2K-JPG_Polish.png";
            if (!File.Exists(dst))
            {
                if (!File.Exists(src)) return null;
                var rough = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (!rough.LoadImage(File.ReadAllBytes(src))) return null;
                var px = rough.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    float s = Mathf.Lerp(PolishMin, PolishMax, 1f - px[i].r / 255f);
                    px[i] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(s * 255f));
                }
                var map = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, false, true);
                map.SetPixels32(px);
                File.WriteAllBytes(dst, map.EncodeToPNG());
                Object.DestroyImmediate(rough);
                Object.DestroyImmediate(map);
                AssetDatabase.ImportAsset(dst);
                if (AssetImporter.GetAtPath(dst) is TextureImporter importer)
                {
                    importer.sRGBTexture = false;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        /// <summary>
        /// KING ▸ Setup ▸ Realistic Piece Materials: the white and black piece materials only (the marble scans with the
        /// roughness-driven polish), without rebuilding the scenes. Shared by both modes.
        /// </summary>
        [MenuItem("KING/Setup/Realistic Piece Materials")]
        public static void RealisticPieces()
        {
            Marble("Assets/Materials/Baked/KLP_material_0.mat", "Marble021", openGLNormal: true, tint: new Color(0.8f, 0.8f, 0.82f));
            foreach (var guid in AssetDatabase.FindAssets("KLP_Black_Plastic t:Material", new[] { "Assets/Materials/Baked" }))
                Marble(AssetDatabase.GUIDToAssetPath(guid), "Marble006");
            AssetDatabase.SaveAssets();
            Debug.Log("[LookPass] Piece materials: marble scans with roughness-driven polish.");
        }

        /// <summary>One material per tile of the texture, by colour (the light / dark square materials as templates).</summary>
        static (List<Material> lights, List<Material> darks) TileMaterials()
        {
            var lights = new List<Material>();
            var darks = new List<Material>();
            var lightBase = AssetDatabase.LoadAssetAtPath<Material>(LightBase);
            var darkBase = AssetDatabase.LoadAssetAtPath<Material>(DarkBase);
            if (lightBase == null || darkBase == null) return (lights, darks);
            Directory.CreateDirectory(TileDir);
            float s = 1f / Tiles;
            for (int c = 0; c < Tiles; c++)
            for (int r = 0; r < Tiles; r++)
            {
                // UV rows count from the bottom; the top-left tile (column 0, row 5) is light.
                bool light = (c + r) % 2 == 1;
                string path = $"{TileDir}/Tile {(light ? "Light" : "Dark")} {c}{r}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(light ? lightBase : darkBase);
                    AssetDatabase.CreateAsset(m, path);
                }
                else m.CopyPropertiesFromMaterial(light ? lightBase : darkBase);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", light ? 0.70f : 0.68f);
                m.SetFloat("_SpecularHighlights", 1f);
                m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
                m.SetFloat("_BumpScale", 0.7f);
                foreach (var prop in new[] { "_BaseMap", "_MainTex" })
                {
                    m.SetTextureScale(prop, new Vector2(s, s));
                    m.SetTextureOffset(prop, new Vector2(c * s, r * s));
                }
                EditorUtility.SetDirty(m);
                (light ? lights : darks).Add(m);
            }
            return (lights, darks);
        }

        /// <summary>Every square shows its own tile (no two neighbours alike where avoidable), turned a random quarter.</summary>
        static void VaryTiles(ArenaBoard board, List<Material> lights, List<Material> darks)
        {
            if (lights.Count == 0 || darks.Count == 0) return;
            var rng = new System.Random(64);
            var holder = board.squares[0] != null ? board.squares[0].parent : null;
            if (holder == null) return;
            var used = new Dictionary<Vector2Int, Material>();
            foreach (Transform sq in holder)
            {
                var r = sq.GetComponent<Renderer>();
                if (r == null) continue;
                var cell = new Vector2Int(Mathf.RoundToInt(sq.localPosition.x / GameManager.BaseTileSize), Mathf.RoundToInt(sq.localPosition.z / GameManager.BaseTileSize));
                bool light = r.sharedMaterial != null && (lights.Contains(r.sharedMaterial) || r.sharedMaterial.name.Contains("BDB29E"));
                var pool = light ? lights : darks;
                Material pick = null;
                for (int tries = 0; tries < 8; tries++)
                {
                    pick = pool[rng.Next(pool.Count)];
                    bool clash = false;
                    foreach (var d in new[] { new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1) })
                        if (used.TryGetValue(cell + d, out var other) && other == pick) clash = true;
                    if (!clash) break;
                }
                used[cell] = pick;
                r.sharedMaterial = pick;
                sq.localRotation = Quaternion.Euler(0f, 90f * rng.Next(4), 0f);
            }
        }

        const string ClassroomDiffuserPath = "Assets/Materials/Baked/Look/ClassroomFixtureDiffuser.mat";

        internal static Material ClassroomDiffuser()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(ClassroomDiffuserPath);
            if (material != null) return material;
            Directory.CreateDirectory(Dir);
            material = new Material(MaterialLib.Emissive(new Color(0.86f, 0.94f, 1f), 3.5f))
            {
                name = "ClassroomFixtureDiffuser"
            };
            AssetDatabase.CreateAsset(material, ClassroomDiffuserPath);
            return material;
        }

        const string HallProfilePath = "Assets/Settings/HallLook.asset";

        /// <summary>
        /// The dark hall's light on the arena, with its post-processing saved as a profile asset. The scene's HallAmbience
        /// and the profile keep the values set in the inspector: new defaults reach them through HallAmbience's look version,
        /// not by rebuilding them here.
        /// </summary>
        static void HallLook(ArenaBoard board)
        {
            var profile = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.VolumeProfile>(HallProfilePath);
            bool created = profile == null;
            if (created)
            {
                profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                AssetDatabase.CreateAsset(profile, HallProfilePath);
            }
            profile.components.RemoveAll(c => c == null);
            if (created || profile.components.Count == 0) HallAmbience.Fill(profile);
            // The overrides live inside the profile asset (otherwise they are lost on save).
            foreach (var c in profile.components)
                if (!AssetDatabase.Contains(c))
                {
                    c.name = c.GetType().Name;
                    AssetDatabase.AddObjectToAsset(c, profile);
                }
            EditorUtility.SetDirty(profile);
            var hall = board.GetComponent<HallAmbience>();
            if (hall == null) hall = board.gameObject.AddComponent<HallAmbience>();
            if (hall.profile == null) hall.profile = profile;
            hall.Apply();
            EditorUtility.SetDirty(hall);
        }

        /// <summary>The wallpapered wall meshes become assets (the scene can't keep meshes made in memory).</summary>
        static void SaveMeshes()
        {
            Directory.CreateDirectory(Dir);
            int i = 0;
            foreach (var mesh in ClassroomBlockout.WallpaperMeshes)
            {
                if (mesh == null || AssetDatabase.Contains(mesh)) continue;
                AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath($"{Dir}/Wallpapered Box {i++}.asset"));
            }
        }
    }
}
