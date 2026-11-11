using UnityEngine;

namespace KingLastPiece
{
    /// <summary>The habit a Dark piece has read off the King and answers with its next attack.</summary>
    public enum KingHabit { None, Pressing }

    /// <summary>
    /// What a Dark piece has seen the King do against it, fading with time: Pressing — he keeps landing blows on it
    /// (three quick hits). A habit is answered once and then forgotten (<see cref="Consume"/>), so the King has to show
    /// it again before the piece answers it again. (The Dark knight's escape answers it.)
    /// </summary>
    public class KingRead
    {
        const float PressDecay = 0.6f, PressThreshold = 3f;

        public float Pressure { get; private set; }
        float lastHit = -100f;

        public KingHabit Habit => Pressure >= PressThreshold ? KingHabit.Pressing : KingHabit.None;

        public void Tick(float dt, float lastHitTime)
        {
            Pressure = Mathf.Max(0f, Pressure - PressDecay * dt);
            if (lastHitTime > lastHit)
            {
                lastHit = lastHitTime;
                Pressure += 1f;
            }
        }

        /// <summary>The habit has been answered: it has to be shown again before the piece answers it again.</summary>
        public void Consume(KingHabit habit)
        {
            if (habit == KingHabit.Pressing) Pressure = 0f;
        }
    }
}
