using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Xanyap
{
    /// <summary>Records the default microphone to a WAV file (44.1 kHz, mono, 16 bit).</summary>
    sealed class Recorder
    {
        const int SampleRate = 44100;
        const int BufferBytes = SampleRate * 2 / 20; // 50 ms
        const int BufferCount = 8;
        const int WHDR_DONE = 1;
        const int WAVE_MAPPED = 4;
        const int CALLBACK_EVENT = 0x50000;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct WaveFormat
        {
            public short Tag, Channels;
            public int Rate, BytesPerSec;
            public short BlockAlign, Bits, Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WaveHdr
        {
            public IntPtr Data;
            public int Length, Recorded;
            public IntPtr User;
            public int Flags, Loops;
            public IntPtr Next, Reserved;
        }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, IntPtr device, ref WaveFormat f, IntPtr callback, IntPtr instance, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInStop(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(IntPtr id, out DeviceCaps caps, int size);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DeviceCaps
        {
            public short Maker, Product;
            public int Driver;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Formats;
            public short Channels, Reserved;
        }

        /// <summary>Names as Windows reports them here, cut to 31 characters.</summary>
        public static List<string> Microphones()
        {
            var names = new List<string>();
            for (int i = 0; i < waveInGetNumDevs(); i++)
            {
                DeviceCaps caps;
                names.Add(waveInGetDevCapsW(new IntPtr(i), out caps, Marshal.SizeOf(typeof(DeviceCaps))) == 0 ? caps.Name : "");
            }
            return names;
        }

        static readonly int HdrSize = Marshal.SizeOf(typeof(WaveHdr));
        static readonly int FlagsOffset = (int)Marshal.OffsetOf(typeof(WaveHdr), "Flags");

        readonly IntPtr[] headers = new IntPtr[BufferCount];
        readonly byte[] chunk = new byte[BufferBytes];
        IntPtr device;
        AutoResetEvent signal;
        Thread worker;
        volatile bool stopping;
        FileStream file;
        long dataBytes;
        Exception failure;

        volatile bool paused;

        /// <summary>While paused the microphone's audio is thrown away, so the pause leaves no gap.</summary>
        public bool Paused { get { return paused; } set { paused = value; } }
        public string WavPath { get; private set; }
        /// <summary>Loudest sample so far, 0 to 1.</summary>
        public float Peak { get; private set; }
        public TimeSpan Duration { get { return TimeSpan.FromSeconds(Interlocked.Read(ref dataBytes) / (SampleRate * 2.0)); } }
        /// <summary>Raised on the recording thread, about 20 times a second.</summary>
        public event Action<float> Level;

        /// <param name="wavPath">Null only listens: levels are reported and nothing is stored.</param>
        /// <param name="microphone">A name from Microphones. Empty, or one that is unplugged, uses the Windows default.</param>
        public void Start(string wavPath, string microphone)
        {
            if (waveInGetNumDevs() == 0)
                throw new InvalidOperationException("No microphone found. Plug one in and try again.");

            var format = new WaveFormat
            {
                Tag = 1, Channels = 1, Rate = SampleRate, BytesPerSec = SampleRate * 2, BlockAlign = 2, Bits = 16
            };
            signal = new AutoResetEvent(false);
            int chosen = string.IsNullOrEmpty(microphone) ? -1 : Microphones().IndexOf(microphone);
            var wake = signal.SafeWaitHandle.DangerousGetHandle();
            int error = waveInOpen(out device, new IntPtr(chosen), ref format, wake, IntPtr.Zero, CALLBACK_EVENT);
            if (error != 0 && chosen >= 0) // let Windows convert if this microphone has another format
                error = waveInOpen(out device, new IntPtr(chosen), ref format, wake, IntPtr.Zero, CALLBACK_EVENT | WAVE_MAPPED);
            if (error != 0)
            {
                signal.Dispose();
                throw new InvalidOperationException("Windows could not open the microphone. Check it in Sound settings.");
            }

            try
            {
                WavPath = wavPath;
                if (wavPath != null)
                {
                    file = new FileStream(wavPath, FileMode.Create, FileAccess.Write);
                    WriteHeader();
                }
                for (int i = 0; i < BufferCount; i++)
                {
                    headers[i] = Marshal.AllocHGlobal(HdrSize);
                    var h = new WaveHdr { Data = Marshal.AllocHGlobal(BufferBytes), Length = BufferBytes };
                    Marshal.StructureToPtr(h, headers[i], false);
                    if (waveInPrepareHeader(device, headers[i], HdrSize) != 0 || waveInAddBuffer(device, headers[i], HdrSize) != 0)
                        throw new InvalidOperationException("The microphone could not start.");
                }
                if (waveInStart(device) != 0)
                    throw new InvalidOperationException("The microphone could not start.");
            }
            catch
            {
                Release();
                throw;
            }

            worker = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            worker.Start();
        }

        /// <summary>Stops and finishes the WAV file. Blocks briefly.</summary>
        public void Stop()
        {
            stopping = true;
            signal.Set();
            worker.Join();
            if (failure != null) throw new IOException("The recording could not be written: " + failure.Message, failure);
        }

        void Loop()
        {
            int next = 0;
            try
            {
                while (!stopping)
                {
                    signal.WaitOne(200);
                    while (IsDone(next))
                    {
                        Take(next);
                        waveInAddBuffer(device, headers[next], HdrSize);
                        next = (next + 1) % BufferCount;
                    }
                }
                // Stop hands back the half-filled buffer, so the last word is not cut off.
                waveInStop(device);
                for (int i = 0; i < BufferCount && IsDone(next); i++)
                {
                    Take(next);
                    next = (next + 1) % BufferCount;
                }
                if (file != null)
                {
                    file.Position = 0;
                    WriteHeader();
                }
            }
            catch (Exception ex) { failure = ex; }
            finally { Release(); }
        }

        bool IsDone(int i)
        {
            return (Marshal.ReadInt32(headers[i], FlagsOffset) & WHDR_DONE) != 0;
        }

        void Take(int i)
        {
            var h = (WaveHdr)Marshal.PtrToStructure(headers[i], typeof(WaveHdr));
            if (h.Recorded <= 0 || paused) return;
            Marshal.Copy(h.Data, chunk, 0, h.Recorded);
            if (file != null) file.Write(chunk, 0, h.Recorded);
            Interlocked.Add(ref dataBytes, h.Recorded);

            int max = 0;
            for (int n = 0; n + 1 < h.Recorded; n += 2)
                max = Math.Max(max, Math.Abs((int)BitConverter.ToInt16(chunk, n)));
            float level = max / 32768f;
            if (level > Peak) Peak = level;
            var handler = Level;
            if (handler != null) handler(level);
        }

        void WriteHeader()
        {
            var w = new BinaryWriter(file);
            w.Write(0x46464952); w.Write((int)(36 + dataBytes)); w.Write(0x45564157); // RIFF, WAVE
            w.Write(0x20746D66); w.Write(16);                                          // fmt
            w.Write((short)1); w.Write((short)1); w.Write(SampleRate); w.Write(SampleRate * 2);
            w.Write((short)2); w.Write((short)16);
            w.Write(0x61746164); w.Write((int)dataBytes);                              // data
            w.Flush();
        }

        void Release()
        {
            waveInReset(device);
            for (int i = 0; i < BufferCount; i++)
            {
                if (headers[i] == IntPtr.Zero) continue;
                waveInUnprepareHeader(device, headers[i], HdrSize);
                Marshal.FreeHGlobal(((WaveHdr)Marshal.PtrToStructure(headers[i], typeof(WaveHdr))).Data);
                Marshal.FreeHGlobal(headers[i]);
                headers[i] = IntPtr.Zero;
            }
            waveInClose(device);
            signal.Dispose();
            if (file != null) file.Dispose();
        }
    }

    static class Mp3
    {
        /// <summary>
        /// Converts with the MP3 encoder built into Windows. 96 kbps mono is about 0.7 MB a minute.
        /// Blocks, so call it from a background thread.
        /// </summary>
        public static void Convert(string wav, string mp3)
        {
            var source = Wait(StorageFile.GetFileFromPathAsync(wav));
            var folder = Wait(StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(mp3)));
            var target = Wait(folder.CreateFileAsync(Path.GetFileName(mp3), CreationCollisionOption.ReplaceExisting));

            var profile = MediaEncodingProfile.CreateMp3(AudioEncodingQuality.Medium);
            profile.Audio = AudioEncodingProperties.CreateMp3(44100, 1, 96000);
            var job = Wait(new MediaTranscoder().PrepareFileTranscodeAsync(source, target, profile));
            if (!job.CanTranscode) throw new InvalidOperationException("MP3 encoder unavailable: " + job.FailureReason);
            var run = job.TranscodeAsync();
            WaitUntilDone(run);
            run.GetResults(); // throws if the conversion failed
        }

        static T Wait<T>(IAsyncOperation<T> operation)
        {
            WaitUntilDone(operation);
            return operation.GetResults();
        }

        static void WaitUntilDone(IAsyncInfo info)
        {
            while (info.Status == AsyncStatus.Started) Thread.Sleep(10);
        }
    }
}
