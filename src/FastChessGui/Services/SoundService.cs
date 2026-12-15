using System.Runtime.InteropServices;

namespace FastChessGui.Services;

// Tiny generated-tone sound service (no external audio package). On Windows it
// writes four small WAVs once and plays them asynchronously via winmm PlaySound;
// other platforms are a no-op. Muted skips playback entirely.
public sealed class SoundService
{
    readonly string dir;
    public bool Muted { get; set; }

    public SoundService()
    {
        dir = Path.Combine(FileSystem.AppDataDirectory, "sounds");
        if (OperatingSystem.IsWindows())
        {
            try
            {
                Directory.CreateDirectory(dir);
                Ensure("move.wav", 660, 0.05);
                Ensure("capture.wav", 330, 0.08);
                Ensure("check.wav", 880, 0.12);
                Ensure("end.wav", 220, 0.25);
            }
            catch { }
        }
    }

    public void PlayMove() => Play("move.wav");
    public void PlayCapture() => Play("capture.wav");
    public void PlayCheck() => Play("check.wav");
    public void PlayEnd() => Play("end.wav");

    void Play(string file)
    {
        if (Muted || !OperatingSystem.IsWindows())
            return;
        try { PlaySound(Path.Combine(dir, file), IntPtr.Zero, 0x00020000 | 0x0001); }
        catch { }
    }

    void Ensure(string file, double hz, double seconds)
    {
        var path = Path.Combine(dir, file);
        if (File.Exists(path))
            return;
        const int sampleRate = 22050;
        var samples = (int)(sampleRate * seconds);
        using var w = new BinaryWriter(File.Create(path));
        var dataBytes = samples * 2;
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1); // PCM
        w.Write((short)1); // mono
        w.Write(sampleRate);
        w.Write(sampleRate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8.ToArray());
        w.Write(dataBytes);
        for (var i = 0; i < samples; i++)
        {
            var t = i / (double)sampleRate;
            var env = 1.0 - i / (double)samples;
            var v = Math.Sin(2 * Math.PI * hz * t) * env * 0.35;
            w.Write((short)(v * short.MaxValue));
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);
}
