namespace KingLastPiece
{
    /// <summary>
    /// Level design of the normal mode (scene NormalMode): ten fixed rounds, souls-like — at most two pieces at a time
    /// (only round VIII brings three) so every round is about reading and dodging their attacks; reinforcements come as
    /// pieces are captured (another
    /// of the same, a rook, or the plain piece after its Dark form falls). Two queens are lone mid-bosses (round 5, and the
    /// Dark queen in round 9) and the 체스메가트론 stands alone in the last round. Pieces enter on their real starting
    /// squares. (The endless mode generates its rounds instead — see <see cref="EndlessRounds"/>.)
    /// </summary>
    public static class ClassicRounds
    {
        /// <summary>What calls a reinforcement onto the board.</summary>
        public enum When
        {
            /// <summary>One of the round's own pieces (by its index in <see cref="Round.pieces"/>) is captured.</summary>
            Captured,
            /// <summary>The first of the round's own pieces to be captured, whichever it is.</summary>
            AnyCaptured,
        }

        /// <summary>A piece that joins the round once, when its condition is met.</summary>
        public struct Reinforcement
        {
            public When when;
            public int piece;          // Captured: the index of the round's piece
            public PieceType type;
            public string square;
            public int tier;
        }

        public struct Round
        {
            public string nameKo, nameEn;
            /// <summary>The round's name in the chosen language.</summary>
            public string Name => Loc.T(nameKo, nameEn);
            /// <summary>Piece, starting square and Dark tier (0 = a plain piece, <see cref="D"/> = a Dark piece with its aura).</summary>
            public (PieceType type, string square, int tier)[] pieces;
            /// <summary>Pieces called in as the round goes (each once); null: none.</summary>
            public Reinforcement[] reinforcements;
        }

        const PieceType P = PieceType.Pawn, N = PieceType.Knight, B = PieceType.Bishop, R = PieceType.Rook, Q = PieceType.Queen,
            M = PieceType.Megatron;

        /// <summary>The normal mode has one Dark piece (a Dark queen is always tier II, her full set of attacks).</summary>
        const int D = 1;

        /// <summary>Piece <paramref name="index"/> of the round captured: <paramref name="type"/> enters on <paramref name="square"/>.</summary>
        static Reinforcement OnCaptured(int index, PieceType type, string square, int tier = 0) =>
            new Reinforcement { when = When.Captured, piece = index, type = type, square = square, tier = tier };

        /// <summary>The first of the round's pieces captured: <paramref name="type"/> enters on <paramref name="square"/>.</summary>
        static Reinforcement OnFirstCapture(PieceType type, string square, int tier = 0) =>
            new Reinforcement { when = When.AnyCaptured, type = type, square = square, tier = tier };

        public static readonly Round[] All =
        {
            // Two at a time: the second pawn steps up once the first piece falls.
            new Round { nameKo = "I. 오프닝", nameEn = "I. Opening", pieces = new[] {
                    (P, "d7", 0), (N, "g8", 0) },
                reinforcements = new[] { OnFirstCapture(P, "e7") } },
            // Bishop and knight mate: one of each; the first capture brings a second knight.
            new Round { nameKo = "II. 비나메이트", nameEn = "II. Bishop & Knight Mate", pieces = new[] {
                    (B, "c8", 0), (N, "g8", 0) },
                reinforcements = new[] { OnFirstCapture(N, "b8") } },
            // Doubled rooks: a rook and a bishop; the first capture brings the second rook.
            new Round { nameKo = "III. 룩 더블링", nameEn = "III. Doubled Rooks", pieces = new[] {
                    (R, "a8", 0), (B, "f8", 0) },
                reinforcements = new[] { OnFirstCapture(R, "h8") } },
            // Knights shrouded in darkness: a Dark knight and rook; the knight comes back as a plain piece once captured.
            new Round { nameKo = "IV. 어둠에 휩싸인 기사단", nameEn = "IV. Knights in Darkness", pieces = new[] {
                    (N, "g8", D), (R, "a8", D) },
                reinforcements = new[] { OnCaptured(0, N, "g8") } },
            // Mid-boss: the Black Queen alone (a pawn joins her at half health).
            new Round { nameKo = "V. 블랙 퀸", nameEn = "V. Black Queen", pieces = new[] {
                (Q, "d8", 0) } },
            // Two Dark bishops on the long diagonals; the first capture brings a plain bishop.
            new Round { nameKo = "VI. 피앙케토", nameEn = "VI. Fianchetto", pieces = new[] {
                    (B, "b7", D), (B, "g7", D) },
                reinforcements = new[] { OnFirstCapture(B, "c8") } },
            // Black Lion Gambit: a Dark knight and a Dark pawn; the pawn captured brings the second Dark pawn, the knight
            // captured brings a Dark rook (never more than two at once).
            new Round { nameKo = "VII. 블랙라이온 갬빗", nameEn = "VII. Black Lion Gambit", pieces = new[] {
                    (N, "g8", D), (P, "d7", D) },
                reinforcements = new[] { OnCaptured(1, P, "e7", D), OnCaptured(0, R, "h8", D) } },
            // The King hunt (the one round with three at once): a Dark rook, bishop and knight; each comes back as a plain
            // piece once captured.
            new Round { nameKo = "VIII. 킹 사냥", nameEn = "VIII. King Hunt", pieces = new[] {
                    (R, "h8", D), (B, "c8", D), (N, "g8", D) },
                reinforcements = new[] { OnCaptured(0, R, "h8"), OnCaptured(1, B, "c8"), OnCaptured(2, N, "g8") } },
            // Mid-boss: the Dark queen alone — checkmate lines, rains of squares, the purge.
            new Round { nameKo = "IX. 분노의 어둠 여왕", nameEn = "IX. Wrath of the Dark Queen", pieces = new[] {
                (Q, "d8", D) } },
            // Final round: the colossus of pawns, alone.
            new Round { nameKo = "X. 체스 메가트론", nameEn = "X. Chess Megatron", pieces = new[] {
                (M, "e6", 0) } },
        };

        public static int Count => All.Length;
    }
}
