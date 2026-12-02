using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// Import defaults for new clips under Resources/Audio (only when a file arrives without import settings, so later
    /// hand tweaks stay): music and ambience stream (long loops, no 15 MB decoded copies), effects decompress on load
    /// (instant start, readable for the reversed alias), and ids the sound table marks 3D are forced to mono.
    /// </summary>
    sealed class SoundImport : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Audio/";
        const string TablePath = Root + "sound_table.json";

        static Dictionary<string, SoundEntry> table;

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root, System.StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            if (!importer.importSettingsMissing) return;

            string name = Path.GetFileNameWithoutExtension(assetPath);
            var e = Find(name) ?? Find(StripVariation(name));
            bool longForm = e != null
                ? (e.category == "music" && e.loop) || e.category == "ambience"
                : assetPath.Contains("/Music/") || assetPath.Contains("/Ambience/");

            var s = importer.defaultSampleSettings;
            s.loadType = longForm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = longForm ? 0.7f : 0.85f;
            importer.defaultSampleSettings = s;
            importer.forceToMono = e != null && e.is3D;
            importer.loadInBackground = longForm;
        }

        /// <summary>"HIT_Light_02" → "HIT_Light" (variation files).</summary>
        static string StripVariation(string name)
        {
            int u = name.LastIndexOf('_');
            return u > 0 && u == name.Length - 3 && char.IsDigit(name[u + 1]) && char.IsDigit(name[u + 2]) ? name.Substring(0, u) : name;
        }

        static SoundEntry Find(string id)
        {
            if (table == null)
            {
                table = new Dictionary<string, SoundEntry>();
                if (File.Exists(TablePath))
                {
                    var data = JsonUtility.FromJson<SoundTableData>(File.ReadAllText(TablePath));
                    if (data?.sounds != null)
                        foreach (var e in data.sounds)
                            if (e != null && !string.IsNullOrEmpty(e.id)) table[e.id] = e;
                }
            }
            return table.TryGetValue(id, out var found) ? found : null;
        }
    }
}
