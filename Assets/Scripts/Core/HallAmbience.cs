using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KingLastPiece
{
    /// <summary>
    /// Cool moonlight and a low rim light reveal both armies; the rim grazes the board so it lights the pieces, not a pool on
    /// the squares. Red lights in front of the gem towers light their faces and reach the outer squares; blue-gray distance
    /// fog starts beyond the towers so they keep their shading.
    /// Added by the look pass (so the scene view shows it) and applied again at start. The scene stores these values: a
    /// newer <see cref="LookVersion"/> rewrites them (and the look profile) once, after which the inspector is in charge.
    /// </summary>
    [ExecuteAlways]
    public class HallAmbience : MonoBehaviour
    {
        [Header("달빛 (주 조명 · 부드러운 그림자 · 판과 타워에는 KING ▸ Setup ▸ Rebake 후 반영)")]
        [Tooltip("달빛 색. 판·기물·타워 전체에 닿는 주 조명의 색입니다.")]
        public Color moonColor = new Color(0.52f, 0.66f, 1f);
        [Tooltip("달빛 세기. 판 전체 밝기와 기물 그림자의 진하기가 함께 바뀝니다.")]
        public float moonIntensity = 1.8f;
        [Tooltip("달빛 그림자의 진하기 (0 = 그림자 없음, 1 = 가장 진함).")]
        [Range(0f, 1f)] public float moonShadowStrength = 0.5f;

        [Header("림 라이트 (흑색 진영 뒤쪽 · 차가운 빛 · 그림자 없음)")]
        [Tooltip("림 라이트 색. 판 먼 쪽 기물의 앞면을 비추는 차가운 빛입니다.")]
        public Color rimColor = new Color(0.60f, 0.74f, 0.97f);
        [Tooltip("림 라이트 세기.")]
        public float rimIntensity = 120f;
        [Tooltip("림 라이트가 서 있는 위치. 낮게 두면 판을 스치듯 비춥니다.")]
        public Vector3 rimPosition = new Vector3(0f, 3.6f, 19f);
        [Tooltip("림 라이트가 겨누는 지점 (기물 높이쯤).")]
        public Vector3 rimTarget = new Vector3(0f, 2.2f, 0f);
        [Tooltip("림 라이트가 퍼지는 전체 각도.")]
        [Range(30f, 170f)] public float rimSpotAngle = 95f;
        [Tooltip("림 라이트가 처음 세기 그대로 닿는 안쪽 각도. 전체 각도에 가까울수록 가장자리까지 고르게 밝습니다.")]
        [Range(10f, 170f)] public float rimInnerAngle = 50f;

        [Header("킹 조명 (킹과 주변 기물의 은은한 후광)")]
        [Tooltip("킹 조명 색.")]
        public Color kingColor = new Color(0.75f, 0.86f, 1f);
        [Tooltip("킹 조명 세기. 킹을 따라다니며 킹과 가까운 기물을 은은하게 밝힙니다.")]
        public float kingIntensity = 0.6f;
        [Tooltip("킹 조명이 닿는 거리.")]
        public float kingRange = 5.5f;
        [Tooltip("킹 조명이 킹 위로 떠 있는 높이.")]
        public float kingHeight = 2.6f;

        [Header("젬 타워 조명 (판 가장자리의 붉은 빛)")]
        [Tooltip("젬 타워 보석 조명 색.")]
        public Color gemColor = new Color(1f, 0.1f, 0.12f);
        [Tooltip("젬 타워 조명 세기.")]
        public float gemIntensity = 4f;
        [Tooltip("젬 타워 조명이 닿는 거리. 타워를 멀리 두면 같이 늘려야 붉은 빛이 판 가장자리까지 닿습니다.")]
        public float gemRange = 13f;
        [Tooltip("젬 타워 조명의 높이 (타워 바닥 기준).")]
        public float gemHeight = 4.5f;
        [Tooltip("판 중심에서 젬 타워까지의 거리 (처음 지어진 위치는 15).")]
        public float towerRadius = 19f;
        [Tooltip("젬 타워 조명이 타워 앞(판 쪽)으로 나와 있는 거리. 타워 안에 있으면 타워 자체를 비추지 못합니다.")]
        public float gemForward = 2.2f;

        [Header("바닥에 비치는 빛 (0 = 없음, 1 = 기물에 닿는 만큼)")]
        [Tooltip("림 라이트가 판에 비치는 양. 판 먼 쪽 절반의 은은한 푸른 달빛입니다.")]
        [Range(0f, 1f)] public float rimOnFloor = 0.6f;
        [Tooltip("킹 조명이 바닥에 비치는 양. 0이면 킹 발밑에 빛 웅덩이가 생기지 않습니다.")]
        [Range(0f, 1f)] public float kingOnFloor = 0f;
        [Tooltip("젬 타워 조명이 바닥에 비치는 양. 판 가장자리와 홀 바닥의 붉은 번짐입니다.")]
        [Range(0f, 1f)] public float gemOnFloor = 0.6f;

        [Header("체스판 광택")]
        [Tooltip("대리석 칸의 매끈함 (0 = 종이처럼 무광, 1 = 거울). 높을수록 달빛 반짝임이 또렷하고 주변이 선명하게 비칩니다.")]
        [Range(0f, 1f)] public float boardSmoothness = 0.85f;
        [Tooltip("판이 주변(하늘·탑·기물)을 비추는 반사의 세기. 낮으면 종이처럼 보입니다.")]
        [Range(0f, 2f)] public float boardReflection = 1f;

        [Header("킹 디테일 (킹에게만 닿는 조명)")]
        [Tooltip("키 라이트 색. 카메라 쪽 위·옆에서 킹의 조각 굴곡과 왕관을 살립니다.")]
        public Color kingKeyColor = new Color(1f, 0.96f, 0.9f);
        [Tooltip("키 라이트 세기. 킹이 너무 밝으면 먼저 이 값을 낮추세요.")]
        public float kingKeyIntensity = 3.5f;
        [Tooltip("킹 림 라이트 색. 카메라 반대편에서 킹의 윤곽을 그리는 가는 역광입니다.")]
        public Color kingRimColor = new Color(0.72f, 0.84f, 1f);
        [Tooltip("킹 림 라이트 세기.")]
        public float kingRimIntensity = 10f;

        [Header("적 림 라이트 (흑기물에게만 닿는 조명)")]
        [Tooltip("적 림 라이트 색. 카메라 반대편 먼 곳에서 흑기물 윤곽을 그리는 차가운 역광입니다.")]
        public Color enemyRimColor = new Color(0.62f, 0.66f, 0.92f);
        [Tooltip("적 림 라이트 세기. 흑기물이 킹보다 밝아 보이지 않게 유지하세요.")]
        public float enemyRimIntensity = 21f;

        [Header("젬 타워 외관과 홀 공기")]
        [Tooltip("타워 돌 색의 밝기 (1 = 텍스처 그대로).")]
        public float towerBrightness = 1.45f;
        [Tooltip("타워 보석의 발광 세기.")]
        public float gemGlow = 6f;
        [Tooltip("보석 발광이 맥동하는 폭 (0 = 맥동 없음).")]
        [Range(0f, 1f)] public float gemPulse = 0.3f;
        [Tooltip("보석 발광이 맥동하는 속도.")]
        public float gemPulseSpeed = 1.4f;
        [Tooltip("판 위를 떠다니는 먼지 양 (0 = 끔, 1 = 기본).")]
        [Range(0f, 2f)] public float dustAmount = 1f;
        [Tooltip("판 바깥 홀 바닥에 깔리는 안개 색 (알파 = 농도). 체스판 위에는 올라오지 않습니다.")]
        public Color groundFogColor = new Color(0.55f, 0.6f, 0.72f, 0.32f);
        [Tooltip("바닥 안개 양 (0 = 끔, 1 = 기본).")]
        [Range(0f, 2f)] public float groundFogAmount = 1f;
        [Tooltip("판 가장자리에서 안개가 짙어지기 시작하는 곳까지 비워 두는 거리.")]
        public float groundFogMargin = 1.2f;

        [Header("밤하늘 (스카이박스 · 그라데이션 · 별 · 달)")]
        [Tooltip("하늘의 달 방향. 0 = 흑색 진영 쪽(+Z), 값만큼 수평으로 돕니다. 달빛(주 조명)도 이 방향에서 들어옵니다.")]
        public float moonSkyYaw = 0f;
        [Tooltip("하늘의 달 높이 (지평선 위 각도). 달빛(주 조명)도 이 높이에서 들어옵니다. 낮을수록 달이 화면에 잘 보이지만, 그림자가 길어지고 바닥은 어두워집니다.")]
        public float moonSkyElevation = 11f;
        [Tooltip("하늘의 달 크기 (원반 반지름, 도). 실제 달은 0.25입니다.")]
        public float moonSkySize = 3.3f;
        [Tooltip("하늘의 달 색 (HDR). 1보다 크면 블룸으로 빛납니다.")]
        [ColorUsage(false, true)] public Color moonSkyColor = new Color(2.2f, 2.35f, 2.65f);
        [Tooltip("달무리 색 (HDR).")]
        [ColorUsage(false, true)] public Color moonHaloColor = new Color(0.36f, 0.44f, 0.62f);
        [Tooltip("달무리가 퍼지는 범위 (도).")]
        public float moonHaloSize = 9f;
        [Tooltip("하늘 꼭대기 색. 지평선 색은 아래 '안개 색'을 그대로 씁니다.")]
        public Color skyZenith = new Color(0.01f, 0.015f, 0.04f);
        [Tooltip("별의 양.")]
        [Range(0f, 1f)] public float starDensity = 0.55f;
        [Tooltip("별의 밝기.")]
        public float starBrightness = 2.2f;
        [Tooltip("별이 반짝이는 속도.")]
        public float starTwinkle = 2.5f;

        [Header("홀 전체")]
        [Tooltip("환경광. 모든 면에 고르게 깔리는 기본 밝기입니다. 바꾼 뒤 라이트맵을 다시 구워야 판·타워에도 반영됩니다.")]
        public Color ambient = new Color(0.54f, 0.56f, 0.66f);
        [Tooltip("거리 안개 색. 밤하늘 지평선 색과 카메라 배경색으로도 쓰입니다.")]
        public Color fog = new Color(0.07f, 0.09f, 0.14f);
        [Tooltip("거리 안개가 시작되는 거리.")]
        public float fogStart = 34f;
        [Tooltip("거리 안개가 완전히 덮는 거리.")]
        public float fogEnd = 78f;
        [Tooltip("홀 후보정 프로필 (블룸, 비네트, 색 보정, 피사계 심도, 필름 그레인). 없으면 실행 중에 만들어집니다.")]
        public VolumeProfile profile;

        [SerializeField, HideInInspector] int lookVersion;
        /// <summary>Bump to push new default values into scenes that already store older ones.</summary>
        const int LookVersion = 23;

        /// <summary>Toward the moon in the sky (world space); the moonlight shines from there.</summary>
        Vector3 MoonDirection => Quaternion.Euler(-moonSkyElevation, moonSkyYaw, 0f) * Vector3.forward;

        Light king, kingKey, kingRim, enemyRim;
        PlayerController markedKing;
        readonly System.Collections.Generic.HashSet<EnemyBase> markedEnemies = new System.Collections.Generic.HashSet<EnemyBase>();
        readonly System.Collections.Generic.List<Renderer> towerRenderers = new System.Collections.Generic.List<Renderer>();
        static MaterialPropertyBlock towerBlock;
        static Material dustMaterial, fogMaterial;
        static Mesh fogQuad;
        static Material skyMaterial;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionColorId = Shader.PropertyToID("_EmissionColor");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static MaterialPropertyBlock squareBlock;

        /// <summary>Rendering layers: everything is on Default; the board, its frame and the hall floor are moved onto their
        /// own layer, the King gets a layer of his own for the lights that shape only him, and so do the black pieces.</summary>
        const uint ObjectLayer = 1u, FloorLayer = 1u << 2, KingLayer = 1u << 3, EnemyLayer = 1u << 4;

        /// <summary>Takes this version's values (once per bump), overwriting what the scene stored.</summary>
        void Migrate()
        {
            if (lookVersion >= LookVersion) return;
            int from = lookVersion;
            lookVersion = LookVersion;
            if (from < 2) MigrateTo2();
            // Version 3: a dimmer King light that never pools at his feet, a brighter hall ambient.
            // Version 4: film grain, cooler white balance, faint chromatic aberration, depth of field pushed past the towers
            // (look profile only; the new fields come with their defaults).
            kingIntensity = 1.2f;
            kingOnFloor = 0f;
            ambient = new Color(0.48f, 0.50f, 0.60f);
            // Version 5: a softer key light on the King, a little more hall ambient.
            kingKeyIntensity = 8f;
            ambient = new Color(0.54f, 0.56f, 0.66f);
            // Version 6: the gem towers stand farther out (fog and the gems' reach follow them); a rim light for the black pieces.
            gemRange = 13f;
            towerRadius = 19f;
            fogStart = 34f;
            fogEnd = 78f;
            // Version 7: a lower, smaller (0.6×), bluer moon in the sky, and more of the rim's cold moonlight on the board.
            moonSkyElevation = 11f;
            moonSkySize = 3.3f;
            moonSkyColor = new Color(1.5f, 2.2f, 3.5f);
            moonHaloColor = new Color(0.22f, 0.42f, 1f);
            rimOnFloor = 0.6f;
            // Version 8: stronger moonlight.
            moonIntensity = 1.8f;
            // Version 9: a bluer moon in the sky (a blue-heavy tint, kept below where the tonemapper bleaches it white).
            moonSkyColor = new Color(0.55f, 1.15f, 2.6f);
            moonHaloColor = new Color(0.12f, 0.3f, 1f);
            // Version 10: the moon back to white, with only a faint touch of blue.
            moonSkyColor = new Color(2.2f, 2.35f, 2.65f);
            moonHaloColor = new Color(0.36f, 0.44f, 0.62f);
            // Version 11: the rim's moonlight spread evenly over the board (higher, farther, wider, aimed at its middle);
            // a dimmer King.
            rimPosition = new Vector3(0f, 5.5f, 22f);
            rimTarget = new Vector3(0f, 0.5f, -2f);
            rimIntensity = 165f;
            rimSpotAngle = 110f;
            rimInnerAngle = 85f;
            rimOnFloor = 0.75f;
            kingIntensity = 0.9f;
            kingKeyIntensity = 5.5f;
            kingRimIntensity = 16f;
            // The look profile only takes new defaults from the versions that changed it, so its inspector edits stay.
            if (from < 4 && profile != null) Fill(profile);
            // Version 12 (an even floor-only moonlight) is undone by version 13: the rim light's moonlight is back on the board.
            rimOnFloor = 0.75f;
            // Version 14 (test of A + D): the rim back low, aimed at the pieces as before (A) and moved off to the side (D),
            // so its reflection lies across the board instead of in one line toward the camera; a little more moonlight.
            rimPosition = new Vector3(8f, 3.6f, 19f);
            rimTarget = new Vector3(0f, 2.2f, 0f);
            rimSpotAngle = 95f;
            rimInnerAngle = 50f;
            rimIntensity = 145f;
            moonIntensity = 1.95f;
            // Version 15: a dimmer King (his own key, rim and halo lights).
            kingKeyIntensity = 3.5f;
            kingRimIntensity = 10f;
            kingIntensity = 0.6f;
            // Version 16: the side placement (D) is dropped, the rim back behind the black army; stronger moonlight.
            rimPosition = new Vector3(0f, 3.6f, 19f);
            rimIntensity = 160f;
            moonIntensity = 2.1f;
            // Version 17 moved the moonlight to the moon's side of the sky (undone by 18; since then it always follows the sky moon).
            // Version 18: the moonlight / board-reflection experiments (versions 11–17) undone — the moon, the rim light and
            // its floor share are back to version 10; the King's dimmer lights (11, 15) stay.
            moonIntensity = 1.8f;
            rimPosition = new Vector3(0f, 3.6f, 19f);
            rimTarget = new Vector3(0f, 2.2f, 0f);
            rimSpotAngle = 95f;
            rimInnerAngle = 50f;
            rimIntensity = 120f;
            rimOnFloor = 0.6f;
            // Version 19: a glossy board. The squares show the moon's highlight again, so the rim light no longer reaches
            // them (its highlight was the narrow streak); smoother squares and a stronger reflection of the hall.
            rimOnFloor = 0f;
            boardSmoothness = 0.85f;
            boardReflection = 1f;
            // Version 20 / 21: the rim light's streak back on the board (the white blot was a highlight baked into the
            // reflection probe; the bake now leaves the board's highlights out).
            rimOnFloor = 0.6f;
            // Version 22: a bluer moon (the board's marble is warm; the old tint read as plain white on it).
            moonColor = new Color(0.52f, 0.66f, 1f);
            // Version 23: no streak on the board — the rim light no longer reaches the squares (the baked moon lights them).
            rimOnFloor = 0f;
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            if (profile != null) UnityEditor.EditorUtility.SetDirty(profile);
#endif
        }

        void MigrateTo2()
        {
            // Version 2: brighter hall, lower moon, rim light skimming the board, softer King light, tower lights moved
            // out in front of the towers, fog pushed past them.
            moonColor = new Color(0.66f, 0.78f, 1f);
            moonIntensity = 1.55f;
            moonShadowStrength = 0.5f;
            rimIntensity = 120f;
            rimPosition = new Vector3(0f, 3.6f, 19f);
            rimTarget = new Vector3(0f, 2.2f, 0f);
            kingIntensity = 1.6f;
            kingRange = 5.5f;
            kingHeight = 2.6f;
            gemColor = new Color(1f, 0.1f, 0.12f);
            gemIntensity = 4f;
            gemRange = 11f;
            gemHeight = 4.5f;
            gemForward = 2.2f;
            ambient = new Color(0.40f, 0.42f, 0.52f);
            fog = new Color(0.07f, 0.09f, 0.14f);
            fogStart = 30f;
            fogEnd = 70f;
        }

        /// <summary>The hall's light on the arena (added if the scene has none yet).</summary>
        public static HallAmbience Ensure(Transform arena)
        {
            var h = arena.GetComponent<HallAmbience>();
            if (h == null) h = arena.gameObject.AddComponent<HallAmbience>();
            else h.Apply();
            return h;
        }

        void OnEnable() => Apply();

#if UNITY_EDITOR
        /// <summary>An inspector edit shows at once (in edit and play mode). Deferred: objects can't be made or removed during OnValidate.</summary>
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled) Apply();
            };
        }
#endif

        void LateUpdate()
        {
            PulseTowers();
            if (!Application.isPlaying) return;
            var g = GameManager.Instance;
            var player = g != null ? g.Player : null;
            if (player == null) return;
            // The King's light follows him.
            if (king != null) king.transform.position = player.FlatPos + Vector3.up * kingHeight;
            MarkKing(player);
            MarkEnemies(g);
            // Key from the camera's upper side, rim from behind him: both keep their place on screen as the camera turns.
            var cam = g.Rig != null && g.Rig.Cam != null ? g.Rig.Cam : Camera.main;
            if (cam == null) return;
            Vector3 center = player.transform.position + Vector3.up * 1.1f;
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Aim(kingKey, center - fwd * 3f + right * 2.6f + Vector3.up * 2.8f, center);
            Aim(kingRim, center + fwd * 3.2f - right * 1.2f + Vector3.up * 2.2f, center);
            // The black pieces' rim: high, far beyond the King, lighting back toward the camera over the part of the board in view.
            Aim(enemyRim, center + fwd * 11f + Vector3.up * 4.5f, center + fwd * 3f);
        }

        /// <summary>Puts every black piece's renderers on the enemy layer (once per piece, as they arrive).</summary>
        void MarkEnemies(GameManager g)
        {
            markedEnemies.RemoveWhere(e => e == null);
            foreach (var e in g.Enemies)
            {
                if (e == null || !markedEnemies.Add(e)) continue;
                foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= EnemyLayer;
            }
        }

        static void Aim(Light l, Vector3 at, Vector3 target)
        {
            if (l == null) return;
            l.transform.SetPositionAndRotation(at, Quaternion.LookRotation(target - at));
        }

        /// <summary>Puts the King's renderers on his own layer too (once per King), so the key and rim lights reach only him.</summary>
        void MarkKing(PlayerController player)
        {
            if (markedKing == player) return;
            markedKing = player;
            foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.renderingLayerMask |= KingLayer;
        }

        public void Apply()
        {
            Migrate();
            Light moon = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional && moon == null && l.name != "Floor Moonlight") moon = l;
                else if (l.name == "Brazier Light") l.enabled = false;   // the brazier bowls are gone: the gems glow instead
            }
            if (moon != null)
            {
                // The moonlight comes from where the moon stands in the sky.
                moon.transform.rotation = Quaternion.LookRotation(-MoonDirection);
                moon.color = moonColor;
                moon.intensity = moonIntensity;
                moon.shadows = LightShadows.Soft;
                moon.shadowStrength = moonShadowStrength;
                moon.shadowBias = 1f;
                moon.shadowNormalBias = 1.2f;
                RenderSettings.sun = moon;
                // The moon lights everything, the board too: the board, its frame and the hall floor sit on their own layer
                // (so the other lights can choose how much reaches them), and the moon has to include it.
                SetLayers(moon, ObjectLayer | FloorLayer);
#if UNITY_EDITOR
                // Mixed: baked into the static board and hall (no highlight on the polished squares, see LightingRebake),
                // realtime on the pieces. Its colour, strength and angle reach the board after a rebake.
                moon.lightmapBakeType = LightmapBakeType.Mixed;
#endif
            }

            // The former warm stage spotlight made a fluorescent-looking hotspot in the polished marble.
            var oldStage = transform.Find("Stage Light");
            if (oldStage != null)
            {
                if (Application.isPlaying) Destroy(oldStage.gameObject);
                else DestroyImmediate(oldStage.gameObject);
            }

            // Low, nearly level fill from behind the black army: it lights the pieces' faces and only grazes the squares.
            var rim = Child("Rim Light", LightType.Spot);
            rim.transform.position = rimPosition;
            rim.transform.rotation = Quaternion.LookRotation(rimTarget - rimPosition);
            rim.spotAngle = rimSpotAngle;
            rim.innerSpotAngle = Mathf.Min(rimInnerAngle, rimSpotAngle);
            rim.range = 40f;
            rim.color = rimColor;
            rim.intensity = rimIntensity;
            rim.shadows = LightShadows.None;

            king = Child("King Light", LightType.Point);
            king.range = kingRange;
            king.color = kingColor;
            king.intensity = kingIntensity;
            king.shadows = LightShadows.None;

            PlaceTowers();
            GemLights();
            FloorTwin(rim, rimOnFloor);
            FloorTwin(king, kingOnFloor);
            MarkFloor();
            KingLights();
            RemoveFloorMoon();
            TowerLook();
            Dust();
            GroundFog();
            RemoveMoonGlade();
            NightSky();

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = skyMaterial != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                cam.backgroundColor = fog;
                var data = cam.GetComponent<UniversalAdditionalCameraData>();
                if (data != null) data.renderPostProcessing = true;
            }
            Look();
            // Photoreal grade, AA and shadow quality over the hall's look (play mode; normal mode and the training ground).
            if (Application.isPlaying) RealismLook.Use(gameObject, RealismLook.Hall);
        }

        /// <summary>Reuse one light per tower; the short reach catches nearby edges, not the center 15 units away.</summary>
        void GemLights()
        {
            var pillars = transform.Find("Pillars");
            if (pillars == null) return;
            foreach (Transform pillar in pillars)
            {
                var tower = pillar.Find("Gem Tower");
                if (tower == null) continue;
                var t = pillar.Find("Gem Light");
                var light = t != null ? t.GetComponent<Light>() : null;
                if (light == null)
                {
                    light = t != null ? t.gameObject.AddComponent<Light>() : new GameObject("Gem Light").AddComponent<Light>();
                }
                if (light.transform.parent != pillar) light.transform.SetParent(pillar, true);
                // In front of the tower (toward the board), so it lights the tower's own face as well as the outer squares.
                Vector3 toBoard = -new Vector3(tower.position.x, 0f, tower.position.z);
                toBoard = toBoard.sqrMagnitude > 0.01f ? toBoard.normalized : Vector3.zero;
                light.transform.SetPositionAndRotation(tower.position + toBoard * gemForward + Vector3.up * gemHeight, Quaternion.identity);
                light.gameObject.SetActive(true);
                light.enabled = true;
                light.type = LightType.Point;
                light.color = gemColor;
                light.intensity = gemIntensity;
                light.range = gemRange;
                light.shadows = LightShadows.None;
                FloorTwin(light, gemOnFloor);
            }
        }

        /// <summary>Moves each tower's pillar (tower, gem light, beam) out to <see cref="towerRadius"/> along its direction from the centre.</summary>
        void PlaceTowers()
        {
            var pillars = transform.Find("Pillars");
            if (pillars == null) return;
            foreach (Transform pillar in pillars)
            {
                var tower = pillar.Find("Gem Tower");
                if (tower == null) continue;
                Vector3 flat = new Vector3(tower.position.x, 0f, tower.position.z);
                if (flat.sqrMagnitude < 0.01f) continue;
                pillar.position += flat.normalized * (towerRadius - flat.magnitude);
            }
        }

        /// <summary>Removes the even floor-only moonlight a previous look version added (the board gets the rim's moonlight again).</summary>
        void RemoveFloorMoon()
        {
            var t = transform.Find("Floor Moonlight");
            if (t == null) return;
            if (Application.isPlaying) Destroy(t.gameObject); else DestroyImmediate(t.gameObject);
        }

        void KingLights()
        {
            kingKey = Child("King Key", LightType.Spot);
            kingRim = Child("King Rim", LightType.Spot);
            enemyRim = Child("Enemy Rim", LightType.Spot);
            enemyRim.color = enemyRimColor;
            enemyRim.intensity = enemyRimIntensity;
            enemyRim.range = 30f;
            enemyRim.spotAngle = 85f;
            enemyRim.innerSpotAngle = 45f;
            enemyRim.shadows = LightShadows.None;
            SetLayers(enemyRim, EnemyLayer);
            foreach (var (l, c, i) in new[] { (kingKey, kingKeyColor, kingKeyIntensity), (kingRim, kingRimColor, kingRimIntensity) })
            {
                l.color = c;
                l.intensity = i;
                l.range = 10f;
                l.spotAngle = 42f;
                l.innerSpotAngle = 20f;
                l.shadows = LightShadows.None;
                SetLayers(l, KingLayer);
            }
        }

        /// <summary>
        /// Finds the towers' renderers (for the brightness and the gem pulse) and makes them cast no shadow: neither the
        /// realtime one nor, at the next lightmap bake, the moon's baked one on the hall floor. Removes the retired light beams.
        /// </summary>
        void TowerLook()
        {
            towerRenderers.Clear();
            var pillars = transform.Find("Pillars");
            if (pillars == null) return;
            foreach (Transform pillar in pillars)
            {
                // The red beam under the gems read as a pillar of light in front of the tower: gone, also from saved scenes.
                var shaft = pillar.Find("Gem Shaft");
                if (shaft != null)
                {
                    if (Application.isPlaying) Destroy(shaft.gameObject); else DestroyImmediate(shaft.gameObject);
                }
                var tower = pillar.Find("Gem Tower");
                if (tower == null) continue;
                int first = towerRenderers.Count;
                towerRenderers.AddRange(tower.GetComponentsInChildren<Renderer>(true));
                for (int i = first; i < towerRenderers.Count; i++)
                    towerRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Brighter tower stone and gems that breathe (per renderer, so the shared material asset stays untouched).</summary>
        void PulseTowers()
        {
            if (towerRenderers.Count == 0) return;
            towerBlock ??= new MaterialPropertyBlock();
            float time = Application.isPlaying ? Time.time : (float)System.DateTime.Now.TimeOfDay.TotalSeconds;
            float glow = gemGlow * (1f - gemPulse + gemPulse * (0.5f + 0.5f * Mathf.Sin(time * gemPulseSpeed)));
            foreach (var r in towerRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(towerBlock);
                towerBlock.SetColor(BaseColorId, new Color(towerBrightness, towerBrightness, towerBrightness, 1f));
                towerBlock.SetColor(EmissionColorId, new Color(glow, glow, glow, 1f));
                r.SetPropertyBlock(towerBlock);
            }
        }

        /// <summary>
        /// Three thin layers of drifting mist between the hall floor and the underside of the board, each with its own seed and
        /// drift. The shader keeps a feathered square hole over the board, so none of it lies on the squares.
        /// </summary>
        void GroundFog()
        {
            var root = transform.Find("Ground Fog");
            if (groundFogAmount <= 0.001f || groundFogColor.a <= 0.001f)
            {
                if (root != null) root.gameObject.SetActive(false);
                return;
            }
            if (fogMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/GroundFog");
                if (shader == null) return;
                fogMaterial = new Material(shader) { name = "Ground Fog", hideFlags = HideFlags.HideAndDontSave };
            }
            if (fogQuad == null)
            {
                const float s = 70f;
                fogQuad = new Mesh { name = "Ground Fog", hideFlags = HideFlags.HideAndDontSave };
                fogQuad.vertices = new[] { new Vector3(-s, 0f, -s), new Vector3(s, 0f, -s), new Vector3(-s, 0f, s), new Vector3(s, 0f, s) };
                fogQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                fogQuad.RecalculateNormals();
                fogQuad.RecalculateBounds();
            }
            if (root == null)
            {
                root = new GameObject("Ground Fog").transform;
                root.SetParent(transform, false);
            }
            root.gameObject.SetActive(true);

            var floor = transform.Find("Hall Floor");
            var floorRenderer = floor != null ? floor.GetComponent<Renderer>() : null;
            float bottom = floorRenderer != null ? floorRenderer.bounds.max.y : -0.7f;
            // Layers from just above the hall floor up to below the board's top (y = 0), so the mist never laps onto it.
            float[] heights = { bottom + 0.06f, Mathf.Lerp(bottom, -0.12f, 0.5f), -0.12f };
            float[] alphas = { 1f, 0.75f, 0.45f };
            for (int i = 0; i < heights.Length; i++)
            {
                string name = "Layer " + (i + 1);
                var t = root.Find(name);
                if (t == null)
                {
                    t = new GameObject(name).transform;
                    t.SetParent(root, false);
                    t.gameObject.AddComponent<MeshFilter>();
                    t.gameObject.AddComponent<MeshRenderer>();
                }
                t.position = new Vector3(0f, heights[i], 0f);
                t.GetComponent<MeshFilter>().sharedMesh = fogQuad;
                var r = t.GetComponent<MeshRenderer>();
                r.sharedMaterial = fogMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var block = new MaterialPropertyBlock();
                var c = groundFogColor;
                c.a = Mathf.Clamp01(groundFogColor.a * groundFogAmount * alphas[i]);
                block.SetColor("_Color", c);
                block.SetFloat("_Inner", GameManager.BoardHalf + groundFogMargin);
                block.SetFloat("_Feather", 2.5f);
                block.SetFloat("_Outer", towerRadius + 22f);
                block.SetFloat("_Scale", 0.07f + 0.025f * i);
                block.SetFloat("_Seed", 13.7f * (i + 1));
                block.SetVector("_Drift", new Vector4(i % 2 == 0 ? 1f : -0.6f, 0.35f + 0.3f * i, 0.22f + 0.08f * i, 0f));
                block.SetFloat("_DepthFade", 0.5f);
                r.SetPropertyBlock(block);
            }
        }

        /// <summary>Removes the retired moon-reflection layer from scenes saved while it existed.</summary>
        void RemoveMoonGlade()
        {
            var t = transform.Find("Moon Glade");
            if (t == null) return;
            if (Application.isPlaying) Destroy(t.gameObject); else DestroyImmediate(t.gameObject);
        }

        /// <summary>The night sky as the skybox; its horizon is the fog's colour, so the fogged hall runs into it seamlessly.</summary>
        void NightSky()
        {
            if (skyMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/NightSky");
                if (shader == null) return;
                skyMaterial = new Material(shader) { name = "Night Sky", hideFlags = HideFlags.HideAndDontSave };
            }
            skyMaterial.SetVector("_MoonDir", MoonDirection);
            skyMaterial.SetFloat("_MoonSize", moonSkySize);
            skyMaterial.SetColor("_MoonColor", moonSkyColor);
            skyMaterial.SetColor("_HaloColor", moonHaloColor);
            skyMaterial.SetFloat("_HaloSize", moonHaloSize);
            skyMaterial.SetColor("_ZenithColor", skyZenith);
            skyMaterial.SetColor("_HorizonColor", fog);
            skyMaterial.SetColor("_GroundColor", fog * 0.45f);
            skyMaterial.SetFloat("_StarDensity", starDensity);
            skyMaterial.SetFloat("_StarBrightness", starBrightness);
            skyMaterial.SetFloat("_Twinkle", starTwinkle);
            var map = Resources.Load<Texture2D>("Textures/Sky/lroc_color_poles_2k");   // NASA SVS CGI Moon Kit (public domain)
            if (map != null) skyMaterial.SetTexture("_MoonTex", map);
            RenderSettings.skybox = skyMaterial;
        }

        /// <summary>Slow motes of dust drifting over the board, caught by the hall's light.</summary>
        void Dust()
        {
            var t = transform.Find("Hall Dust");
            if (dustAmount <= 0.001f)
            {
                if (t != null) t.gameObject.SetActive(false);
                return;
            }
            if (dustMaterial == null)
            {
                var shader = Resources.Load<Shader>("Shaders/DustMote");
                if (shader == null) return;
                dustMaterial = new Material(shader) { name = "Hall Dust", hideFlags = HideFlags.HideAndDontSave };
            }
            ParticleSystem ps;
            if (t == null)
            {
                var go = new GameObject("Hall Dust");
                go.transform.SetParent(transform, false);
                ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 14f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.07f);
                main.startColor = new Color(0.82f, 0.9f, 1f, 0.4f);
                main.maxParticles = 400;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.position = new Vector3(0f, 3.2f, 0f);
                shape.scale = new Vector3(30f, 6f, 30f);
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.12f;
                noise.frequency = 0.25f;
                noise.scrollSpeed = 0.08f;
                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
                fade.color = grad;
                t = go.transform;
            }
            else ps = t.GetComponent<ParticleSystem>();
            t.gameObject.SetActive(true);
            var emission = ps.emission;
            emission.rateOverTime = 24f * dustAmount;
            var pr = t.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = dustMaterial;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            if (Application.isPlaying && !ps.isPlaying) ps.Play();
        }

        Light Child(string name, LightType type)
        {
            var t = transform.Find(name);
            var l = t != null ? t.GetComponent<Light>() : null;
            if (l == null)
            {
                l = new GameObject(name).AddComponent<Light>();
                l.transform.SetParent(transform, false);
            }
            l.type = type;
            return l;
        }

        /// <summary>
        /// Splits a light in two: the light itself lights everything but the floor, and a twin (its child, so it follows)
        /// lights only the floor at <paramref name="share"/> of its strength. The moon is not split: it casts the floor's shadows.
        /// </summary>
        static void FloorTwin(Light source, float share)
        {
            SetLayers(source, ObjectLayer);
            var t = source.transform.Find("Floor");
            var twin = t != null ? t.GetComponent<Light>() : null;
            if (twin == null)
            {
                twin = new GameObject("Floor").AddComponent<Light>();
                twin.transform.SetParent(source.transform, false);
            }
            twin.transform.localPosition = Vector3.zero;
            twin.transform.localRotation = Quaternion.identity;
            twin.type = source.type;
            twin.color = source.color;
            twin.range = source.range;
            twin.spotAngle = source.spotAngle;
            twin.innerSpotAngle = source.innerSpotAngle;
            twin.shadows = LightShadows.None;
            twin.intensity = source.intensity * Mathf.Clamp01(share);
            twin.enabled = source.enabled && share > 0.001f;
            SetLayers(twin, FloorLayer);
        }

        static void SetLayers(Light l, uint mask)
        {
            l.renderingLayerMask = (int)mask;
            var data = l.GetUniversalAdditionalLightData();
            if (data != null) data.renderingLayers = mask;
        }

        /// <summary>Moves the board squares, the frame rails and the hall floor onto the floor layer (the decal layer stays).</summary>
        void MarkFloor()
        {
            squareBlock ??= new MaterialPropertyBlock();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                bool square = t.parent != null && t.parent.name == "Squares";
                bool floor = square || t.name == "Hall Floor" || t.name.StartsWith("Frame ");
                if (!floor) continue;
                var r = t.GetComponent<Renderer>();
                if (r == null) continue;
                r.renderingLayerMask = (r.renderingLayerMask & ~ObjectLayer) | FloorLayer;
                if (square)
                {
                    r.GetPropertyBlock(squareBlock);
                    squareBlock.SetFloat(SmoothnessId, boardSmoothness);
                    r.SetPropertyBlock(squareBlock);
                }
            }
            var probe = GetComponentInChildren<ReflectionProbe>(true);
            if (probe != null) probe.intensity = boardReflection;
        }

        /// <summary>The hall's post-processing, on its own global volume (above the scene's default one).</summary>
        void Look()
        {
            if (profile == null && !Application.isPlaying) return;   // the look pass gives it its profile asset
            var t = transform.Find("Hall Look");
            var volume = t != null ? t.GetComponent<Volume>() : null;
            if (volume == null)
            {
                volume = new GameObject("Hall Look").AddComponent<Volume>();
                volume.transform.SetParent(transform, false);
            }
            volume.isGlobal = true;
            volume.priority = 5f;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Hall Look (runtime)";
                Fill(profile);
            }
            volume.sharedProfile = profile;
        }

        /// <summary>Bloom on the glows, a light vignette, mild contrast, ACES, and a soft blur beyond the fight.</summary>
        public static void Fill(VolumeProfile p)
        {
            T Get<T>() where T : VolumeComponent
            {
                if (!p.TryGet(out T c))
                {
                    c = p.Add<T>(true);
#if UNITY_EDITOR
                    // A component added to a saved profile must live in the asset file, or it is lost on reload.
                    if (UnityEditor.AssetDatabase.Contains(p)) UnityEditor.AssetDatabase.AddObjectToAsset(c, p);
#endif
                }
                c.active = true;
                return c;
            }
            var bloom = Get<Bloom>();
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.55f);
            var vignette = Get<Vignette>();
            vignette.intensity.Override(0.3f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(Color.black);
            var color = Get<ColorAdjustments>();
            color.postExposure.Override(0.3f);
            color.contrast.Override(10f);
            color.saturation.Override(-4f);
            color.colorFilter.Override(new Color(0.96f, 0.95f, 1f));
            var tone = Get<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
            var dof = Get<DepthOfField>();
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(40f);
            dof.gaussianEnd.Override(85f);
            dof.gaussianMaxRadius.Override(1.2f);
            var grain = Get<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(0.1f);
            grain.response.Override(0.8f);
            var balance = Get<WhiteBalance>();
            balance.temperature.Override(-6f);
            balance.tint.Override(2f);
            var aberration = Get<ChromaticAberration>();
            aberration.intensity.Override(0.04f);
        }
    }
}
