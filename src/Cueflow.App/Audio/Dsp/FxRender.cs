using System.Globalization;
using Cueflow.Core;
using NAudio.Wave;

namespace Cueflow.Audio.Dsp;

/// <summary>Diagnostics: renders a file through a preset (as local playback would) and prints levels.</summary>
internal static class FxRender
{
    public static int Run(string input, string output, string preset, float? pitch)
    {
        var s = new EffectsSettings();
        EffectsEngine.Fill(s, preset);
        if (pitch is float p) { s.Pitch = p; s.Enabled = true; }
        var engine = new EffectsEngine(s);
        using var reader = new MediaFoundationReader(input);
        var fx = engine.Wrap(reader.ToSampleProvider());
        var buf = new float[fx.WaveFormat.SampleRate * 2];
        long frames = 0; double sum = 0; float peak = 0; bool bad = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using (var w = new WaveFileWriter(output, WaveFormat.CreateIeeeFloatWaveFormat(fx.WaveFormat.SampleRate, 2)))
        {
            int n;
            while ((n = fx.Read(buf, 0, buf.Length)) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    float v = buf[i];
                    if (!float.IsFinite(v)) { bad = true; v = 0; }
                    sum += v * v; peak = Math.Max(peak, Math.Abs(v));
                }
                frames += n / 2;
                w.WriteSamples(buf, 0, n);
            }
        }
        double secs = frames / (double)fx.WaveFormat.SampleRate;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{preset}: in {reader.TotalTime.TotalSeconds:F2}s out {secs:F2}s rms {Math.Sqrt(sum / Math.Max(1, frames * 2)):F4} peak {peak:F3} nan={bad} cpu {sw.Elapsed.TotalMilliseconds / Math.Max(0.001, secs) / 10:F2}% of realtime"));
        return 0;
    }
}
