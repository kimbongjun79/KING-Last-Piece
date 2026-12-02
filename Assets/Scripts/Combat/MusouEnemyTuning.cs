namespace KingLastPiece
{
    /// <summary>Endless-only enemy and dodge forgiveness (normal mode keeps its original values), plus the rook/bishop
    /// charge reach, which every mode shares.</summary>
    public static class MusouEnemyTuning
    {
        // [제안 - 개발 기본값] Apply damage once at the player's incoming enemy-hit boundary, after enemy multipliers.
        public const float DamageMultiplier = 0.6f;
        // [제안 - 개발 기본값] The heavy build stands still while it charges and rushes into the crowd: blows taken while
        // charging or rushing a heavy (or charging a 공전 탄환 volley) are cut further, so it holds up like the light builds.
        public const float ChargingDamageMultiplier = 0.3f;
        // [제안 - 개발 기본값] Extend warnings only, not active phases or recovery.
        public const float PieceWindupMultiplier = 1.3f;
        public const float QueenWindupMultiplier = 1.25f;
        // [제안 - 개발 기본값] Shrink radii, lane widths, pawn reach and each struck square's hit footprint.
        public const float HitAreaMultiplier = 0.85f;
        // [제안 - 개발 기본값] Rook/bishop real and phantom charges stop before the edge (every mode): 75% of the way there,
        // but always this many squares past the King's position along the charge (EnemyBase.ReachToward). In Endless
        // they also travel slower.
        public const float DashDistanceMultiplier = 0.75f;
        public const float ChargeOvershootSquares = 1.5f;
        public const float DashSpeedMultiplier = 0.7f;
        public const int ChainReduction = 1;
        // [제안 - 개발 기본값] A full second after landing before a newly spawned piece can start an attack.
        public const float FirstAttackDelay = 1f;
        // [제안 - 개발 기본값] Preserve the normal roll's post-invulnerability recovery and cancel gaps.
        public const float DodgeInvulnerabilityMultiplier = 1.5f;
        public const float PerfectDodgeMultiplier = 1.5f;

        public static bool Enabled => GameManager.Instance != null && GameManager.Instance.IsEndless;
        public static bool ShortDash(EnemyBase enemy) => Enabled && ShortReach(enemy);
        /// <summary>Rook and bishop charges stop at <see cref="DashDistanceMultiplier"/> of the way to the board edge, in every mode.</summary>
        public static bool ShortReach(EnemyBase enemy) => enemy.Type == PieceType.Rook || enemy.Type == PieceType.Bishop;
        public static float WarningMultiplier(EnemyBase enemy) => !Enabled ? 1f :
            enemy.Type == PieceType.Queen ? QueenWindupMultiplier : !enemy.IsBoss ? PieceWindupMultiplier : 1f;
    }
}
