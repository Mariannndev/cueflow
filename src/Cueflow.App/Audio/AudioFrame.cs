namespace Cueflow.Audio;

/// <summary>
/// One analysed audio snapshot for renderers. All values are normalised 0..1 and already
/// multiplied by the silence fade, so renderers can draw them directly.
/// </summary>
internal readonly record struct AudioFrame(
    float Level,        // overall loudness
    float Bass,         // sub-bass / kick band, 20–120 Hz
    float Mid,          // 250 Hz – 2 kHz
    float High,         // 2 – 12 kHz
    float Pulse,        // kick impulse: jumps to 1 on a beat, decays in ~0.2 s
    float Fade,         // 1 while audio is present, ramps to 0 over ~1.2 s of silence
    bool IsIdle,        // silent and fully faded out: renderers should stop (0 FPS)
    float[] Bands)      // log-spaced spectrum, AudioAnalyzer.BandCount bins
{
    public static AudioFrame Silent { get; } = new(0, 0, 0, 0, 0, 0, true, new float[LoopbackAnalyzer.BandCount]);
}
