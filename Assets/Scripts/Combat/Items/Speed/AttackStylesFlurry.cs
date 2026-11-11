using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// The 12-hit compact chain of 광속의 왕관 (design doc §3), used through <see cref="PlayerController.ComboOverride"/>:
    /// 1–3 short whips / 4 thrust / 5–6 whips / 7 half turn / 8–9 whips / 10 short spin / 11 thrust / 12 compressed meteor.
    /// Built from the Royal Ensemble's motions with the wind-up and the recovery halved; hit 1 deals about 45% of the
    /// ensemble's first hit (14 → 6.3). Every blow has a tiny hit-stop (0.01 s) except the finisher, which flashes and stops.
    /// The chain lists its own damage (the balance sheet's light scaling is skipped for an override chain).
    /// </summary>
    public static class AttackStylesFlurry
    {
        /// <summary>Damage of the short whip (45% of the ensemble's first hit, 14).</summary>
        public const float WhipDamage = 6.3f;
        public const float ThrustDamage = 7.5f, HalfTurnDamage = 8f, SpinDamage = 8f, MeteorDamage = 16f;
        /// <summary>Index (0-based) of the finisher in <see cref="Chain"/>.</summary>
        public const int FinisherIndex = 11;

        static AttackDef[] chain;

        /// <summary>The twelve hits (built once; the same array every call, as the override is read every attack).</summary>
        public static AttackDef[] Chain => chain ??= Build();

        static BodyPose P(float tilt = 0f, float heading = 0f, float spin = 0f, float flip = 0f, float lift = 0f, float squash = 0f) =>
            BodyPose.P(tilt, heading, spin, flip, lift, squash);

        static AttackDef[] Build() => new[]
        {
            Whip(1f, "ATK_Whip_1"), Whip(-1f, "ATK_Whip_2"), Whip(1f, "ATK_Whip_1"),
            Thrust(),
            Whip(-1f, "ATK_Whip_2"), Whip(1f, "ATK_Whip_1"),
            HalfTurn(),
            Whip(-1f, "ATK_Whip_2"), Whip(1f, "ATK_Whip_1"),
            ShortSpin(),
            Thrust(),
            CompressedMeteor(),
        };

        /// <summary>The ensemble whip at half its wind-up and recovery, a little narrower and shorter.</summary>
        static AttackDef Whip(float side, string sfx) => new AttackDef
        {
            name = side > 0f ? "Flurry Whip R→L" : "Flurry Whip L→R", duration = 0.3f, cancelAt = 0.19f, cost = 5f,
            pose = new PoseTrack()
                .Key(0f, P(heading: 110f * side))
                .Key(0.055f, P(tilt: 22f, heading: 128f * side, spin: 40f * side, squash: -0.12f), Ease.Out)
                .Key(0.15f, P(tilt: 56f, heading: -122f * side, spin: -70f * side, lift: 0.16f, squash: 0.06f), Ease.InOut)
                .Key(0.19f, P(tilt: 44f, heading: -140f * side, spin: -85f * side, lift: 0.03f), Ease.Out)
                .Key(0.3f, P(heading: -140f * side), Ease.OutBack),
            hits = new[]
            {
                new HitWindow
                {
                    start = 0.065f, end = 0.15f, range = 2.5f, arc = 200f, damage = WhipDamage, poise = 6f, hitStop = 0.01f, shake = 0.08f,
                    sweep = true, sweepFrom = 100f * side, sweepTo = -100f * side, slash = true,
                    fx = SlashFxKind.SlashB, fxScale = 1.45f, fxHeight = 1.15f, fxFlip = side > 0f, fxGold = true,
                    fxYaw = side > 0f ? 180f : 0f,
                    sfx = sfx,
                },
            },
            moves = new[] { new MoveSeg(0.02f, 0.15f, 0.45f) },
        };

        /// <summary>4th / 11th: a short lean-in stab straight ahead.</summary>
        static AttackDef Thrust() => new AttackDef
        {
            name = "Flurry Thrust", duration = 0.32f, cancelAt = 0.2f, cost = 5f, sfx = "ATK_Charge",
            pose = new PoseTrack()
                .Key(0f, P())
                .Key(0.05f, P(tilt: -14f, squash: -0.14f), Ease.Out)
                .Key(0.1f, P(tilt: 48f, squash: 0.1f), Ease.In)
                .Key(0.16f, P(tilt: 42f), Ease.Linear)
                .Key(0.32f, P(), Ease.OutBack),
            hits = new[]
            {
                new HitWindow
                {
                    start = 0.07f, end = 0.14f, forward = 0.7f, range = 2.0f, arc = 80f, frontOnly = true,
                    damage = ThrustDamage, poise = 8f, hitStop = 0.01f, shake = 0.1f, kick = 0.15f,
                    fx = SlashFxKind.SlashC, fxScale = 1.25f, fxHeight = 1.0f, fxGold = true,
                    sfx = "ATK_Whip_2",
                },
            },
            moves = new[] { new MoveSeg(0.06f, 0.14f, 0.9f) },
        };

        /// <summary>7th: half a turn, sweeping everything to the sides and behind.</summary>
        static AttackDef HalfTurn() => new AttackDef
        {
            name = "Flurry Half Turn", duration = 0.4f, cancelAt = 0.26f, cost = 5f,
            pose = new PoseTrack()
                .Key(0f, P())
                .Key(0.06f, P(tilt: 18f, heading: -60f, spin: -60f, squash: -0.16f), Ease.Out)
                .Key(0.18f, P(tilt: 52f, heading: 180f, spin: 180f, lift: 0.22f, squash: 0.06f), Ease.Linear)
                .Key(0.26f, P(tilt: 22f, heading: 200f, spin: 200f), Ease.Out)
                .Key(0.4f, P(heading: 180f, spin: 180f), Ease.OutBack),
            hits = new[]
            {
                new HitWindow
                {
                    start = 0.07f, end = 0.18f, range = 2.6f, arc = 250f, damage = HalfTurnDamage, poise = 8f, hitStop = 0.01f, shake = 0.14f,
                    sweep = true, sweepFrom = 125f, sweepTo = -125f, slash = true, sparkTrail = true,
                    fx = SlashFxKind.SlashB, fxScale = 1.55f, fxHeight = 1.0f, fxFlip = true, fxGold = true, fxYaw = 180f,
                    sfx = "ATK_Cyclone",
                },
            },
            moves = new[] { new MoveSeg(0.04f, 0.18f, 0.5f) },
        };

        /// <summary>10th: one quick full spin hitting all around.</summary>
        static AttackDef ShortSpin() => new AttackDef
        {
            name = "Flurry Spin", duration = 0.44f, cancelAt = 0.28f, cost = 5f,
            pose = new PoseTrack()
                .Key(0f, P())
                .Key(0.06f, P(tilt: 20f, heading: -90f, spin: -90f, squash: -0.2f), Ease.Out)
                .Key(0.14f, P(tilt: 60f, heading: 160f, spin: 160f, lift: 0.35f, squash: 0.1f), Ease.Linear)
                .Key(0.22f, P(tilt: 40f, heading: 360f, spin: 360f, lift: 0.08f), Ease.Linear)
                .Key(0.28f, P(tilt: 14f, heading: 380f, spin: 380f, squash: -0.16f), Ease.Out)
                .Key(0.44f, P(heading: 360f, spin: 360f), Ease.OutBack),
            hits = new[]
            {
                new HitWindow
                {
                    start = 0.07f, end = 0.22f, shape = HitShape.Circle, range = 2.8f, damage = SpinDamage, poise = 8f, hitStop = 0.01f, shake = 0.18f,
                    slash = true, sweepFrom = 0f, sweepTo = 360f, sparkTrail = true,
                    fx = SlashFxKind.AoeA, fxScale = 0.85f, fxHeight = 0.9f, fxGold = true,
                    sfx = "ATK_Cyclone",
                },
            },
            moves = new[] { new MoveSeg(0.05f, 0.22f, 0.5f, Ease.InOut) },
        };

        /// <summary>12th: the meteor in half the time — a low somersault slam; the chain's flash and hit-stop.</summary>
        static AttackDef CompressedMeteor() => new AttackDef
        {
            name = "Flurry Meteor", duration = 0.46f, cancelAt = 0.42f, cost = 5f, sfx = "ATK_Meteor_Jump", lockFacing = true,
            pose = new PoseTrack()
                .Key(0f, P())
                .Key(0.07f, P(squash: -0.24f), Ease.Out)
                .Key(0.19f, P(flip: 180f, lift: 1.3f, squash: 0.1f), Ease.Out)
                .Key(0.26f, P(flip: 360f), Ease.In)
                .Key(0.3f, P(flip: 360f, squash: -0.3f), Ease.Out)
                .Key(0.46f, P(flip: 360f), Ease.OutBack),
            hits = new[]
            {
                new HitWindow
                {
                    start = 0.26f, end = 0.3f, shape = HitShape.Circle, range = 2.8f, damage = MeteorDamage, poise = 18f,
                    hitStop = 0.1f, ownHitStop = true, shake = 0.4f, impact = true, kick = 0.55f,
                    dust = true, sparkRing = 35, sfx = "ATK_Meteor_Slam",
                },
            },
            moves = new[] { new MoveSeg(0.07f, 0.26f, 1.1f, Ease.InOut) },
            cues = new[] { new FxCue { time = 0.2f, kind = SlashFxKind.SlashBVertical, scale = 2.2f, height = 1.6f, roll = 180f, gold = true } },
        };
    }
}
