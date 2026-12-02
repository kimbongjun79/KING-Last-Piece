using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// 무쌍 run log for balancing (design doc king-musou-balance-plan-v0-1 §4 step 1). Every <see cref="SampleEvery"/>
    /// seconds of run time it appends one row to <c>persistentDataPath/musou_runs/run_&lt;date&gt;.csv</c>: time, level,
    /// experience earned, captures by type, pieces alive, damage dealt and taken in the last interval, health and the King's
    /// main stats and items. Boss appearances, boss kills (with their time to kill), level-ups and the run's end (cleared,
    /// or what took the King) go in as event rows as they happen. The file is written as the run goes, so a run left
    /// half-way still keeps its rows.
    /// </summary>
    public sealed class MusouTelemetry
    {
        public const float SampleEvery = 30f;
        /// <summary>Where the run logs go (one CSV per run).</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "musou_runs");
        /// <summary>Inserted into the file names (bot batches running side by side set it so their files never collide).</summary>
        public static string Tag = "";
        public string FilePath { get; }

        readonly MusouDirector director;
        readonly GameManager game;
        readonly int[] kills = new int[6];   // pawn, knight, bishop, rook, queen, other
        readonly Dictionary<EnemyBase, (float at, string name)> bosses = new Dictionary<EnemyBase, (float, string)>();
        readonly StringBuilder line = new StringBuilder(512);
        float nextSample, lastDealt, lastTaken, xpEarned;
        bool finished, broken;
        // Fixed histogram: no per-frame allocation or sorting, and real (not bot-scaled) frame times.
        readonly int[] frameHistogram = new int[2001];
        int frameCount;
        double frameTotal;
        float frameMax;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public MusouTelemetry(MusouDirector director, GameManager game)
        {
            this.director = director;
            this.game = game;
            FilePath = Path.Combine(Folder, $"run_{Tag}{System.DateTime.Now:yyyyMMdd_HHmmss}.csv");
            Write("kind,t,level,xp_earned,strength,kills,pawn,knight,bishop,rook,queen,alive,dealt,dps,taken,hp,max_hp," +
                  "attack_power,damage,attack_speed,range,crit,crit_damage,heavy_mult,items,event,detail,frame_mean_ms,frame_p99_ms,frame_max_ms,frames\n", false);
            nextSample = SampleEvery;
        }

        public void OnXp(float xp) => xpEarned += xp;

        public void OnLevel(int level) => Event("level", level.ToString(Inv));

        public void OnBoss(EnemyBase boss, string name)
        {
            if (boss == null) return;
            bosses[boss] = (director.Elapsed, name);
            Event("boss_spawn", $"{name} hp={boss.MaxHealth:0}");
        }

        public void OnKill(EnemyBase e)
        {
            if (e == null) return;
            int i = e.Type switch
            {
                PieceType.Pawn => 0, PieceType.Knight => 1, PieceType.Bishop => 2, PieceType.Rook => 3, PieceType.Queen => 4, _ => 5,
            };
            kills[i]++;
            if (!bosses.TryGetValue(e, out var b)) return;
            bosses.Remove(e);
            Event("boss_kill", $"{b.name} ttk={director.Elapsed - b.at:0.0}s");
        }

        /// <summary>Called every frame of the run: a row every <see cref="SampleEvery"/> seconds.</summary>
        public void Tick()
        {
            if (finished) return;
            float ms = Time.unscaledDeltaTime * 1000f;
            frameTotal += ms;
            frameMax = Mathf.Max(frameMax, ms);
            frameHistogram[Mathf.Clamp(Mathf.CeilToInt(ms), 0, frameHistogram.Length - 1)]++;
            frameCount++;
            if (director.Elapsed < nextSample) return;
            // The next mark after now (a lab jump of the clock gives one row, not a burst of them).
            nextSample = (Mathf.Floor(director.Elapsed / SampleEvery) + 1f) * SampleEvery;
            Sample("sample", "", "");
        }

        /// <summary>The run ended: a last row with the result (cleared, died to…, or left).</summary>
        public void Finish(string result)
        {
            if (finished) return;
            foreach (var b in bosses) Event("boss_alive", $"{b.Value.name} for {director.Elapsed - b.Value.at:0.0}s");
            Sample("end", result, "");
            finished = true;
        }

        void Event(string name, string detail) => Sample("event", name, detail);

        /// <summary>An extra event row from outside the run (the balancing bot's revives).</summary>
        public void Note(string name, string detail) => Event(name, detail);

        void Sample(string kind, string name, string detail)
        {
            var p = game.Player;
            var r = game.Record;
            if (p == null || r == null) return;
            var s = p.EffectiveStats;
            float dealt = r.damageDealt - lastDealt, taken = r.damageTaken - lastTaken;
            bool row = kind != "event";
            if (row) { lastDealt = r.damageDealt; lastTaken = r.damageTaken; }
            int total = 0;
            foreach (int k in kills) total += k;
            line.Clear();
            line.Append(kind).Append(',').Append(F(director.Elapsed)).Append(',').Append(director.Level).Append(',')
                .Append(F(xpEarned)).Append(',').Append(director.StrengthLevel).Append(',').Append(total);
            for (int i = 0; i < 5; i++) line.Append(',').Append(kills[i]);
            line.Append(',').Append(director.Alive)
                .Append(',').Append(row ? F(dealt) : "").Append(',').Append(row ? F(dealt / SampleEvery) : "")
                .Append(',').Append(row ? F(taken) : "")
                .Append(',').Append(F(p.Health)).Append(',').Append(F(s.maxHealth))
                .Append(',').Append(F(s.attackPower)).Append(',').Append(F(s.damage)).Append(',').Append(F(s.attackSpeed))
                .Append(',').Append(F(s.attackRange)).Append(',').Append(F(s.critChance)).Append(',').Append(F(s.critDamage))
                .Append(',').Append(F(s.heavyDamageMult)).Append(',');
            for (int i = 0; i < p.Items.Count; i++) line.Append(i > 0 ? "|" : "").Append(p.Items[i].id);
            line.Append(',').Append(name).Append(',').Append(detail.Replace(',', ';'));
            if (row && frameCount > 0)
            {
                int target = Mathf.CeilToInt(frameCount * 0.99f), cumulative = 0, p99 = 0;
                for (; p99 < frameHistogram.Length - 1; p99++)
                {
                    cumulative += frameHistogram[p99];
                    if (cumulative >= target) break;
                }
                line.Append(',').Append(F((float)(frameTotal / frameCount))).Append(',').Append(p99)
                    .Append(',').Append(F(frameMax)).Append(',').Append(frameCount);
                System.Array.Clear(frameHistogram, 0, frameHistogram.Length);
                frameCount = 0;
                frameTotal = 0;
                frameMax = 0;
            }
            else line.Append(",,,,");
            line.Append('\n');
            Write(line.ToString(), true);
        }

        static string F(float v) => v.ToString("0.##", Inv);

        void Write(string text, bool append)
        {
            if (broken) return;
            try
            {
                Directory.CreateDirectory(Folder);
                if (append) File.AppendAllText(FilePath, text);
                else File.WriteAllText(FilePath, text);
            }
            catch (System.Exception ex)
            {
                // A log that can't be written must never stop the run.
                broken = true;
                Debug.LogWarning($"[MusouTelemetry] {FilePath}: {ex.Message}");
            }
        }
    }
}
