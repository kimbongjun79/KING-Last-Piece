using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Normal mode's title backdrop: the White King (the player, standing on e1) is checkmated — a black queen, rook, bishop,
    /// knight and pawn stand on the squares around him, with a black king, rooks and pawns further back. The 무쌍 mode has no
    /// tableau: its title shows its own scene (the chess club) as it is.
    /// Pure scenery: plain models, no colliders and no behaviour. Created when the title opens and destroyed when a run starts.
    /// </summary>
    public class TitleTableau : MonoBehaviour
    {
        // (piece, square). The first five box the King in; the rest stand behind them.
        static readonly (PieceType type, string square)[] Pieces =
        {
            (PieceType.Queen, "e2"), (PieceType.Rook, "d1"), (PieceType.Bishop, "f1"), (PieceType.Knight, "d2"), (PieceType.Pawn, "f2"),
            (PieceType.King, "e5"),
            (PieceType.Rook, "c6"), (PieceType.Rook, "g6"),
            (PieceType.Pawn, "b4"), (PieceType.Pawn, "d4"), (PieceType.Pawn, "f4"), (PieceType.Pawn, "h4"), (PieceType.Pawn, "c5"), (PieceType.Pawn, "g5"),
        };

        static readonly Color TintColor = new Color(0.55f, 0.72f, 1f);

        Vector3 kingPos;

        public static void Show(Transform kingAt)
        {
            var go = new GameObject("TitleTableau");
            var t = go.AddComponent<TitleTableau>();
            t.kingPos = kingAt.position;
            t.Build();
        }

        void Build()
        {
            foreach (var (type, square) in Pieces)
            {
                Vector3 at = GameManager.SquareToWorld(square);
                Transform model;
                if (type == PieceType.King)
                {
                    // No black king model: the White King's, in black.
                    model = PieceFactory.BuildPlayerKing(transform, PieceFactory.KingHeight * 1.12f);
                    var black = MaterialLib.Get(PieceFactory.BlackPiece, 0.85f, 0.15f);
                    foreach (var r in model.GetComponentsInChildren<Renderer>())
                    {
                        var mats = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < mats.Length; i++) mats[i] = black;
                        r.sharedMaterials = mats;
                    }
                }
                else model = PieceFactory.BuildEnemy(type, transform);

                model.position = at;
                Vector3 toKing = kingPos - at;
                toKing.y = 0f;
                model.rotation = toKing.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toKing) : Quaternion.identity;
            }

            // A faint cool light on the King.
            var lightGo = new GameObject("Tint");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.position = kingPos + new Vector3(0f, 3.5f, 1.5f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = TintColor;
            light.intensity = 2.5f;
            light.range = 12f;
            light.shadows = LightShadows.None;
        }
    }
}
