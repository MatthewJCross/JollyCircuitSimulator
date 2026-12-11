using NAudio.Wave;
using System.Collections.Concurrent;

namespace JollyCircuitSimulator.Models
{
    public sealed class AudioSession : IDisposable
    {
        public const int Rate = 44100;
        private readonly CancellationTokenSource cancel = new();
        private readonly BufferedWaveProvider buffer = new(new WaveFormat(Rate, 16, 1)) { DiscardOnBufferOverflow = true };
        private readonly WaveOut output = new();
        public readonly ConcurrentDictionary<string,double> Wipers = new();
        public readonly ConcurrentQueue<(double Time, Result Result)> Frames = new();
        public string Status { get; private set; } = "Starting audio";
        private volatile bool failed;
        public bool Failed { get => failed; private set => failed = value; }
        private volatile bool playing;
        private string sourceInfo = "Generated waveform";
        public void PumpPlayback()
        {
            if (!playing && !Failed && buffer.BufferedDuration.TotalMilliseconds >= 25)
            {
                try { output.Play(); playing = true; }
                catch (Exception e) { Failed = true; Status = "Playback failed: " + e.Message; cancel.Cancel(); }
            }
        }
        public volatile float Volume = 0.2f;
        private readonly Task worker;

        public AudioSession(Circuit circuit)
        {
            var files = new Dictionary<string, float[]>();
            foreach (var p in circuit.Parts.Where(p => p.Kind == "Audio input" && !string.IsNullOrWhiteSpace(p.AudioPath)))
            {
                using var reader = new AudioFileReader(p.AudioPath!);
                var samples = new List<float>();
                var format = reader.WaveFormat;
                int sampleBytes = format.BitsPerSample / 8;
                bool floating = format.Encoding == WaveFormatEncoding.IeeeFloat && sampleBytes == 4;
                if (!floating && (format.Encoding != WaveFormatEncoding.Pcm || sampleBytes < 1 || sampleBytes > 4)) throw new InvalidOperationException("Unsupported decoded audio format: " + format);
                int frameBytes = format.BlockAlign;
                var block = new byte[4096 * frameBytes];
                int count;
                while ((count = reader.Read(block, 0, block.Length)) > 0)
                {
                    for (int i = 0; i + frameBytes <= count; i += frameBytes)
                    {
                        float sum = 0;
                        for (int j = 0; j < reader.WaveFormat.Channels; j++) {
                            int offset = i + j * sampleBytes;
                            sum += floating ? BitConverter.ToSingle(block, offset) : sampleBytes switch
                            {
                                1 => (block[offset] - 128) / 128f,
                                2 => BitConverter.ToInt16(block, offset) / 32768f,
                                3 => ((block[offset] << 8) | (block[offset + 1] << 16) | (block[offset + 2] << 24)) / 2147483648f,
                                4 => BitConverter.ToInt32(block, offset) / 2147483648f,
                                _ => 0f
                            };
                        }
                        samples.Add(sum / reader.WaveFormat.Channels);
                    }
                    if (samples.Count > reader.WaveFormat.SampleRate * 600L) throw new InvalidOperationException("Audio file exceeds ten minutes.");
                }
                if (samples.Count == 0) throw new InvalidOperationException("Empty audio file.");
                files[p.Name] = samples.ToArray();
                int rate = reader.WaveFormat.SampleRate;
                var data = files[p.Name];
                sourceInfo = $"{System.IO.Path.GetFileName(p.AudioPath)} | {rate} Hz | {data.Length / (double)rate:F1} s | input peak {data.Max(v => Math.Abs(v)):F3}";
                sourceReaders[p.Name] = t => { double pos = t * rate % data.Length; int i = (int)pos; return data[i] + (data[(i+1)%data.Length]-data[i])*(pos-i); };
            }
            Status = sourceInfo + " | Waiting for solver";
            output.Init(buffer);
            worker = Task.Run(() => Run(circuit));
        }
        private readonly Dictionary<string, Func<double,double>> sourceReaders = new();

        private void Run(Circuit circuit)
        {
            try
            {
                var solver = new Solver { WiperPosition = p => Wipers.GetValueOrDefault(p.Name,p.Wiper), AudioSample = (p,t) => sourceReaders.TryGetValue(p.Name,out var read) ? read(t) : null };
                var speakers = circuit.Parts.Where(p => p.Kind == "Speaker").ToArray();
                var bytes = new byte[256 * 2];
                double previous = 0, filtered = 0, peak = 0;
                
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!cancel.IsCancellationRequested)
                {
                    if (buffer.BufferedDuration.TotalMilliseconds > 180) { Thread.Sleep(4); continue; }
                    for (int i = 0; i < 256; i++)
                    {
                        if (cancel.IsCancellationRequested) return;
                        var result = solver.Step(circuit, 1.0 / Rate);
                        double signal = speakers.Select(p => result.Voltages[p.A]-result.Voltages[p.B]).DefaultIfEmpty().Average();
                        filtered = 0.99715 * (filtered + signal - previous);
                        previous = signal;
                        peak = Math.Max(Math.Abs(filtered), peak * 0.9999);
                        short pcm = (short)(Math.Clamp(filtered * Volume, -1, 1) * 32767);
                        bytes[i*2] = (byte)pcm;
                        bytes[i*2+1] = (byte)(pcm >> 8);
                        if (i % 16 == 0) { Frames.Enqueue((solver.Time,result)); while (Frames.Count > 4096) Frames.TryDequeue(out _); }
                    }
                    buffer.AddSamples(bytes,0,bytes.Length);
                    
                    Status = $"{sourceInfo} | {(playing ? "Playing" : "Buffering")} | Audio: {solver.Time / Math.Max(0.001,clock.Elapsed.TotalSeconds):P0} speed | {buffer.BufferedDuration.TotalMilliseconds:F0} ms buffered | Speaker peak {peak:F4} V";
                }
            }
            catch (Exception e) { Status = "Audio stopped: " + e.Message; Failed = true; }
        }

        public void Dispose()
        {
            cancel.Cancel();
            worker.GetAwaiter().GetResult();
            output.Stop();
            output.Dispose();
            cancel.Dispose();
        }
    }
}
