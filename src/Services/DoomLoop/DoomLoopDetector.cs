using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>Folds normalized Pi events into per-signal doom-loop readings — tool-repeat streak, repeated-error fingerprint streak, short name cycles, text similarity and action rate. Bounded by design: const-capped histories plus O(1) state per signal; Build() combines them with per-occurrence accumulation (Phase-10 revision), five-minute no-growth decay, report-only.</summary>
public sealed class DoomLoopDetector : IDoomLoopDetector
{
    private static readonly Regex WhitespaceRun = new(@"\s+", RegexOptions.Compiled);

    // Error noise patterns run on lowercased text — irrelevant variance (§7): timestamps/dates, hex pointers, long digit runs. ponytail: stdlib regex + sha256; tune this list against live false positives when tests land.
    private static readonly Regex[] _errorNoise = { 
        new(@"\b\d{4}[-/.]\d{1,2}(?:[-/.]\d{1,2})?\b|\b\d{1,2}:\d{2}(?::\d{2})?(?:[ap]m)?\b", RegexOptions.Compiled),
        new(@"0[xX][0-9a-fA-F]{3,}", RegexOptions.Compiled),   // hex memory/pointer values.
        new(@"\b\d{4,}\b", RegexOptions.Compiled)             // sizes/offsets — short numbers stay distinct (line 12 vs line 13: intentional). 
    };

    private static readonly Regex TokenRun = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);   // unicode letter/digit tokens, any case.

    private const int MaxCycleHistory = 64;   // ponytail: covers CycleWindow × threshold (worst case 24 names at defaults) with alignment slack — raise only if live sessions show longer chains.
    private const int MaxSegments = 16;       // bounded text history (§12): a long-running session never accumulates the transcript.
    private const int SegmentCapChars = 4096; // ponytail: prefix-truncate for comparison — loop signal lives in repeated text, not its tail.

    private readonly DoomLoopOptions _options;

    // Injectable so unit tests can drive time deterministically — production runs on UTC now.
    private readonly Func<DateTimeOffset> _now;

    // Tool-repeat (Phase 3): key of the previous start frame + its consecutive run (0 until the first start).
    private string? _lastKey;
    private int _streak;

    // Repeated errors: fingerprint of the last failure + how many times it has repeated since a different one.
    private string? _lastErrorFingerprint;
    private int _repeatedErrors;

    // Short cycles (Phase 5): bounded recent tool-name history — const cap covers CycleWindow × threshold with alignment slack, raise only if live sessions show longer chains.
    private readonly List<string> _recentNames = new();
    private int _cycleLength;
    private int _cycleRepeats;

    // Repetitive text (Phase 6): the block still open + bounded closed-block history — a long-running session never accumulates the transcript (§12).
    private AgentActivity? _openKind;
    private readonly StringBuilder _openText = new();
    private readonly List<string> _segments = new();
    private double _textSimilarity;

    private int _repeatedTextBlocks;   // consecutive closed blocks that crossed ThinkingSimilarityThreshold — one trigger per close, resets on a quiet close.

    // Score-decay memory: unix ms when the raw score last grew + its value at growth time (Phase-10 decay).
    private long _scoreTouchedAtMs = long.MinValue;   // MinValue = never grown yet — fresh detectors read zero anyway.
    private int _touchedScore;

    // No progress (Phase 7): start timestamps in unix ms, pruned to the window on every push.
    private readonly List<long> _startTimesMs = new();

    public DoomLoopDetector(DoomLoopOptions? options = null, Func<DateTimeOffset>? now = null) { _options = options ?? new(); _now = now ?? (() => DateTimeOffset.UtcNow); }

    /// <summary>Point-in-time analysis without consuming events — State is the combined score band (Phase 8); Score and SignalSummary explain why.</summary>
    public DoomLoopAnalysis Current => Build();   // sole construction point; Update hands out this same shape.

    public DoomLoopAnalysis Update(AgentProgressEventModel e) { switch (e.Activity) {   // one routing point per signal; every branch stays bounded.
        case AgentActivity.ToolStarted when !string.IsNullOrEmpty(e.ToolName):
            // Only start frames are counted — update/end would recount the same call. Key = tool name + canonically-normalized args, so effectively-identical calls share one streak.
            var key = e.ToolName + '\u0001' + NormalizeArgs(e.ToolArgsJson);   // same tool, effectively-same input -> counts as the repeat of one call.

            if (key == _lastKey) _streak++; else { _lastKey = key; _streak = 1; }
            PushName(e.ToolName);          // cycle history rides start frames only.
            NoteActionTime();              // no-progress rate counts the same starts — one timestamp per call, not per frame.
            break;

        case AgentActivity.Text or AgentActivity.Thinking when e.ProgressType == AgentProgressType.Streaming:   // plain log lines (non-streaming Text) must never enter this branch.
            if (_openKind != null && _openKind.Value != e.Activity) CloseSegment();   // thinking ↔ text kind switch ends the open block — that boundary is a segment edge.

            if (_openText.Length < SegmentCapChars) _openText.Append(e.Message);   // ponytail: prefix-truncate for comparison — loop signal lives in repeated text, not its tail.
            _openKind = e.Activity;
            break;

        case AgentActivity.ToolCompleted when !e.Success:   // failed tool result is the error evidence (Message carries pi's error text as of ReportTool). Session-level Error frames are one-shot diagnostics — no loop material there.
            CloseSegment();
            var fingerprint = FingerprintError(e.Message);
            if (fingerprint == _lastErrorFingerprint) _repeatedErrors++; else { _lastErrorFingerprint = fingerprint; _repeatedErrors = 1; }   // ponytail: consecutive-failure streak, symmetric with the tool-repeat signal — upgrade to a sliding-window frequency count when live data shows interleaved repeats matter.
            break;

        case AgentActivity.CompactionStarted:   // pi context folding makes old text comparisons misleading (§13): drop only comparison state, keep every other diagnostic untouched.
            _openKind = null; _openText.Clear(); _segments.Clear(); _repeatedTextBlocks = 0; _textSimilarity = 0.0;   // comparison state drops together with its trigger counter — evidence is gone, the count must not outlive it.
            break;

        default: 
            CloseSegment();   // anything else (success result, usage, steer, prompt…) just ends an open block without feeding a signal.
            break;
    }

        return Current;
    }

    public void Reset() { _lastKey = null; _streak = 0; _lastErrorFingerprint = null; _repeatedErrors = 0; _recentNames.Clear(); _cycleLength = 0; _cycleRepeats = 0; CloseSegment(); _segments.Clear(); _repeatedTextBlocks = 0; _textSimilarity = 0.0; _scoreTouchedAtMs = long.MinValue; _touchedScore = 0; _startTimesMs.Clear(); }
    // Combined scoring (Phase-10 revision): every threshold accumulates its weight PER OCCURRENCE past the firing point — a single stuck signal reaches critical on its own, no multi-signal gate any more. Bands <40 Normal / 40–69 Suspicious / ≥70 Critical; five quiet minutes without growth decay the score to zero.
    private readonly List<string> _signalNames = new(4);   // reusable — Build() runs per event on a streaming path, keep churn low.

    private static int Units(int value, int threshold) => Math.Max(0, value - threshold + 1);   // occurrences past the first firing point: metric == threshold counts one trigger.

    public DoomLoopAnalysis Build() {   // sole analysis-construction point — Update returns this; Current exposes without consuming.
        long nowMs = _now().ToUnixTimeMilliseconds(); _signalNames.Clear(); int rawScore = 0;

        var u = Units(_streak, _options.ToolRepeatThreshold); if (u > 0 && _options.ToolRepeatPenalty > 0) { rawScore += u * _options.ToolRepeatPenalty; _signalNames.Add("Repeated tool invocation"); }   // per identical-call trigger — one stuck call reaches critical alone now that the gate is gone; a zeroed penalty silences the signal entirely (score, why-report, recovery evidence).

        u = Units(_cycleRepeats, _options.CycleRepeatThreshold); if (u > 0 && _options.CyclePenalty > 0) { rawScore += u * _options.CyclePenalty; _signalNames.Add("Repeated tool cycle"); }   // per short-loop repetition past threshold — co-fires with the identical-call streak by design.
        u = Units(_repeatedErrors, _options.ErrorRepeatThreshold); if (u > 0 && _options.ErrorRepeatPenalty > 0) { rawScore += u * _options.ErrorRepeatPenalty; _signalNames.Add("Repeated error"); }   // per same-fingerprint failure past threshold.

        u = _repeatedTextBlocks; if (u > 0 && _options.SimilarityPenalty > 0) { rawScore += u * _options.SimilarityPenalty; _signalNames.Add("Similar reasoning"); }   // per repeated text/thinking block — the counter only increments on crossing closes, so a generation loop emitting one output reaches critical alone.

        u = Units(_startTimesMs.Count, _options.NoProgressActionThreshold); if (u > 0 && _options.NoProgressPenalty > 0) { rawScore += u * _options.NoProgressPenalty; _signalNames.Add("No meaningful progress"); }   // per in-window start past threshold — a fast busy session scales with its own rate.
        if (rawScore > _touchedScore) { _scoreTouchedAtMs = nowMs; _touchedScore = rawScore; }   // growth event restarts the decay clock — a steady or shrinking score does not.
        int finalScore = Math.Min(95, _scoreTouchedAtMs == long.MinValue || nowMs - _scoreTouchedAtMs < 300_000L ? rawScore : 0);   // five quiet minutes without growth zero the score (Phase-10 decay).

        var state = finalScore >= _options.CriticalScoreThreshold ? DoomLoopState.Critical : finalScore >= 40 ? DoomLoopState.Suspicious : DoomLoopState.Normal;   // band on post-decay score — a single stuck signal reaches critical by itself, the multi-signal gate is gone.

        var whyBuilder = new StringBuilder("Score: ").Append(finalScore); if (_signalNames.Count > 0) { var nl = (char) 10; whyBuilder.Append(nl).Append(nl).Append("Signals:").Append(nl); foreach (var s in _signalNames) { whyBuilder.Append('-').Append(' ').Append(s).Append(nl); } }   // exact ticket report format — header on its own line, then one line per fired signal.
        return new(state, _streak, _repeatedErrors, _cycleLength, _cycleRepeats, _textSimilarity, _startTimesMs.Count, finalScore, whyBuilder.ToString());   // gate count dropped with the gate (Phase-10 revision).
    }

    private void PushName(string name) { _recentNames.Add(name); if (_recentNames.Count > MaxCycleHistory) _recentNames.RemoveAt(0); ScanForCycle(); }   // ponytail: List removeAt(0) is O(n) at a const cap — fine, ring buffer only if profiling says so.

    private void ScanForCycle() {   // best period = most full repetitions ending at the tail; ties go to the shortest period (ascending scan + strict >).
        int n = _recentNames.Count;
        int length = 0, repeats = 0;
        for (int p = 1; p <= Math.Min(_options.CycleWindow, n / 2); p++) { var occ = CountRepetitions(p); if (occ > repeats) { length = p; repeats = occ; } }

        _cycleLength = length;   // raw reading even below threshold — Phase 8 applies CycleRepeatThreshold.
        _cycleRepeats = repeats;
    }
    private int CountRepetitions(int p) {   // Consecutive full repetitions of period-p blocks ending at the last complete one — trailing partial ignored; a deviation in completed names drops it.
        var blocks = _recentNames.Count / p;
        if (blocks < 2 || !BlockEquals(blocks - 2, blocks - 1, p)) return 0;   // live period requires the two full periods at the tail to match.

        var run = 2; for (var b = blocks - 3; b >= 0 && BlockEquals(b, b + 1, p); b--) run++;
        return run;
    }

    private bool BlockEquals(int a, int b, int p) { for (int j = 0; j < p; j++) if (!string.Equals(_recentNames[a * p + j], _recentNames[b * p + j], StringComparison.Ordinal)) return false; return true; }

    // Closes the open block into history when it carries text — non-empty only; empty deltas carry no signal.
    private void CloseSegment() {   // ponytail: O(K × bigrams) at const K per close — trivially cheap.
        string? seg = null;
        if (_openKind is not null && _openText.Length > 0) { var t = _openText.ToString().Trim(); if (t.Length > 0) seg = t; }

        _openKind = null; _openText.Clear();   // state drops even when the block was empty — that IS the close.
        if (seg is not null) { 
            _segments.Add(seg); while (_segments.Count > MaxSegments) _segments.RemoveAt(0); 
            double best = 0.0; for (int i = 0; i < _segments.Count - 1; i++) { var d = DiceSimilarity(_segments[i], seg); if (d > best) best = d; }   // latest block vs every earlier one in the window — "is this new reasoning a repeat?"
            _textSimilarity = best;             // supporting evidence only — Phase 8 applies ThinkingSimilarityThreshold.
            if (best >= _options.ThinkingSimilarityThreshold) { _repeatedTextBlocks++; } else { _repeatedTextBlocks = 0; }   // per-occurrence trigger — a generation loop emitting one output accumulates to critical alone.
        } 
    }

    private static double DiceSimilarity(string a, string b) {   // ponytail: word-bigram dice coefficient on lowercased tokens — stdlib only; upgrade to char n-grams if live text shows it too coarse.
        var ca = TokenBigramCounts(a); 
        if (ca.Count == 0) return 0.0;

        var cb = TokenBigramCounts(b); 
        if (cb.Count == 0) return 0.0;          // fewer than two tokens on one side — a short fragment is not repetition evidence by itself.

        double inter = 0, totalA = 0, totalB = 0; 
        foreach (var kv in ca) { totalA += kv.Value; if (cb.TryGetValue(kv.Key, out var other)) inter += Math.Min((double)kv.Value, other); }
        foreach (var kv in cb) totalB += kv.Value; 
        return 2 * inter / (totalA + totalB);
    }

    private static Dictionary<string,int> TokenBigramCounts(string s) {   // lowercased unicode tokens → consecutive bigrams as multiset (§10).
        var matches = TokenRun.Matches(s.ToLowerInvariant()); 
        if (matches.Count < 2) return new(); 

        var counts = new Dictionary<string,int>(StringComparer.Ordinal);
        for (int i = 0; i + 1 < matches.Count; i++) { string key = matches[i].Value + (char) 1 + matches[i+1].Value; int existing; if (!counts.TryGetValue(key, out existing)) existing = 0; counts[key] = existing + 1; }
        return counts;
    }

    private string FingerprintError(string message) {   // normalized sha-256 prefix — equal fingerprint == effectively the same failure (§7); failed results are rare compared to streaming deltas.
        if (string.IsNullOrWhiteSpace(message)) return "";

        var s = message.ToLowerInvariant(); 
        foreach (var rx in _errorNoise) s = rx.Replace(s, "");   // irrelevant variance: timestamps/dates, hex pointers, long digit runs — short numbers stay distinct on purpose.
        s = WhitespaceRun.Replace(s, " ").Trim(); 

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16);   // first 16 hex chars — collision space is more than enough for a per-session repeat key.
    }

    private void NoteActionTime() {   // ponytail: time-pruning + hard-cap double-guards runaway start rates — beyond threshold exactness is moot (signal fires anyway).
        var nowMs = _now().ToUnixTimeMilliseconds(); 
        long floor = nowMs - (long)_options.NoProgressTimeThreshold.TotalMilliseconds;

        while (_startTimesMs.Count > 0 && _startTimesMs[0] < floor) _startTimesMs.RemoveAt(0);   // O(n) pops at bounded size — fine.
        _startTimesMs.Add(nowMs); 
        var hardCap = _options.NoProgressActionThreshold * 4; if (_startTimesMs.Count > hardCap) _startTimesMs.RemoveRange(0, _startTimesMs.Count - hardCap);   // keep newest only.
    }

    private static string NormalizeArgs(string? args) {   // canonical JSON text — effectively-identical calls hash identically regardless of key order/formatting (Phase 3 preserved).
        if (string.IsNullOrWhiteSpace(args)) return ""; 
        try { using var doc = JsonDocument.Parse(args); var sb = new StringBuilder(); AppendCanonical(doc.RootElement, sb); return sb.ToString(); } catch (JsonException) { /* malformed payload — empty canonical form; two garbage payloads on the same tool name still group. */ return ""; }
    }

    // Recursive: key-sorted objects, original-order arrays into one shared builder — args are small so O(n² log n) at child lookups is fine here (ponytail).
    private static void AppendCanonical(JsonElement e, StringBuilder sb) {
        switch (e.ValueKind) {   // recursive; key-sorted objects.
            case JsonValueKind.Object:
                var names = new List<string>(); foreach (var p0 in e.EnumerateObject()) names.Add(p0.Name);
                names.Sort((a, b) => string.CompareOrdinal(a, b));   // deterministic key order — culture-independent.
                sb.Append('{'); for (int i = 0; i < names.Count; i++) { if (i > 0) sb.Append(','); var prop = e.GetProperty(names[i]); sb.Append('"').Append(names[i]).Append(':').Append('"'); AppendCanonical(prop, sb); } sb.Append('}'); break;   // property order is the only thing we normalize.
            case JsonValueKind.Array:
                sb.Append('['); for (int i = 0; i < e.GetArrayLength(); i++) { if (i > 0) sb.Append(','); AppendCanonical(e[i], sb); } sb.Append(']'); break;   // arrays keep original order — position is meaning.
            default:
                sb.Append(e.GetRawText()); break;    // primitives/null as raw JSON text — deterministic per parsed value.
        }
    }
}
