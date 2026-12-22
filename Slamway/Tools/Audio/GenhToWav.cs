// Turns .GENH files holding PlayStation ADPCM into 16-bit .wav files, all brought to one average loudness.
// Build:  csc /o /r:System.Core.dll GenhToWav.cs      Use:  GenhToWav <folder in> <folder out> <rms, 0 to 1>
using System;
using System.IO;
using System.Threading.Tasks;

static class GenhToWav
{
    static readonly int[] A = { 0, 60, 115, 98, 122 }, B = { 0, 0, -52, -55, -60 };

    static int Main(string[] args)
    {
        Directory.CreateDirectory(args[1]);
        double wanted = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
        int failed = 0;
        Parallel.ForEach(Directory.GetFiles(args[0], "*.GENH"), new ParallelOptions { MaxDegreeOfParallelism = 6 }, file =>
        {
            try { Convert(file, Path.Combine(args[1], Path.GetFileNameWithoutExtension(file) + ".wav"), wanted); }
            catch (Exception e) { System.Threading.Interlocked.Increment(ref failed); Console.WriteLine("FAILED " + Path.GetFileName(file) + ": " + e.Message); }
        });
        return failed;
    }

    static void Convert(string file, string output, double wanted)
    {
        byte[] d = File.ReadAllBytes(file);
        if (d[0] != 'G' || d[1] != 'E' || d[2] != 'N' || d[3] != 'H') throw new Exception("not a GENH file");
        int channels = BitConverter.ToInt32(d, 4), step = BitConverter.ToInt32(d, 8), rate = BitConverter.ToInt32(d, 12), frames = BitConverter.ToInt32(d, 20), codec = BitConverter.ToInt32(d, 24), start = BitConverter.ToInt32(d, 28);
        if (codec != 0 || channels < 1 || channels > 2 || step < 16 || step % 16 != 0) throw new Exception("unknown kind " + codec + "/" + channels + "/" + step);
        frames = Math.Min(frames, (int)((long)(d.Length - start) / (16 * channels) * 28));
        var pcm = new double[frames * channels];
        int badBlocks = 0;
        for (int c = 0; c < channels; c++)
        {
            double p1 = 0, p2 = 0;
            for (int block = 0; block * 28 < frames; block++)
            {
                int at = start + block * 16 / step * step * channels + c * step + block * 16 % step;
                if (at + 16 > d.Length) break;
                int filter = d[at] >> 4, shift = d[at] & 15;
                if (filter > 4 || shift > 12) { badBlocks++; filter = 0; shift = 12; }
                for (int i = 0; i < 28; i++)
                {
                    int nibble = d[at + 2 + i / 2] >> (i % 2 * 4) & 15;
                    double s = ((short)(nibble << 12) >> shift) + (p1 * A[filter] + p2 * B[filter]) / 64.0;
                    p2 = p1; p1 = s;
                    int n = block * 28 + i;
                    if (n < frames) pcm[n * channels + c] = s;
                }
            }
        }
        double sum = 0, peak = 1;
        foreach (double s in pcm) { sum += s * s; peak = Math.Max(peak, Math.Abs(s)); }
        double rms = Math.Sqrt(sum / pcm.Length) / 32768, gain = Math.Min(wanted / Math.Max(rms, 1e-6), 32000 / peak);
        using (var w = new BinaryWriter(File.Create(output)))
        {
            int bytes = pcm.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            var raw = new byte[bytes];
            for (int i = 0; i < pcm.Length; i++) { short s = (short)Math.Max(-32768, Math.Min(32767, Math.Round(pcm[i] * gain))); raw[i * 2] = (byte)s; raw[i * 2 + 1] = (byte)(s >> 8); }
            w.Write(raw);
        }
        Console.WriteLine("{0}: {1:F0} s, rms {2:F3}, peak {3:F2}, gain {4:F2}, odd blocks {5}", Path.GetFileNameWithoutExtension(file), frames / (double)rate, rms, peak / 32768, gain, badBlocks);
    }
}
