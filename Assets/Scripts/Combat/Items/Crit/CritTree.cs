namespace KingLastPiece
{
    /// <summary>Crit helpers shared by the world effects and the HUD.</summary>
    public static class CritTree
    {
        /// <summary>The King's crit chance as shown (his stats, including 연쇄 번개's +15%).</summary>
        public static float DisplayCritChance(PlayerController p) => p != null ? p.EffectiveStats.critChance : 0f;
    }
}
