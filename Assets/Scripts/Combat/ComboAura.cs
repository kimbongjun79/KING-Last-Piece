using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 combo look on the King (it was 가속's before, design doc §4.1 ranks D…SSS): from rank D an energy circle
    /// (Hovl "Magic circle 2") at his feet in the rank's colour (<see cref="Hud.ComboColor"/>), a size step and a faster
    /// spin per rank; each new rank sets off rising arrows ("Buff"), a flash on the King and a burst of screen-edge speed
    /// lines. In the last <see cref="WarnBefore"/> s before the combo would time out the circle slows and flickers grey.
    /// <see cref="RankTinted"/> washes the King's default attack look (and parts of 공전 탄환's shot) toward the rank colour.
    /// </summary>
    public sealed class ComboAura
    {
        const string CirclePrefab = "Magic circle 2", RankPrefab = "Buff";
        /// <summary>The circle's warning before the combo runs out (s) [제안 - 개발 기본값].</summary>
        const float WarnBefore = 1f;
        /// <summary>Size of the circle (base + per rank, × the King's scale), of the rank-up arrows, and the alpha both are
        /// drawn at (× the authored alpha) [제안 - 개발 기본값].</summary>
        const float CircleBase = 0.36f, CirclePerRank = 0.05f, RankBurstSize = 0.8f, Alpha = 0.7f;
        static readonly Color FadingGrey = new Color(0.55f, 0.6f, 0.62f);

        /// <summary>
        /// Share of the way the King's default attack look (and some of 공전 탄환's shot effects) is washed toward the combo
        /// rank's colour: enough to read the rank, little enough that the slashes stay bright [제안 - 개발 기본값].
        /// </summary>
        public const float LookShare = 0.5f;

        /// <summary>
        /// <paramref name="look"/> (an effect's own untinted colour) washed <see cref="LookShare"/> of the way toward the
        /// King's combo rank colour (<see cref="Hud.ComboColor"/>), raised back to the look's own peak brightness and alpha so
        /// it doesn't go muddy; <paramref name="look"/> itself at rank 0, while the King is dead or outside the 무쌍 mode.
        /// One fixed colour per rank, so the tinted slashes stay within the slash pool's bounded looks.
        /// </summary>
        public static Color RankTinted(PlayerController king, Color look)
        {
            var game = GameManager.Instance;
            if (king == null || game == null || !game.MusouItems || king.IsDead) return look;
            int tier = PlayerController.ComboTier(king.ComboCounter);
            if (tier == 0) return look;
            Color c = Color.Lerp(look, Hud.ComboColor(tier), LookShare);
            float peak = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float want = Mathf.Max(look.r, Mathf.Max(look.g, look.b));
            if (peak > 1e-4f) c *= want / peak;
            c.a = look.a;
            return c;
        }

        readonly PlayerController king;
        ItemFx.Held circle;
        int shownTier;
        bool wasFading;

        public ComboAura(PlayerController king) => this.king = king;

        /// <summary>Every frame while the 무쌍 item looks apply.</summary>
        public void Tick()
        {
            var game = GameManager.Instance;
            if (game == null || !game.MusouItems) return;   // the normal mode keeps its combo HUD only
            int tier = king.IsDead ? 0 : PlayerController.ComboTier(king.ComboCounter);
            if (tier > shownTier) RankUp(tier);
            shownTier = tier;
            if (circle == null)
            {
                if (tier == 0) return;
                circle = ItemFx.Hold(CirclePrefab, king.transform, Vector3.up * 0.03f);
                if (circle == null) return;
            }
            circle.Visible = tier > 0;
            if (tier == 0) return;
            float size = (CircleBase + CirclePerRank * tier) * king.ModelScale;
            bool fading = king.SinceComboHit > PlayerController.ComboTimeout - WarnBefore;
            if (fading)
            {
                bool lit = Mathf.Repeat(Time.time * 9f, 1f) < 0.5f;
                circle.Set(lit ? FadingGrey : FadingGrey * 0.45f, size, 0.5f, Alpha);
            }
            else circle.Set(Hud.ComboColor(tier), size, 0.7f + 0.15f * tier, Alpha);
            // The particles already out keep their colour: swap them at once when it fades or heats again.
            if (fading != wasFading) circle.Restart();
            wasFading = fading;
        }

        /// <summary>A new rank: one flash on the King, rising arrows and a short burst of edge speed lines.</summary>
        void RankUp(int tier)
        {
            var c = Hud.ComboColor(tier);
            king.Flash(c, 0.2f);
            ItemFx.Play(RankPrefab, king.FlatPos, c, RankBurstSize * king.ModelScale, life: 0.8f, follow: king.transform, gap: 0.5f, alpha: Alpha);
            Hud.SpeedBurst(0.3f);
            Sfx.Play("SPD_MomentumMax", king.FlatPos);
        }

        public void Release()
        {
            circle?.Release();
            circle = null;
            shownTier = 0;
        }
    }
}
