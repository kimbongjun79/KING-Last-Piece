using UnityEngine;

namespace KingLastPiece
{
    /// <summary>Passive target for the Attack Lab: never attacks, heals back to full when left alone.</summary>
    public class TrainingDummy : EnemyBase
    {
        /// <summary>Lesson targets survive a complete combo and the follow-up posture break.</summary>
        public void PrepareForTutorial()
        {
            MaxHealth = Health = 1000f;
        }
        protected override void Configure()
        {
            SetDisplayName("훈련용 허수아비", "Training Dummy");
            SetHealth(160f);
            SetRadius(0.45f);
            moveSpeed = 0f;
        }

        protected override StaggerProfile CreateStaggerProfile() =>
            StaggerProfile.Create(maxGauge: 45f, exposedDuration: 3f, stunDuration: Balance.D.stun.pieceSeconds, launchForce: 7f, flinchDuration: 0.35f);

        protected override void Think(float dt)
        {
            FaceTowards(ToPlayer, 90f);
            if (Time.time - LastHitTime > 2.5f) Health = MaxHealth;
        }
    }
}
