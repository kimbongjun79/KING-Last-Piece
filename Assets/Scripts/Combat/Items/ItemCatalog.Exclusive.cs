namespace KingLastPiece
{
    public static partial class ItemCatalog
    {
        // Offer conditions of the 무쌍 items (design doc v0.4 §14.1). The registration files pass these as `requires`;
        // the first-level-up timing of 공전 탄환 is applied in Roll.

        /// <summary>Attack speed 오버 드라이브 asks for before it is offered: 140% (+50% over the 무쌍 start) [제안 - 개발 기본값].</summary>
        public const float OverdriveCrownAttackSpeed = 1.4f;

        /// <summary>Bullet mode: the King fights with 공전 탄환's rounds.</summary>
        public static bool BulletMode(PlayerController p) => p != null && p.Has(OrbitBullets.EffectId);

        /// <summary>
        /// 벽력일섬: (더블 강타 or 처형 장전) and 연쇄 번개 held, not in bullet mode, and never together with 대지 폭발.
        /// </summary>
        static bool ThunderCutOffer(PlayerController p) =>
            (p.Has(DoubleDash.Key) || p.Has(KillReload.Key)) && p.Has(ChainLightning.EffectId) && !BulletMode(p) && !p.Has(IssenCrown.Key);

        /// <summary>대지 폭발: never together with 벽력일섬.</summary>
        static bool IssenOffer(PlayerController p) => !p.Has(ThunderCut.Key);

        /// <summary>
        /// 오버 드라이브: the King's own attack speed — his stats with the picked items' stat bonuses (and the King upgrades)
        /// — is at least <see cref="OverdriveCrownAttackSpeed"/>. Combo rank, 가속's stacks and other effects' running
        /// multipliers don't count.
        /// </summary>
        static bool LightspeedOffer(PlayerController p) => p.Stats.attackSpeed >= OverdriveCrownAttackSpeed - 0.0001f;
    }
}
