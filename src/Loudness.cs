using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Xanyap
{
    /// <summary>Makes a finished recording louder. Works on the 16 bit mono WAV files that Recorder writes.</summary>
    static class Loudness
    {
        const int HeaderBytes = 44, FrameSamples = 2205; // 50 ms
        const double SpeechTarget = 0.16;  // average level of a clear voice message, about -16 dB
        const double MaxBoost = 8;         // more than this mostly boosts room noise
        const double Silence = 0.0015;

        /// <param name="volume">1 leaves the volume as it is.</param>
        /// <param name="auto">Also lifts quiet voices to a normal level first.</param>
        public static void Apply(string wav, double volume, bool auto)
        {
            using (var file = new FileStream(wav, FileMode.Open, FileAccess.ReadWrite))
            {
                double gain = volume * (auto ? AutoGain(file) : 1);
                if (Math.Abs(gain - 1) < 0.01) return;

                var chunk = new byte[FrameSamples * 2];
                long position = HeaderBytes;
                int read;
                while ((read = ReadFrame(file, position, chunk)) > 0)
                {
                    for (int i = 0; i + 1 < read; i += 2)
                    {
                        short s = (short)(Limit(BitConverter.ToInt16(chunk, i) / 32768.0 * gain) * 32767);
                        chunk[i] = (byte)s;
                        chunk[i + 1] = (byte)(s >> 8);
                    }
                    file.Position = position;
                    file.Write(chunk, 0, read);
                    position += read;
                }
            }
        }

        static double AutoGain(FileStream file)
        {
            var frames = new List<double>();
            var chunk = new byte[FrameSamples * 2];
            long position = HeaderBytes;
            int read;
            while ((read = ReadFrame(file, position, chunk)) > 1)
            {
                double sum = 0;
                for (int i = 0; i + 1 < read; i += 2)
                {
                    double s = BitConverter.ToInt16(chunk, i) / 32768.0;
                    sum += s * s;
                }
                frames.Add(Math.Sqrt(sum / (read / 2)));
                position += read;
            }
            if (frames.Count == 0) return 1;
            double loudest = frames.Max();
            if (loudest < Silence) return 1;
            // Measure only the talking, so pauses don't make the voice look quieter than it is.
            double speech = Math.Sqrt(frames.Where(f => f > loudest * 0.15).Average(f => f * f));
            return Math.Max(1, Math.Min(MaxBoost, SpeechTarget / speech));
        }

        /// <summary>Rounds off loud peaks instead of letting them crackle.</summary>
        static double Limit(double x)
        {
            const double knee = 0.7, room = 0.28;
            double size = Math.Abs(x);
            return size <= knee ? x : Math.Sign(x) * (knee + room * Math.Tanh((size - knee) / room));
        }

        static int ReadFrame(FileStream file, long position, byte[] chunk)
        {
            file.Position = position;
            int total = 0, read;
            while (total < chunk.Length && (read = file.Read(chunk, total, chunk.Length - total)) > 0) total += read;
            return total;
        }
    }
}
