using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 탄창 확장 (<see cref="MagazineKey"/>), offered only while 공전 탄환 is held (<c>ItemCatalog.Light.cs</c>): the magazine
    /// holds <see cref="MagazineBonus"/> more rounds (10 → 20) and the new rounds load at once. Holding it is the switch:
    /// <see cref="OrbitBullets"/> owns every round and reads <c>P.Has(MagazineKey)</c>.
    /// </summary>
    public static class OrbitMods
    {
        public const string MagazineKey = "magazine";
        public const int MagazineBonus = 10;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register() => EffectHub.Register(MagazineKey, () => new Magazine());

        /// <summary>The held magazine: its new rounds load on the frame it is taken, with a crisp pop at the King's rounds.</summary>
        sealed class Magazine : ItemEffect
        {
            public override void OnAcquire()
            {
                if (P == null) return;
                P.Hub.Get<OrbitBullets>()?.FillNewSlots();
                ItemFx.Play("Sparks explode blue", SpeedTree.Chest(P), SpeedFx.Cyan, 0.8f * P.ModelScale);
                Sfx.Play("PL_Dodge_Recharge", P.FlatPos);
            }
        }
    }
}
