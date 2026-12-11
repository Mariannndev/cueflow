using Cueflow.Audio;
using Cueflow.Core;
using NAudio.Vorbis;
using NAudio.Wave;

namespace Cueflow.Lyrics;

/// <summary>
/// "Sync automatically" for plain lyrics: a lightweight, local and deliberately approximate estimate.
/// It measures energy in the voice band (≈300–3400 Hz) over the song, finds where singing probably starts
/// and ends and where the long pauses are, then spreads the lines over the "busy" time by their syllable
/// counts and snaps each line start to the nearest onset. No models, no network. Good enough to follow
/// along; the per-song timing offset fixes the rest. The result is labelled as approximate.
/// </summary>
internal static class AutoSync
{
    public const string SourceName = "Auto-sync";
    public const double Rate = 20;                 // envelope frames per second
    private const int VoiceLo = 12, VoiceHi = 24;  // LoopbackAnalyzer bands covering ≈300–3400 Hz

    public static bool IsApproximate(LyricsDoc doc) => doc.Source == SourceName;

    /// <summary>Voice-band energy of a live analyzer frame (for <see cref="LiveEnvelope"/>).</summary>
    public static float VoiceEnergy(in AudioFrame f)
    {
        if (f.IsIdle || f.Bands is not { Length: > VoiceHi }) return 0;
        float v = 0;
        for (int b = VoiceLo; b < VoiceHi; b++) v += f.Bands[b];
        v /= VoiceHi - VoiceLo;
        // Kicks and bass lines leak into the low voice bands: discount a little of the bass.
        return Math.Max(0, v - 0.25f * f.Bass);
    }

    /// <summary>
    /// Decodes a local file and returns its voice-band envelope (<see cref="Rate"/> frames/s, NaN = unknown).
    /// A one-pole band-pass over a mono mix; a 4-minute song takes about a second.
    /// </summary>
    public static float[]? EnvelopeFromFile(string path, CancellationToken ct)
    {
        try
        {
            using WaveStream reader = Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
                ? new VorbisWaveReader(path) : new MediaFoundationReader(path);
            var samples = reader.ToSampleProvider();
            int ch = samples.WaveFormat.Channels, sr = samples.WaveFormat.SampleRate;
            int hop = (int)(sr / Rate);
            var hp = NAudio.Dsp.BiQuadFilter.HighPassFilter(sr, 300, 0.707f);
            var lp = NAudio.Dsp.BiQuadFilter.LowPassFilter(sr, 3400, 0.707f);
            var buf = new float[hop * ch * 8];
            var env = new List<float>((int)(reader.TotalTime.TotalSeconds * Rate) + 8);
            double acc = 0; int n = 0;
            int read;
            while ((read = samples.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                for (int i = 0; i + ch <= read; i += ch)
                {
                    float m = 0;
                    for (int c = 0; c < ch; c++) m += buf[i + c];
                    m = lp.Transform(hp.Transform(m / ch));
                    acc += m * m;
                    if (++n == hop) { env.Add((float)Math.Sqrt(acc / n)); acc = 0; n = 0; }
                }
            }
            return env.Count > Rate * 5 ? env.ToArray() : null;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log.Warn($"Auto-sync: could not decode {Path.GetFileName(path)}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Timed lines for <paramref name="doc"/>'s text. <paramref name="envelope"/> may be null or partly NaN
    /// (parts of a streamed song not heard yet): those stretches count as "probably singing".
    /// </summary>
    public static LyricsDoc Estimate(LyricsDoc doc, TimeSpan duration, float[]? envelope)
    {
        var lines = doc.Lines;
        double dur = duration.TotalSeconds;
        if (envelope is { Length: > 0 }) dur = Math.Max(dur, envelope.Length / Rate);
        if (dur < 10 || lines.Count == 0) return doc;
        int frames = (int)(dur * Rate);

        // 1. Smoothed, normalized voice activity per frame; NaN → unknown.
        var act = new double[frames];
        var onset = new double[frames];
        bool haveAudio = envelope is not null && envelope.Count(v => !float.IsNaN(v)) > Rate * 20;
        double singStart, singEnd;
        bool fullyHeard = false;
        if (haveAudio)
        {
            var e = new double[frames];
            for (int i = 0; i < frames; i++) e[i] = i < envelope!.Length && !float.IsNaN(envelope[i]) ? envelope[i] : double.NaN;
            var known = e.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToArray();
            double p20 = known[(int)(known.Length * 0.2)], p95 = Math.Max(1e-9, known[(int)(known.Length * 0.95)]);
            var smooth = Smooth(e, (int)(Rate * 0.4));
            for (int i = 0; i < frames; i++)
                act[i] = double.IsNaN(smooth[i]) ? double.NaN : Math.Clamp((smooth[i] - p20) / Math.Max(1e-9, p95 - p20), 0, 1);
            // Not heard yet: assume the song goes on as busy as the part that was heard.
            var heard = act.Where(v => !double.IsNaN(v)).ToArray();
            double typical = heard.Length == 0 ? 0.6 : heard.Average();
            int lastHeard = Array.FindLastIndex(act, v => !double.IsNaN(v));
            fullyHeard = heard.Length >= frames * 0.9;
            for (int i = 0; i < frames; i++) if (double.IsNaN(act[i])) act[i] = typical;
            for (int i = 2; i < frames; i++)
                onset[i] = double.IsNaN(e[i]) || double.IsNaN(e[i - 2]) ? 0 : Math.Max(0, e[i] - e[i - 2]) / p95;
            // Singing span: first/last place where activity holds above the threshold for ~1.5 s.
            singStart = FindSustained(act, 0.45, (int)(Rate * 1.5), forward: true) / Rate;
            singEnd = FindSustained(act, 0.45, (int)(Rate * 1.5), forward: false) / Rate;
            // The end was not heard: fall back to the usual outro length.
            if (lastHeard < frames - Rate * 20) singEnd = Math.Max(lastHeard / Rate, dur - Math.Min(15, dur * 0.08));
            // Most songs don't open with vocals: don't believe a start in the first 3 s unless audio was there.
            if (singEnd - singStart < dur * 0.4) { singStart = dur * 0.06; singEnd = dur * 0.94; }
        }
        else
        {
            Array.Fill(act, 1.0);
            singStart = Math.Min(12, dur * 0.07);
            singEnd = dur - Math.Min(15, dur * 0.08);
        }

        // 2. Weight per line: syllables for sung lines; stanza breaks (empty lines) take a short pause.
        var weights = lines.Select(l => l.IsEmpty ? 0.0 : 1.5 + Syllables(l.Text) + 0.6 * l.Adlibs.Sum(Syllables)).ToArray();
        double total = Math.Max(1e-6, weights.Sum());

        // 3. Map "lyric progress" onto busy time: quiet stretches advance the lyrics slowly.
        int a = (int)(singStart * Rate), b = Math.Max(a + 1, Math.Min(frames, (int)(singEnd * Rate)));
        var cum = new double[b - a + 1];
        for (int i = a; i < b; i++) cum[i - a + 1] = cum[i - a] + 0.15 + act[i];
        double busy = cum[^1];

        var times = new double[lines.Count];
        double acc = 0;
        for (int k = 0; k < lines.Count; k++)
        {
            double target = acc / total * busy;
            int lo = 0, hi = cum.Length - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (cum[mid] < target) lo = mid + 1; else hi = mid; }
            double t = (a + lo) / Rate;
            // 4. Snap to the strongest onset nearby (a line usually starts on a fresh breath).
            if (haveAudio && !lines[k].IsEmpty) t = Snap(onset, t, 0.7);
            times[k] = t;
            acc += weights[k];
        }
        // 5. With the whole song heard, align lines to the sung phrases (runs of voice between breaths) when there are
        //    enough of them: lines keep their order, each starts a phrase, and the choice that best matches
        //    "share of syllables sung so far" to "share of singing time so far" wins (dynamic programming).
        if (haveAudio && fullyHeard)
            AlignToPhrases(lines, weights, act, a, b, times);
        for (int k = 1; k < times.Length; k++) times[k] = Math.Max(times[k], times[k - 1] + 0.3);

        var timed = lines.Select((l, k) => new LyricLine(TimeSpan.FromSeconds(times[k]), l.Text, l.Adlibs)).ToList();
        Log.Info($"Auto-sync: {lines.Count} lines over {singStart:0.0}–{singEnd:0.0}s of {dur:0}s (audio={(haveAudio ? "yes" : "no")})");
        return new LyricsDoc(timed, true, SourceName, doc.SourceId, doc.Title, doc.Artist);
    }

    private static void AlignToPhrases(IReadOnlyList<LyricLine> lines, double[] weights, double[] act, int a, int b, double[] times)
    {
        // Phrase starts: activity rises over the threshold after at least ~0.3 s below it.
        const double on = 0.4;
        int gap = (int)(Rate * 0.3);
        var starts = new List<int>();
        int below = gap;
        for (int i = a; i < b; i++)
        {
            if (act[i] >= on) { if (below >= gap) starts.Add(i); below = 0; }
            else below++;
        }
        var sung = Enumerable.Range(0, lines.Count).Where(k => !lines[k].IsEmpty).ToArray();
        int n = sung.Length, m = starts.Count;
        if (n < 2 || m < n || m > n * 6) return;

        // Progress measures: syllables before each line, singing time before each phrase start.
        double total = weights.Sum();
        var lineP = new double[n];
        double accW = 0;
        for (int k = 0, s = 0; k < lines.Count; k++)
        {
            if (!lines[k].IsEmpty) lineP[s++] = accW / total;
            accW += weights[k];
        }
        var activeBefore = new double[b - a + 1];
        for (int i = a; i < b; i++) activeBefore[i - a + 1] = activeBefore[i - a] + (act[i] >= on ? 1 : 0);
        double activeTotal = Math.Max(1, activeBefore[^1]);
        var phraseP = starts.Select(f => activeBefore[f - a] / activeTotal).ToArray();

        // dp[k, j]: best cost with line k starting phrase j (phrases strictly increasing).
        var dp = new double[n, m];
        var from = new int[n, m];
        for (int j = 0; j < m; j++) dp[0, j] = Cost(0, j);
        for (int k = 1; k < n; k++)
        {
            double best = double.MaxValue; int arg = -1;
            for (int j = 0; j < m; j++)
            {
                dp[k, j] = arg < 0 ? double.MaxValue : best + Cost(k, j);
                from[k, j] = arg;
                if (dp[k - 1, j] < best) { best = dp[k - 1, j]; arg = j; }
            }
        }
        int end = -1; double min = double.MaxValue;
        for (int j = 0; j < m; j++) if (dp[n - 1, j] < min) { min = dp[n - 1, j]; end = j; }
        if (end < 0 || min == double.MaxValue) return;
        for (int k = n - 1; k >= 0; k--)
        {
            times[sung[k]] = starts[end] / Rate;
            end = from[k, end];
            if (k > 0 && end < 0) return;
        }
        // Stanza breaks sit halfway into the pause before the next line.
        for (int k = 0; k < lines.Count; k++)
            if (lines[k].IsEmpty && k > 0 && k + 1 < lines.Count) times[k] = (times[k - 1] + times[k + 1]) / 2;

        double Cost(int k, int j)
        {
            double d = lineP[k] - phraseP[j];
            return d * d * 400 + 0.02; // small per-line cost keeps lines on phrase starts instead of skipping
        }
    }

    private static double[] Smooth(double[] x, int radius)
    {
        var y = new double[x.Length];
        for (int i = 0; i < x.Length; i++)
        {
            double s = 0; int n = 0;
            for (int j = Math.Max(0, i - radius); j <= Math.Min(x.Length - 1, i + radius); j++)
                if (!double.IsNaN(x[j])) { s += x[j]; n++; }
            y[i] = n == 0 ? double.NaN : s / n;
        }
        return y;
    }

    private static int FindSustained(double[] act, double threshold, int hold, bool forward)
    {
        int run = 0;
        if (forward)
        {
            for (int i = 0; i < act.Length; i++)
            {
                run = act[i] >= threshold ? run + 1 : 0;
                if (run >= hold) return i - hold + 1;
            }
            return 0;
        }
        for (int i = act.Length - 1; i >= 0; i--)
        {
            run = act[i] >= threshold ? run + 1 : 0;
            if (run >= hold) return i + hold - 1;
        }
        return act.Length - 1;
    }

    private static double Snap(double[] onset, double t, double window)
    {
        int c = (int)(t * Rate), r = (int)(window * Rate);
        int best = c; double bestScore = 0;
        for (int i = Math.Max(0, c - r); i <= Math.Min(onset.Length - 1, c + r); i++)
        {
            // Prefer onsets close to the estimate.
            double score = onset[i] * (1 - 0.5 * Math.Abs(i - c) / Math.Max(1, r));
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return bestScore > 0.05 ? best / Rate : t;
    }

    /// <summary>Rough syllable count: vowel groups (Latin and Cyrillic), at least one per word.</summary>
    public static int Syllables(string text)
    {
        int count = 0;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int groups = 0; bool inVowel = false;
            foreach (var ch in word.ToLowerInvariant())
            {
                bool v = "aeiouyàáâäèéêëìíîïòóôöùúûüаеєиіїоуюяэыё".Contains(ch);
                if (v && !inVowel) groups++;
                inVowel = v;
            }
            if (word.Length > 2 && word.EndsWith('e') && groups > 1) groups--;
            count += Math.Max(1, groups);
        }
        return count;
    }
}

/// <summary>
/// Records the voice-band envelope of the song that is playing, by song position, from the loopback analyzer.
/// Used by auto-sync for streamed songs (no file to decode): the more of the song was heard, the better.
/// </summary>
internal sealed class LiveEnvelope
{
    private float[] _env = Array.Empty<float>();
    private string? _key;

    public void Reset(string? key, TimeSpan duration)
    {
        _key = key;
        int n = duration > TimeSpan.Zero ? (int)(duration.TotalSeconds * AutoSync.Rate) + 1 : 0;
        _env = new float[Math.Min(n, (int)(AutoSync.Rate * 60 * 30))];
        Array.Fill(_env, float.NaN);
    }

    public string? Key => _key;

    public void Add(TimeSpan position, float energy)
    {
        int i = (int)(position.TotalSeconds * AutoSync.Rate);
        if (i >= 0 && i < _env.Length) _env[i] = energy;
    }

    /// <summary>Share of the song heard so far (0..1).</summary>
    public double Coverage => _env.Length == 0 ? 0 : _env.Count(v => !float.IsNaN(v)) / (double)_env.Length;

    public float[]? Snapshot() => _env.Length == 0 ? null : (float[])_env.Clone();
}
