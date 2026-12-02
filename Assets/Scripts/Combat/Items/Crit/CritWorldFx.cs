using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The crit look in the 무쌍 mode (design doc §7.1); the damage numbers themselves are the HUD's (by popup crit tier).
    /// Lives on its own object, made at start-up, and does nothing outside the 무쌍 mode.
    /// <list type="bullet">
    /// <item>Every crit (any source, read from the new damage popups): a short silver-white flash, silver sparks from the
    /// struck point, a 0.03 s hit-stop, a clear "챙".</item>
    /// <item>Attack slash colour by crit chance: 100–200% pale silver-gold, 200–300% champagne, 300%+ gold.</item>
    /// <item>The stats tab's crit chance (<see cref="Hud.CritChanceDisplay"/>).</item>
    /// </list>
    /// Lightning is not drawn here: it belongs to 벽력일섬's guaranteed crits and to 연쇄 번개, only on real crits.
    /// </summary>
    [DefaultExecutionOrder(-50)]   // before the King: the slash tint must be set before he swings this frame
    public sealed class CritWorldFx : MonoBehaviour
    {
        const float BaseHitStop = 0.03f;
        const int SlashPriority = 10;   // + tier (11–13): above the speed tiers

        public static readonly Color Silver = new Color(0.86f, 0.92f, 1f);
        public static readonly Color PaleGold = new Color(0.94f, 0.9f, 0.76f);
        public static readonly Color Champagne = new Color(1f, 0.84f, 0.5f);
        public static readonly Color Gold = new Color(1f, 0.76f, 0.24f);
        public static readonly Color Waiting = new Color(0.43f, 0.46f, 0.5f);

        static CritWorldFx instance;
        static float pendingHitStop, hitStopReadyAt;
        /// <summary>Real seconds after a crit hit-stop before the next may start (crits every frame would never let time run).</summary>
        const float HitStopGap = 0.15f;
        // Effect budget (many crits in one sweep): tokens spent per spark burst, refilled per second.
        static float airTokens;
        const float AirCap = 10f, AirRefill = 30f;

        int seenEvents;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            pendingHitStop = hitStopReadyAt = 0f;
            airTokens = AirCap;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Hud.CritChanceDisplay = CritTree.DisplayCritChance;
            if (instance != null) return;
            var go = new GameObject("Crit World Fx");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CritWorldFx>();
        }

        static bool Endless
        {
            get
            {
                var g = GameManager.Instance;
                return g != null && g.MusouItems && g.Player != null;
            }
        }

        // ---------------------------------------------------------------- per frame

        void Update()
        {
            if (!Endless) return;
            var p = GameManager.Instance.Player;
            int tier = TrailTier(CritTree.DisplayCritChance(p));
            if (tier > 0) p.TintSlashes(TierColor(tier + 1), SlashPriority + tier);
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            airTokens = Mathf.Min(AirCap, airTokens + AirRefill * dt);

            var g = GameManager.Instance;
            if (g == null || !Endless)
            {
                if (g != null) seenEvents = g.DamageEvents;
                pendingHitStop = 0f;
                return;
            }

            NewCrits(g);
            if (pendingHitStop > 0f)
            {
                // After the swing's own hit-stop was asked for this frame: only ever lengthens it.
                if (Time.unscaledTime >= hitStopReadyAt)
                {
                    g.ExtendHitStop(pendingHitStop);
                    hitStopReadyAt = Time.unscaledTime + pendingHitStop + HitStopGap;
                }
                pendingHitStop = 0f;
            }
        }

        /// <summary>The crits among this frame's new damage numbers.</summary>
        void NewCrits(GameManager g)
        {
            int fresh = g.DamageEvents - seenEvents;
            seenEvents = g.DamageEvents;
            if (fresh <= 0) return;
            var list = g.Popups;
            bool any = false;
            for (int i = Mathf.Max(0, list.Count - fresh); i < list.Count; i++)
            {
                var pop = list[i];
                if (pop.critTier != 1) continue;
                any = true;
                // The popup floats above the piece: its hit point is lower down.
                Vector3 ground = new Vector3(pop.position.x, 0f, pop.position.z);
                Vector3 hit = ground + Vector3.up * 1.1f;
                HitFlashFx.Spawn(hit, Silver, 0.8f);
                AirCrack(hit, Silver, 0.7f, 1);
                Sfx.Play("HIT_Crit", hit);
            }
            if (any) pendingHitStop = Mathf.Max(pendingHitStop, BaseHitStop);
        }

        static bool Spend(ref float tokens)
        {
            if (tokens < 1f) return false;
            tokens -= 1f;
            return true;
        }

        /// <summary>Slash tier for crit chance: 0 below 100%, then progressively warmer silver-to-gold tiers.</summary>
        static int TrailTier(float chance) => chance >= 3f ? 3 : chance >= 2f ? 2 : chance >= 1f ? 1 : 0;

        /// <summary>Crit colour ramp shared by world effects and 무쌍 HUD: silver → pale gold → champagne → gold.</summary>
        public static Color TierColor(int critTier) =>
            critTier <= 1 ? Silver : critTier == 2 ? PaleGold : critTier == 3 ? Champagne : Gold;

        static void AirCrack(Vector3 at, Color color, float size, int tier)
        {
            if (!Spend(ref airTokens)) return;
            Effects.Sparks(at, color, Mathf.Min(16, 5 + tier * 2), size * 5f);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
