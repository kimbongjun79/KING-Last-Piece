// Writes the runtime sound table (Assets/Resources/Audio/sound_table.json) from Docs/Sound/sounds_v2.json.
// Run from the repo root:  node Docs/Sound/build_sound_table.js   (or: bun Docs/Sound/build_sound_table.js)
// sounds_v2.json stays the source of truth; never edit sound_table.json by hand.
const fs = require("fs");
const path = require("path");

const root = path.resolve(__dirname, "..", "..");
const src = JSON.parse(fs.readFileSync(path.join(root, "Docs/Sound/sounds_v2.json"), "utf8"));
const out = path.join(root, "Assets/Resources/Audio/sound_table.json");

// Mix numbers taken from sounds_v2.json "mix" (spatial, pitchVariation, ducking).
const mix = {
  minDistance: 6, maxDistance: 45, cullDistance: 20, voiceLimit: 24,
  pitchJitter: 0.05, volumeJitterDb: 1,
  duckDb: -3, duckSeconds: 1.5, duckIds: ["QUEEN_Intro", "GAME_FinalRound"],
  muffleCutoffHz: 1200, muffleDb: -4, muffleRelease: 0.3,
};

const sounds = src.sounds.map((s) => {
  const note = s.note_ko || "";
  return {
    id: s.id,
    category: s.category,
    // Resources-relative folder (Resources/Audio/<dir>/<file>); the player also tries the top folder (Audio/SFX/<file>).
    dir: (s.folder || "").replace(/^Assets\/Audio\/?/, ""),
    loop: !!s.loop,
    variations: Math.max(1, s.variations || 1),
    is3D: s.space === "3D",
    gainDb: s.gainDb || 0,
    maxPerSecond: s.maxPerSecond || 0,
    maxVoices: s.maxVoices || 0,
    priority: parseInt(String(s.priority || "P2").replace("P", ""), 10),
    aliasOf: s.generate === false ? s.aliasOf || "" : "",
    pitchSemitones: s.generate === false ? s.pitchSemitones || 0 : 0,
    reverse: note.includes("역재생"),
    off: note.includes("기본 꺼짐"),
    durationSec: s.durationSec || 0,
  };
});

const table = {
  note: "Generated from Docs/Sound/sounds_v2.json by Docs/Sound/build_sound_table.js (node or bun, from the repo root). Do not edit by hand: change sounds_v2.json and regenerate.",
  version: src.version,
  categoryGain: src.categoryGain,
  mix,
  sounds,
};

fs.mkdirSync(path.dirname(out), { recursive: true });
fs.writeFileSync(out, JSON.stringify(table, null, 1) + "\n", "utf8");
console.log(`wrote ${sounds.length} sounds to ${path.relative(root, out)}`);
