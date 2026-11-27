using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace AuraWidgets
{
    public class AssistantTurn
    {
        public string Role { get; set; }
        public string Text { get; set; }
    }

    public class ScreenCapturePayload
    {
        public byte[] JpegBytes { get; set; }
        public string OcrText { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }

    public class AssistantReply
    {
        public bool Success { get; set; }
        public string ProviderLabel { get; set; }
        public string DisplayText { get; set; }
        public List<string> Commands { get; set; }
        public string ErrorMessage { get; set; }

        public AssistantReply()
        {
            Commands = new List<string>();
        }
    }

    public class AssistantCommandContext
    {
        public Action StartOcr { get; set; }
        public Action<string> OpenQrBridge { get; set; }
        public Action<string> AppendQuickNote { get; set; }
        public Func<Task<OptimizeReport>> TriggerOptimize { get; set; }
        public Func<Task> TriggerWallpaperChange { get; set; }
        public Func<string> GetWeatherSummary { get; set; }
        public Func<string> GetSystemStatsSummary { get; set; }
        public Action<string, string> ShowToast { get; set; }
        public Action LaunchSpotify { get; set; }
        public Action LaunchChrome { get; set; }
        public Action LaunchToDo { get; set; }
    }

    public sealed class WaveInRecorder : IDisposable
    {
        private const int CALLBACK_FUNCTION = 0x00030000;
        private const int MM_WIM_DATA = 0x03C0;
        private const int WAVE_FORMAT_PCM = 1;
        private const int BufferCount = 4;
        private const int SampleRate = 16000;
        private const int BitsPerSample = 16;
        private const int Channels = 1;
        private const int BytesPerBuffer = 3200; // 100ms at 16kHz 16-bit mono

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        private delegate void WaveInProc(IntPtr hwi, int uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

        [DllImport("winmm.dll")]
        private static extern int waveInGetNumDevs();

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, WaveInProc dwCallback, IntPtr dwInstance, int fdwOpen);

        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, int cbwh);

        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr hwi);

        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr hwi);

        private readonly object _sync = new object();
        private IntPtr _hWaveIn = IntPtr.Zero;
        private WaveInProc _callback;
        private byte[][] _dataBuffers;
        private GCHandle[] _dataHandles;
        private GCHandle[] _hdrHandles;
        private MemoryStream _pcmStream;
        private volatile bool _recording;
        private volatile bool _stopping;
        private Action<double> _onLevel;
        private Action<byte[]> _onAutoStopWav;
        private bool _enableAutoSilence;
        private int _maxBytes;
        private bool _speechDetected;
        private int _speechFrames;
        private int _silenceFrames;
        private bool _disposed;

        public bool IsRecording { get { return _recording; } }

        public static bool HasMicrophone()
        {
            try { return waveInGetNumDevs() > 0; }
            catch { return false; }
        }

        public bool Start(Action<double> onLevel, Action<byte[]> onAutoStopWav, bool enableAutoSilenceStop, int maxSeconds)
        {
            lock (_sync)
            {
                if (_recording || _disposed) return false;
                if (!HasMicrophone()) return false;

                _onLevel = onLevel;
                _onAutoStopWav = onAutoStopWav;
                _enableAutoSilence = enableAutoSilenceStop;
                _maxBytes = Math.Max(1, maxSeconds) * SampleRate * 2;
                _speechDetected = false;
                _speechFrames = 0;
                _silenceFrames = 0;
                _stopping = false;
                _pcmStream = new MemoryStream();
                _callback = new WaveInProc(OnWaveInCallback);

                WAVEFORMATEX fmt = new WAVEFORMATEX();
                fmt.wFormatTag = WAVE_FORMAT_PCM;
                fmt.nChannels = Channels;
                fmt.nSamplesPerSec = SampleRate;
                fmt.wBitsPerSample = BitsPerSample;
                fmt.nBlockAlign = (ushort)(Channels * BitsPerSample / 8);
                fmt.nAvgBytesPerSec = (uint)(SampleRate * fmt.nBlockAlign);
                fmt.cbSize = 0;

                int rc = waveInOpen(out _hWaveIn, unchecked((uint)-1), ref fmt, _callback, IntPtr.Zero, CALLBACK_FUNCTION);
                if (rc != 0 || _hWaveIn == IntPtr.Zero)
                {
                    _hWaveIn = IntPtr.Zero;
                    return false;
                }

                _dataBuffers = new byte[BufferCount][];
                _dataHandles = new GCHandle[BufferCount];
                _hdrHandles = new GCHandle[BufferCount];

                int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
                for (int i = 0; i < BufferCount; i++)
                {
                    _dataBuffers[i] = new byte[BytesPerBuffer];
                    _dataHandles[i] = GCHandle.Alloc(_dataBuffers[i], GCHandleType.Pinned);
                    WAVEHDR hdr = new WAVEHDR();
                    hdr.lpData = _dataHandles[i].AddrOfPinnedObject();
                    hdr.dwBufferLength = (uint)BytesPerBuffer;
                    hdr.dwUser = new IntPtr(i);
                    _hdrHandles[i] = GCHandle.Alloc(hdr, GCHandleType.Pinned);
                    IntPtr hdrPtr = _hdrHandles[i].AddrOfPinnedObject();
                    waveInPrepareHeader(_hWaveIn, hdrPtr, hdrSize);
                    waveInAddBuffer(_hWaveIn, hdrPtr, hdrSize);
                }

                _recording = true;
                if (waveInStart(_hWaveIn) != 0)
                {
                    CleanupNativeHandles();
                    _recording = false;
                    return false;
                }
                return true;
            }
        }

        private void OnWaveInCallback(IntPtr hwi, int uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
        {
            if (uMsg != MM_WIM_DATA || dwParam1 == IntPtr.Zero) return;

            bool triggerAutoStop = false;
            double level = 0;
            Action<double> levelCb = null;

            lock (_sync)
            {
                if (!_recording || _stopping || _pcmStream == null) return;

                WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(dwParam1, typeof(WAVEHDR));
                int recorded = (int)hdr.dwBytesRecorded;
                int idx = hdr.dwUser.ToInt32();
                if (recorded > 0 && idx >= 0 && idx < BufferCount && _dataBuffers != null && _dataBuffers[idx] != null)
                {
                    int safeLen = Math.Min(recorded, _dataBuffers[idx].Length);
                    _pcmStream.Write(_dataBuffers[idx], 0, safeLen);

                    int samples = safeLen / 2;
                    double sumSq = 0;
                    for (int i = 0; i < samples; i++)
                    {
                        short s = (short)(_dataBuffers[idx][i * 2] | (_dataBuffers[idx][i * 2 + 1] << 8));
                        double norm = s / 32768.0;
                        sumSq += norm * norm;
                    }
                    double rms = samples > 0 ? Math.Sqrt(sumSq / samples) : 0;
                    level = Math.Min(1.0, rms * 6.5);
                    levelCb = _onLevel;

                    if (rms > 0.018)
                    {
                        _speechDetected = true;
                        _speechFrames++;
                        _silenceFrames = 0;
                    }
                    else if (_speechDetected)
                    {
                        _silenceFrames++;
                    }

                    if (_pcmStream.Length >= _maxBytes)
                    {
                        triggerAutoStop = true;
                    }
                    else if (_enableAutoSilence && _speechDetected && _speechFrames >= 4 && _silenceFrames >= 12)
                    {
                        triggerAutoStop = true;
                    }
                }

                if (!triggerAutoStop && !_stopping && _hWaveIn != IntPtr.Zero)
                {
                    try { waveInAddBuffer(_hWaveIn, dwParam1, Marshal.SizeOf(typeof(WAVEHDR))); }
                    catch { }
                }
                else if (triggerAutoStop)
                {
                    _stopping = true;
                }
            }

            if (levelCb != null)
            {
                try { levelCb(level); } catch { }
            }

            if (triggerAutoStop)
            {
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    byte[] wav = StopAndBuildWav();
                    Action<byte[]> cb = _onAutoStopWav;
                    if (cb != null)
                    {
                        try { cb(wav); } catch { }
                    }
                });
            }
        }

        public byte[] StopAndBuildWav()
        {
            byte[] pcm = null;
            lock (_sync)
            {
                if (!_recording && _hWaveIn == IntPtr.Zero)
                {
                    return new byte[0];
                }
                _stopping = true;
                _recording = false;

                if (_hWaveIn != IntPtr.Zero)
                {
                    try { waveInStop(_hWaveIn); } catch { }
                    try { waveInReset(_hWaveIn); } catch { }
                }

                if (_pcmStream != null)
                {
                    pcm = _pcmStream.ToArray();
                    _pcmStream.Dispose();
                    _pcmStream = null;
                }
                CleanupNativeHandles();
            }

            if (pcm == null || pcm.Length < 800) return new byte[0];
            return BuildWavBytes(pcm);
        }

        private void CleanupNativeHandles()
        {
            if (_hWaveIn != IntPtr.Zero && _hdrHandles != null)
            {
                int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
                for (int i = 0; i < _hdrHandles.Length; i++)
                {
                    if (_hdrHandles[i].IsAllocated)
                    {
                        try { waveInUnprepareHeader(_hWaveIn, _hdrHandles[i].AddrOfPinnedObject(), hdrSize); } catch { }
                    }
                }
            }

            if (_hWaveIn != IntPtr.Zero)
            {
                try { waveInClose(_hWaveIn); } catch { }
                _hWaveIn = IntPtr.Zero;
            }

            if (_hdrHandles != null)
            {
                for (int i = 0; i < _hdrHandles.Length; i++)
                {
                    if (_hdrHandles[i].IsAllocated) { try { _hdrHandles[i].Free(); } catch { } }
                }
                _hdrHandles = null;
            }

            if (_dataHandles != null)
            {
                for (int i = 0; i < _dataHandles.Length; i++)
                {
                    if (_dataHandles[i].IsAllocated) { try { _dataHandles[i].Free(); } catch { } }
                }
                _dataHandles = null;
            }
            _dataBuffers = null;
        }

        public static byte[] BuildWavBytes(byte[] pcm)
        {
            int dataLen = pcm != null ? pcm.Length : 0;
            using (MemoryStream ms = new MemoryStream(44 + dataLen))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataLen);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((ushort)WAVE_FORMAT_PCM);
                bw.Write((ushort)Channels);
                bw.Write(SampleRate);
                bw.Write(SampleRate * Channels * (BitsPerSample / 8));
                bw.Write((ushort)(Channels * (BitsPerSample / 8)));
                bw.Write((ushort)BitsPerSample);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataLen);
                if (dataLen > 0) bw.Write(pcm);
                return ms.ToArray();
            }
        }

        public void Dispose()
        {
            _disposed = true;
            StopAndBuildWav();
        }
    }

    public static class SpeechToTextService
    {
        public static string FindPythonExe()
        {
            string preferred = @"C:\dev\python\eng\Scripts\python.exe";
            if (File.Exists(preferred)) return preferred;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(';');
            for (int i = 0; i < dirs.Length; i++)
            {
                string d = dirs[i] != null ? dirs[i].Trim() : "";
                if (string.IsNullOrEmpty(d)) continue;
                try
                {
                    string cand = Path.Combine(d, "python.exe");
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
            return "";
        }

        public static bool IsPythonAvailable()
        {
            return !string.IsNullOrEmpty(FindPythonExe());
        }

        public static Task<string> TranscribeWavAsync(byte[] wavBytes)
        {
            return Task.Run<string>(delegate()
            {
                if (wavBytes == null || wavBytes.Length < 1000) return "";
                string py = FindPythonExe();
                if (string.IsNullOrEmpty(py)) return "";

                string tmpWav = Path.Combine(Path.GetTempPath(), "aura_stt_" + Guid.NewGuid().ToString("N") + ".wav");
                try
                {
                    File.WriteAllBytes(tmpWav, wavBytes);
                    string pyCode =
                        "import sys, speech_recognition as sr\n" +
                        "r = sr.Recognizer()\n" +
                        "with sr.AudioFile(sys.argv[1]) as src:\n" +
                        "    audio = r.record(src)\n" +
                        "for lang in ('tr-TR', 'en-US'):\n" +
                        "    try:\n" +
                        "        t = r.recognize_google(audio, language=lang)\n" +
                        "        if t:\n" +
                        "            print(t)\n" +
                        "            break\n" +
                        "    except Exception:\n" +
                        "        pass\n";

                    ProcessStartInfo psi = new ProcessStartInfo(py);
                    psi.Arguments = "-c \"" + pyCode.Replace("\"", "\\\"").Replace("\n", "; ") + "\" \"" + tmpWav + "\"";
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    psi.StandardOutputEncoding = Encoding.UTF8;
                    psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return "";
                        string output = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(14000);
                        return output != null ? output.Trim() : "";
                    }
                }
                catch
                {
                    return "";
                }
                finally
                {
                    try { if (File.Exists(tmpWav)) File.Delete(tmpWav); } catch { }
                }
            });
        }
    }

    public sealed class WakeWordListener : IDisposable
    {
        private readonly object _sync = new object();
        private WaveInRecorder _recorder;
        private Action<string> _onWake;
        private volatile bool _running;
        private volatile bool _paused;
        private volatile bool _busyTranscribing;
        private DispatcherTimer _restartTimer;

        public bool IsRunning { get { return _running; } }

        public static bool TryExtractWakeCommand(string transcript, out string trailingCommand)
        {
            trailingCommand = "";
            if (string.IsNullOrWhiteSpace(transcript)) return false;

            string norm = NormalizeWakeText(transcript);
            Match m = Regex.Match(norm, @"\b(?:hey|ok|okey|tamam|merhaba)[,\s]+(?:google|aura|asistan)\b(.*)$");
            if (m.Success)
            {
                string rawNormTail = m.Groups[1].Value.Trim(' ', ',', '.', '!', '?', ':', ';');
                // Preserve original Turkish characters from raw transcript tail when possible
                Match origMatch = Regex.Match(transcript, @"(?:hey|ok|okey|tamam|merhaba)[,\s]+(?:google|aura|asistan)\b(.*)$", RegexOptions.IgnoreCase);
                if (origMatch.Success)
                {
                    trailingCommand = origMatch.Groups[1].Value.Trim(' ', ',', '.', '!', '?', ':', ';');
                }
                else
                {
                    trailingCommand = rawNormTail;
                }
                return true;
            }
            return false;
        }

        private static string NormalizeWakeText(string s)
        {
            string lower = s.ToLowerInvariant().Trim();
            lower = lower.Replace('ı', 'i').Replace('İ', 'i').Replace('ğ', 'g').Replace('ü', 'u').Replace('ş', 's').Replace('ö', 'o').Replace('ç', 'c');
            return Regex.Replace(lower, @"\s+", " ");
        }

        public void Start(Action<string> onWakeTriggered)
        {
            lock (_sync)
            {
                if (_running) return;
                if (!WaveInRecorder.HasMicrophone() || !SpeechToTextService.IsPythonAvailable()) return;
                _onWake = onWakeTriggered;
                _running = true;
                _paused = false;
                BeginListenCycle();
            }
        }

        private void BeginListenCycle()
        {
            lock (_sync)
            {
                if (!_running || _paused || _busyTranscribing) return;
                if (_recorder != null)
                {
                    try { _recorder.Dispose(); } catch { }
                    _recorder = null;
                }
                _recorder = new WaveInRecorder();
                bool ok = _recorder.Start(null, OnUtteranceCaptured, true, 5);
                if (!ok)
                {
                    try { _recorder.Dispose(); } catch { }
                    _recorder = null;
                }
            }
        }

        private void OnUtteranceCaptured(byte[] wavBytes)
        {
            if (!_running || _paused) return;
            if (wavBytes == null || wavBytes.Length < 6000)
            {
                ScheduleNextCycle(180);
                return;
            }

            _busyTranscribing = true;
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                try
                {
                    string text = SpeechToTextService.TranscribeWavAsync(wavBytes).GetAwaiter().GetResult();
                    string cmd;
                    if (_running && !_paused && TryExtractWakeCommand(text, out cmd))
                    {
                        Action<string> cb = _onWake;
                        if (cb != null) cb(cmd);
                    }
                }
                catch { }
                finally
                {
                    _busyTranscribing = false;
                    ScheduleNextCycle(250);
                }
            });
        }

        private void ScheduleNextCycle(int delayMs)
        {
            if (!_running || _paused) return;
            ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                Thread.Sleep(delayMs);
                BeginListenCycle();
            });
        }

        public void Pause()
        {
            lock (_sync)
            {
                _paused = true;
                if (_recorder != null)
                {
                    try { _recorder.Dispose(); } catch { }
                    _recorder = null;
                }
            }
        }

        public void Resume()
        {
            lock (_sync)
            {
                if (!_running) return;
                _paused = false;
                BeginListenCycle();
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                _running = false;
                _paused = false;
                if (_restartTimer != null)
                {
                    try { _restartTimer.Stop(); } catch { }
                    _restartTimer = null;
                }
                if (_recorder != null)
                {
                    try { _recorder.Dispose(); } catch { }
                    _recorder = null;
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }

    public static class TurkishTtsService
    {
        private static readonly object PlayerLock = new object();
        private static SoundPlayer _activePlayer;

        private static Task<T> WinRtToTask<T>(IAsyncOperation<T> operation)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            if (operation == null)
            {
                tcs.TrySetResult(default(T));
                return tcs.Task;
            }
            try
            {
                operation.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    if (status == AsyncStatus.Completed)
                    {
                        try { tcs.TrySetResult(asyncInfo.GetResults()); }
                        catch (Exception ex) { tcs.TrySetException(ex); }
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(new Exception("WinRT TTS failed: " + status));
                    }
                };
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
            return tcs.Task;
        }

        public static string CleanTextForSpeech(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            string s = Regex.Replace(text, @"\[CMD:[^\]]+\]", "");
            s = Regex.Replace(s, @"https?://\S+", "");
            s = s.Replace("**", "").Replace("`", "").Replace("#", "");
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length > 500) s = s.Substring(0, 500);
            return s;
        }

        public static async Task<byte[]> SynthesizeToWavBytesAsync(string text)
        {
            string clean = CleanTextForSpeech(text);
            if (string.IsNullOrWhiteSpace(clean)) return new byte[0];

            using (SpeechSynthesizer synth = new SpeechSynthesizer())
            {
                IReadOnlyList<VoiceInformation> voices = SpeechSynthesizer.AllVoices;
                if (voices != null)
                {
                    for (int i = 0; i < voices.Count; i++)
                    {
                        VoiceInformation v = voices[i];
                        if (v.Language != null && v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase))
                        {
                            synth.Voice = v;
                            break;
                        }
                    }
                }

                using (SpeechSynthesisStream stream = await WinRtToTask<SpeechSynthesisStream>(synth.SynthesizeTextToStreamAsync(clean)))
                {
                    if (stream == null || stream.Size == 0) return new byte[0];
                    uint size = (uint)stream.Size;
                    byte[] bytes = new byte[size];
                    using (DataReader reader = new DataReader(stream.GetInputStreamAt(0)))
                    {
                        await WinRtToTask<uint>(reader.LoadAsync(size));
                        reader.ReadBytes(bytes);
                    }
                    return bytes;
                }
            }
        }

        public static async Task SpeakAsync(string text)
        {
            StopSpeaking();
            byte[] wav = await SynthesizeToWavBytesAsync(text);
            if (wav == null || wav.Length < 44) return;

            await Task.Run(delegate()
            {
                MemoryStream ms = null;
                SoundPlayer sp = null;
                try
                {
                    ms = new MemoryStream(wav);
                    sp = new SoundPlayer(ms);
                    lock (PlayerLock)
                    {
                        _activePlayer = sp;
                    }
                    sp.PlaySync();
                }
                catch { }
                finally
                {
                    lock (PlayerLock)
                    {
                        if (_activePlayer == sp) _activePlayer = null;
                    }
                    if (sp != null) { try { sp.Dispose(); } catch { } }
                    if (ms != null) { try { ms.Dispose(); } catch { } }
                }
            });
        }

        public static void StopSpeaking()
        {
            lock (PlayerLock)
            {
                if (_activePlayer != null)
                {
                    try { _activePlayer.Stop(); } catch { }
                    try { _activePlayer.Dispose(); } catch { }
                    _activePlayer = null;
                }
            }
        }
    }

    public static class AssistantCommandExecutor
    {
        private static string NormalizeCmd(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            string lower = s.ToLowerInvariant().Trim();
            lower = lower.Replace('ı', 'i').Replace('İ', 'i').Replace('ğ', 'g').Replace('ü', 'u').Replace('ş', 's').Replace('ö', 'o').Replace('ç', 'c');
            return Regex.Replace(lower, @"\s+", " ");
        }

        public static async Task<string> TryExecuteLocalCommandAsync(string rawInput, AssistantCommandContext ctx)
        {
            string norm = NormalizeCmd(rawInput);
            if (string.IsNullOrEmpty(norm)) return null;

            // Volume % / numeric set
            Match volMatch = Regex.Match(norm, @"(?:sesi|ses|volume)\s*(?:yuzde\s*)?%?\s*(\d{1,3})\s*(?:yap|olsun|ayar|%)?");
            if (volMatch.Success)
            {
                int pct;
                if (int.TryParse(volMatch.Groups[1].Value, out pct))
                {
                    pct = Math.Max(0, Math.Min(100, pct));
                    AudioVolumeController.SetVolumePercent(pct);
                    return string.Format("Ses düzeyi %{0} olarak ayarlandı.", pct);
                }
            }

            if (norm.Contains("sesi kapat") || norm.Contains("sessize al") || norm == "sustur" || norm == "mute")
            {
                bool muted = AudioVolumeController.ToggleMute();
                return muted ? "Sistem sesi kapatıldı." : "Sistem sesi açıldı.";
            }
            if (norm.Contains("sesi ac") || norm.Contains("sesi artir") || norm.Contains("sesi yukselt"))
            {
                int cur = AudioVolumeController.GetVolumePercent();
                int next = Math.Min(100, cur + 15);
                AudioVolumeController.SetVolumePercent(next);
                return string.Format("Ses düzeyi %{0} seviyesine çıkarıldı.", next);
            }
            if (norm.Contains("sesi kis") || norm.Contains("sesi azalt") || norm.Contains("sesi dusur"))
            {
                int cur = AudioVolumeController.GetVolumePercent();
                int next = Math.Max(0, cur - 15);
                AudioVolumeController.SetVolumePercent(next);
                return string.Format("Ses düzeyi %{0} seviyesine düşürüldü.", next);
            }

            // Media transport
            if (norm.Contains("muzigi durdur") || norm.Contains("sarkiyi durdur") || norm.Contains("devam ettir") || norm.Contains("oynat") || norm == "durdur")
            {
                await MediaService.PlayPauseAsync();
                return "Medya oynatma durumu değiştirildi.";
            }
            if (norm.Contains("sonraki sarki") || norm.Contains("sarkiyi gec") || norm.Contains("siradaki"))
            {
                await MediaService.NextAsync();
                return "Sonraki parçaya geçildi.";
            }
            if (norm.Contains("onceki sarki") || norm.Contains("geri sar"))
            {
                await MediaService.PrevAsync();
                return "Önceki parçaya dönüldü.";
            }

            // Web Search
            Match googleSearch = Regex.Match(rawInput, @"(?:google(?:'?da|\s+da|\s+uzerinde)?\s+)(.+?)(?:\s+ara|\s+bul)?$", RegexOptions.IgnoreCase);
            if (googleSearch.Success && (norm.Contains(" ara") || norm.Contains(" bul") || norm.StartsWith("google")))
            {
                string q = googleSearch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(q) && !norm.Contains("chrome ac"))
                {
                    LaunchSafe("https://www.google.com/search?q=" + Uri.EscapeDataString(q), null);
                    return string.Format("Google'da \"{0}\" aranıyor.", q);
                }
            }
            Match ytSearch = Regex.Match(rawInput, @"(?:youtube(?:'?da|\s+da)?\s+)(.+?)(?:\s+ara|\s+ac|\s+bul)?$", RegexOptions.IgnoreCase);
            if (ytSearch.Success && norm != "youtube ac" && norm.Contains("youtube") && (norm.Contains(" ara") || norm.Contains(" bul")))
            {
                string q = ytSearch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(q))
                {
                    LaunchSafe("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(q), null);
                    return string.Format("YouTube'da \"{0}\" aranıyor.", q);
                }
            }

            // App launchers
            if (norm == "youtube ac" || norm == "youtube") { LaunchSafe("https://www.youtube.com", null); return "YouTube açılıyor."; }
            if (norm == "spotify ac" || norm == "spotify") { if (ctx != null && ctx.LaunchSpotify != null) ctx.LaunchSpotify(); return "Spotify açılıyor."; }
            if (norm == "chrome ac" || norm == "tarayici ac" || norm == "google chrome ac") { if (ctx != null && ctx.LaunchChrome != null) ctx.LaunchChrome(); return "Google Chrome açılıyor."; }
            if (norm == "to do ac" || norm == "gorevleri ac" || norm == "microsoft to do ac") { if (ctx != null && ctx.LaunchToDo != null) ctx.LaunchToDo(); return "Microsoft To Do açılıyor."; }
            if (norm.Contains("not defteri ac") || norm.Contains("notepad ac")) { LaunchSafe("notepad.exe", null); return "Not Defteri açılıyor."; }
            if (norm.Contains("hesap makinesi ac") || norm.Contains("calculator")) { LaunchSafe("calc.exe", null); return "Hesap Makinesi açılıyor."; }
            if (norm.Contains("dosya gezgini ac") || norm.Contains("dosyalari ac")) { LaunchSafe("explorer.exe", null); return "Dosya Gezgini açılıyor."; }
            if (norm.Contains("ayarlar ac") || norm.Contains("ayarlari ac")) { LaunchSafe("ms-settings:", null); return "Windows Ayarları açılıyor."; }
            if (norm.Contains("gorev yoneticisi ac")) { LaunchSafe("taskmgr.exe", null); return "Görev Yöneticisi açılıyor."; }
            if (norm.Contains("terminal ac") || norm.Contains("komut istemi ac") || norm.Contains("powershell ac")) { LaunchSafe("powershell.exe", null); return "PowerShell açılıyor."; }

            // AuraWidgets Actions
            if (norm.Contains("ekran metni kopyala") || norm == "ocr" || norm.Contains("ocr baslat"))
            {
                if (ctx != null && ctx.StartOcr != null) ctx.StartOcr();
                return "Ekran OCR seçim aracı başlatıldı.";
            }
            if (norm.Contains("qr kopru") || norm.Contains("telefona aktar") || norm.Contains("qr ac"))
            {
                if (ctx != null && ctx.OpenQrBridge != null) ctx.OpenQrBridge(null);
                return "PC ↔ Telefon QR Köprüsü açılıyor.";
            }
            Match noteMatch = Regex.Match(rawInput, @"^(?:h[ıi]zl[ıi]\s+not\s+(?:al|ekle|yaz)|not\s+(?:al|ekle))\s*[:\-]?\s+(.+)$", RegexOptions.IgnoreCase);
            if (noteMatch.Success)
            {
                string noteText = noteMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(noteText) && ctx != null && ctx.AppendQuickNote != null)
                {
                    ctx.AppendQuickNote(noteText);
                    return string.Format("Hızlı nota eklendi: \"{0}\"", noteText);
                }
            }
            if (norm.Contains("sistem optimizasyon") || norm.Contains("rami temizle") || norm.Contains("ram temizle"))
            {
                if (ctx != null && ctx.TriggerOptimize != null)
                {
                    OptimizeReport rep = await ctx.TriggerOptimize();
                    return rep != null && !string.IsNullOrEmpty(rep.SummaryText) ? rep.SummaryText : "Sistem ve RAM optimizasyonu tamamlandı.";
                }
            }
            if (norm.Contains("duvar kagidini degistir") || norm.Contains("yeni duvar kagidi"))
            {
                if (ctx != null && ctx.TriggerWallpaperChange != null)
                {
                    await ctx.TriggerWallpaperChange();
                    return "Hava durumuna uygun yeni 4K duvar kağıdı uygulanıyor.";
                }
            }
            if (norm == "hava durumu" || norm == "hava nasil" || norm == "hava durumu nasil" || norm == "bugun hava nasil")
            {
                if (ctx != null && ctx.GetWeatherSummary != null) return ctx.GetWeatherSummary();
            }
            if (norm == "sistem durumu" || norm == "cpu kac" || norm == "ram ne durumda" || norm == "bilgisayar durumu")
            {
                if (ctx != null && ctx.GetSystemStatsSummary != null) return ctx.GetSystemStatsSummary();
            }

            return null;
        }

        public static async Task<string> ExecuteAiActionTagAsync(string tag, AssistantCommandContext ctx)
        {
            if (string.IsNullOrWhiteSpace(tag)) return "";
            string[] parts = tag.Split(new char[] { '|' }, 2);
            string kind = parts[0].Trim().ToUpperInvariant();
            string arg = parts.Length > 1 ? parts[1].Trim() : "";

            if (kind == "VOLUME")
            {
                int pct;
                if (int.TryParse(arg, out pct))
                {
                    pct = Math.Max(0, Math.Min(100, pct));
                    AudioVolumeController.SetVolumePercent(pct);
                    return string.Format("Ses %{0}", pct);
                }
            }
            else if (kind == "MUTE")
            {
                bool m = AudioVolumeController.ToggleMute();
                return m ? "Ses kapatıldı" : "Ses açıldı";
            }
            else if (kind == "MEDIA")
            {
                string a = arg.ToUpperInvariant();
                if (a == "PLAYPAUSE") { await MediaService.PlayPauseAsync(); return "Medya Oynat/Duraklat"; }
                if (a == "NEXT") { await MediaService.NextAsync(); return "Sonraki şarkı"; }
                if (a == "PREV") { await MediaService.PrevAsync(); return "Önceki şarkı"; }
            }
            else if (kind == "OPEN_APP")
            {
                string a = arg.ToLowerInvariant();
                if (a == "spotify" && ctx != null && ctx.LaunchSpotify != null) { ctx.LaunchSpotify(); return "Spotify açıldı"; }
                if (a == "chrome" && ctx != null && ctx.LaunchChrome != null) { ctx.LaunchChrome(); return "Chrome açıldı"; }
                if (a == "todo" && ctx != null && ctx.LaunchToDo != null) { ctx.LaunchToDo(); return "To Do açıldı"; }
                if (a == "notepad") { LaunchSafe("notepad.exe", null); return "Not Defteri açıldı"; }
                if (a == "calc") { LaunchSafe("calc.exe", null); return "Hesap Makinesi açıldı"; }
                if (a == "explorer") { LaunchSafe("explorer.exe", null); return "Dosya Gezgini açıldı"; }
                if (a == "settings") { LaunchSafe("ms-settings:", null); return "Ayarlar açıldı"; }
                if (a == "taskmgr") { LaunchSafe("taskmgr.exe", null); return "Görev Yöneticisi açıldı"; }
                if (a == "terminal" || a == "powershell") { LaunchSafe("powershell.exe", null); return "PowerShell açıldı"; }
            }
            else if (kind == "OPEN_URL")
            {
                if (arg.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    LaunchSafe(arg, null);
                    return "Bağlantı açıldı";
                }
            }
            else if (kind == "OCR")
            {
                if (ctx != null && ctx.StartOcr != null) { ctx.StartOcr(); return "OCR başlatıldı"; }
            }
            else if (kind == "QR")
            {
                if (ctx != null && ctx.OpenQrBridge != null) { ctx.OpenQrBridge(arg); return "QR Köprüsü açıldı"; }
            }
            else if (kind == "NOTE")
            {
                if (!string.IsNullOrEmpty(arg) && ctx != null && ctx.AppendQuickNote != null)
                {
                    ctx.AppendQuickNote(arg);
                    return "Nota eklendi";
                }
            }
            else if (kind == "OPTIMIZE")
            {
                if (ctx != null && ctx.TriggerOptimize != null)
                {
                    await ctx.TriggerOptimize();
                    return "Sistem optimize edildi";
                }
            }
            else if (kind == "WALLPAPER")
            {
                if (ctx != null && ctx.TriggerWallpaperChange != null)
                {
                    await ctx.TriggerWallpaperChange();
                    return "Duvar kağıdı güncellendi";
                }
            }
            return "";
        }

        private static void LaunchSafe(string target, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(target);
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }
    }

    public static class AssistantAiClient
    {
        private static readonly HttpClient Http = CreateHttp();

        private static HttpClient CreateHttp()
        {
            HttpClient c = new HttpClient();
            c.Timeout = TimeSpan.FromSeconds(45);
            return c;
        }

        public static bool NeedsScreenPermissionPrompt(string userText)
        {
            if (string.IsNullOrWhiteSpace(userText)) return false;
            string s = userText.ToLowerInvariant().Replace('ı', 'i').Replace('ğ', 'g').Replace('ü', 'u').Replace('ş', 's').Replace('ö', 'o').Replace('ç', 'c');
            string[] cues = new string[]
            {
                "ekran", "ekranda", "ekranim", "ekrani tara", "ekrana bak", "bu sayfa", "bu hata", "bu kod", "bu pencere",
                "ne yapiyorum", "burada ne", "gordugun", "screen", "what's on my", "look at this"
            };
            for (int i = 0; i < cues.Length; i++)
            {
                if (s.Contains(cues[i])) return true;
            }
            return false;
        }

        public static string GetConfiguredGeminiKey(AppSettings settings)
        {
            if (settings != null && !string.IsNullOrWhiteSpace(settings.AssistantGeminiApiKey))
            {
                return settings.AssistantGeminiApiKey.Trim();
            }
            string env1 = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            if (!string.IsNullOrWhiteSpace(env1)) return env1.Trim();
            string env2 = Environment.GetEnvironmentVariable("GOOGLE_API_KEY");
            if (!string.IsNullOrWhiteSpace(env2)) return env2.Trim();
            return "";
        }

        public static string GetConfiguredAnthropicKey()
        {
            string k = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
            if (!string.IsNullOrWhiteSpace(k)) return k.Trim();
            string tok = Environment.GetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN");
            return !string.IsNullOrWhiteSpace(tok) ? tok.Trim() : "";
        }

        public static string GetActiveProviderSummary(AppSettings settings)
        {
            if (!string.IsNullOrEmpty(GetConfiguredGeminiKey(settings))) return "Google Gemini";
            if (!string.IsNullOrEmpty(GetConfiguredAnthropicKey()))
            {
                string m = Environment.GetEnvironmentVariable("ANTHROPIC_MODEL");
                return string.IsNullOrWhiteSpace(m) ? "Claude / LLM API" : ("LLM (" + m.Trim() + ")");
            }
            return "Yerel Komut Modu";
        }

        public static async Task<ScreenCapturePayload> CaptureScreenAsync(int maxWidth)
        {
            System.Drawing.Rectangle bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            using (System.Drawing.Bitmap full = new System.Drawing.Bitmap(bounds.Width, bounds.Height))
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(full))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
                }
                return await CaptureBitmapToPayloadAsync(full, maxWidth);
            }
        }

        public static async Task<ScreenCapturePayload> CaptureBitmapToPayloadAsync(System.Drawing.Bitmap source, int maxWidth)
        {
            if (source == null) return null;
            System.Drawing.Bitmap scaled = null;
            try
            {
                string ocrText = "";
                try
                {
                    ocrText = await OcrService.RecognizeBitmapAsync(source);
                }
                catch { }

                System.Drawing.Bitmap target = source;
                if (maxWidth > 0 && source.Width > maxWidth)
                {
                    int nw = maxWidth;
                    int nh = Math.Max(1, (int)Math.Round(source.Height * ((double)maxWidth / source.Width)));
                    scaled = new System.Drawing.Bitmap(nw, nh);
                    using (System.Drawing.Graphics sg = System.Drawing.Graphics.FromImage(scaled))
                    {
                        sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        sg.DrawImage(source, 0, 0, nw, nh);
                    }
                    target = scaled;
                }

                byte[] jpeg;
                using (MemoryStream ms = new MemoryStream())
                {
                    System.Drawing.Imaging.ImageCodecInfo jpgEncoder = GetJpegCodec();
                    if (jpgEncoder != null)
                    {
                        System.Drawing.Imaging.EncoderParameters ep = new System.Drawing.Imaging.EncoderParameters(1);
                        ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 75L);
                        target.Save(ms, jpgEncoder, ep);
                        ep.Dispose();
                    }
                    else
                    {
                        target.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                    }
                    jpeg = ms.ToArray();
                }

                ScreenCapturePayload payload = new ScreenCapturePayload();
                payload.JpegBytes = jpeg;
                payload.OcrText = ocrText ?? "";
                payload.Width = target.Width;
                payload.Height = target.Height;
                return payload;
            }
            finally
            {
                if (scaled != null) { try { scaled.Dispose(); } catch { } }
            }
        }

        private static System.Drawing.Imaging.ImageCodecInfo GetJpegCodec()
        {
            System.Drawing.Imaging.ImageCodecInfo[] codecs = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid) return codecs[i];
            }
            return null;
        }

        private static string BuildSystemPrompt()
        {
            return
                "Sen Aura Asistan'sın — Windows masaüstü widget uygulaması AuraWidgets içinde çalışan hızlı, net ve yardımsever Türkçe yapay zeka asistanısın.\n" +
                "Cevaplarını 2-4 cümleyle kısa ve doğal Türkçe yaz (sesli okunacak, gereksiz markdown kullanma).\n" +
                "Kullanıcı Windows veya uygulama komutu istediyse yanıtının EN SONUNA ayrı satır olarak yalnız gereken şu etiketlerden ekleyebilirsin:\n" +
                "[CMD:VOLUME|50] (0-100 ses), [CMD:MUTE|1], [CMD:MEDIA|PLAYPAUSE|NEXT|PREV], " +
                "[CMD:OPEN_APP|spotify|chrome|todo|notepad|calc|explorer|settings|taskmgr|terminal], " +
                "[CMD:OPEN_URL|https://...], [CMD:OCR|1], [CMD:QR|metin], [CMD:NOTE|eklenecek not], [CMD:OPTIMIZE|1], [CMD:WALLPAPER|1].\n" +
                "Eğer ekran görüntüsü veya ekran OCR metni verildiyse ekranda ne yapıldığını doğrudan analiz edip soruyu yanıtla.";
        }

        public static async Task<AssistantReply> AskAsync(
            string userText,
            byte[] wavAudioBytes,
            byte[] screenJpegBytes,
            string screenOcrText,
            AppSettings settings,
            List<AssistantTurn> history)
        {
            string geminiKey = GetConfiguredGeminiKey(settings);
            if (!string.IsNullOrEmpty(geminiKey))
            {
                AssistantReply gem = await CallGeminiAsync(geminiKey, userText, wavAudioBytes, screenJpegBytes, screenOcrText, history);
                if (gem.Success) return gem;
                string fallbackKey = GetConfiguredAnthropicKey();
                if (string.IsNullOrEmpty(fallbackKey)) return gem;
            }

            string anthropicKey = GetConfiguredAnthropicKey();
            if (!string.IsNullOrEmpty(anthropicKey))
            {
                return await CallAnthropicAsync(anthropicKey, userText, screenJpegBytes, screenOcrText, history);
            }

            AssistantReply noKey = new AssistantReply();
            noKey.Success = false;
            noKey.ProviderLabel = "Anahtar Gerekli";
            noKey.ErrorMessage = "Sohbet ve ekran analizi için sağ üstteki ⚙ simgesinden Gemini API anahtarı girin veya ortam değişkeni tanımlayın.";
            return noKey;
        }

        private static async Task<AssistantReply> CallGeminiAsync(
            string apiKey,
            string userText,
            byte[] wavBytes,
            byte[] screenJpegBytes,
            string screenOcrText,
            List<AssistantTurn> history)
        {
            AssistantReply res = new AssistantReply();
            res.ProviderLabel = "Google Gemini";
            try
            {
                List<object> contents = new List<object>();
                if (history != null)
                {
                    int start = Math.Max(0, history.Count - 4);
                    for (int i = start; i < history.Count; i++)
                    {
                        string role = string.Equals(history[i].Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user";
                        contents.Add(new Dictionary<string, object>
                        {
                            { "role", role },
                            { "parts", new object[] { new Dictionary<string, object> { { "text", history[i].Text } } } }
                        });
                    }
                }

                List<object> userParts = new List<object>();
                string prompt = string.IsNullOrWhiteSpace(userText) ? "Kullanıcının sesli isteğini dinle ve yanıtla." : userText;
                if (!string.IsNullOrWhiteSpace(screenOcrText))
                {
                    string clipped = screenOcrText.Length > 2500 ? screenOcrText.Substring(0, 2500) : screenOcrText;
                    prompt += "\n\n[Ekrandaki OCR Metni]:\n" + clipped;
                }
                userParts.Add(new Dictionary<string, object> { { "text", prompt } });

                if (screenJpegBytes != null && screenJpegBytes.Length > 0)
                {
                    userParts.Add(new Dictionary<string, object>
                    {
                        { "inlineData", new Dictionary<string, object>
                            {
                                { "mimeType", "image/jpeg" },
                                { "data", Convert.ToBase64String(screenJpegBytes) }
                            }
                        }
                    });
                }
                if (wavBytes != null && wavBytes.Length > 1000)
                {
                    userParts.Add(new Dictionary<string, object>
                    {
                        { "inlineData", new Dictionary<string, object>
                            {
                                { "mimeType", "audio/wav" },
                                { "data", Convert.ToBase64String(wavBytes) }
                            }
                        }
                    });
                }

                contents.Add(new Dictionary<string, object>
                {
                    { "role", "user" },
                    { "parts", userParts.ToArray() }
                });

                Dictionary<string, object> payload = new Dictionary<string, object>
                {
                    { "systemInstruction", new Dictionary<string, object>
                        {
                            { "parts", new object[] { new Dictionary<string, object> { { "text", BuildSystemPrompt() } } } }
                        }
                    },
                    { "contents", contents.ToArray() },
                    { "generationConfig", new Dictionary<string, object> { { "temperature", 0.5 }, { "maxOutputTokens", 500 } } }
                };

                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 25 * 1024 * 1024;
                string bodyJson = ser.Serialize(payload);
                string url = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key=" + Uri.EscapeDataString(apiKey);

                using (StringContent sc = new StringContent(bodyJson, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = await Http.PostAsync(url, sc))
                {
                    string raw = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        res.Success = false;
                        res.ErrorMessage = string.Format("Gemini HTTP {0}: {1}", (int)resp.StatusCode, raw.Length > 180 ? raw.Substring(0, 180) : raw);
                        return res;
                    }

                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(raw);
                    string textOut = ExtractGeminiText(root);
                    ParseReplyCommands(textOut, res);
                    res.Success = true;
                    return res;
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = "Gemini hatası: " + ex.Message;
                return res;
            }
        }

        private static string ExtractGeminiText(Dictionary<string, object> root)
        {
            if (root == null || !root.ContainsKey("candidates")) return "";
            ArrayList cands = root["candidates"] as ArrayList;
            if (cands == null || cands.Count == 0) return "";
            Dictionary<string, object> first = cands[0] as Dictionary<string, object>;
            if (first == null || !first.ContainsKey("content")) return "";
            Dictionary<string, object> content = first["content"] as Dictionary<string, object>;
            if (content == null || !content.ContainsKey("parts")) return "";
            ArrayList parts = content["parts"] as ArrayList;
            if (parts == null) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Count; i++)
            {
                Dictionary<string, object> p = parts[i] as Dictionary<string, object>;
                if (p != null && p.ContainsKey("text")) sb.Append(Convert.ToString(p["text"]));
            }
            return sb.ToString();
        }

        private static async Task<AssistantReply> CallAnthropicAsync(
            string apiKey,
            string userText,
            byte[] screenJpegBytes,
            string screenOcrText,
            List<AssistantTurn> history)
        {
            string model = Environment.GetEnvironmentVariable("ANTHROPIC_MODEL");
            if (string.IsNullOrWhiteSpace(model)) model = "claude-3-5-sonnet-latest";

            bool hasImg = screenJpegBytes != null && screenJpegBytes.Length > 0;
            AssistantReply first = await PostAnthropicOnceAsync(apiKey, model.Trim(), userText, hasImg ? screenJpegBytes : null, screenOcrText, history);
            if (!first.Success && hasImg)
            {
                // Non-vision fallback: keep OCR text context cleanly
                AssistantReply fallback = await PostAnthropicOnceAsync(apiKey, model.Trim(), userText, null, screenOcrText, history);
                if (fallback.Success) return fallback;
            }
            return first;
        }

        private static async Task<AssistantReply> PostAnthropicOnceAsync(
            string apiKey,
            string model,
            string userText,
            byte[] jpegBytes,
            string screenOcrText,
            List<AssistantTurn> history)
        {
            AssistantReply res = new AssistantReply();
            res.ProviderLabel = "LLM (" + model + ")";
            try
            {
                string baseUrl = Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL");
                if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = "https://api.anthropic.com";
                string url = baseUrl.Trim().TrimEnd('/') + "/v1/messages";

                List<object> msgs = new List<object>();
                if (history != null)
                {
                    int start = Math.Max(0, history.Count - 4);
                    for (int i = start; i < history.Count; i++)
                    {
                        string r = string.Equals(history[i].Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user";
                        msgs.Add(new Dictionary<string, object>
                        {
                            { "role", r },
                            { "content", history[i].Text }
                        });
                    }
                }

                string prompt = string.IsNullOrWhiteSpace(userText) ? "Merhaba." : userText;
                if (!string.IsNullOrWhiteSpace(screenOcrText))
                {
                    string clipped = screenOcrText.Length > 3200 ? screenOcrText.Substring(0, 3200) : screenOcrText;
                    prompt += "\n\n[İzinli Ekran Taraması — OCR Metni]:\n" + clipped;
                }

                object userContent;
                if (jpegBytes != null && jpegBytes.Length > 0)
                {
                    userContent = new object[]
                    {
                        new Dictionary<string, object>
                        {
                            { "type", "image" },
                            { "source", new Dictionary<string, object>
                                {
                                    { "type", "base64" },
                                    { "media_type", "image/jpeg" },
                                    { "data", Convert.ToBase64String(jpegBytes) }
                                }
                            }
                        },
                        new Dictionary<string, object>
                        {
                            { "type", "text" },
                            { "text", prompt }
                        }
                    };
                }
                else
                {
                    userContent = prompt;
                }

                msgs.Add(new Dictionary<string, object>
                {
                    { "role", "user" },
                    { "content", userContent }
                });

                Dictionary<string, object> payload = new Dictionary<string, object>
                {
                    { "model", model },
                    { "max_tokens", 500 },
                    { "system", BuildSystemPrompt() },
                    { "messages", msgs.ToArray() }
                };

                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 25 * 1024 * 1024;
                string json = ser.Serialize(payload);

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    req.Headers.TryAddWithoutValidation("x-api-key", apiKey);
                    req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
                    req.Content = new StringContent(json, Encoding.UTF8, "application/json");

                    using (HttpResponseMessage resp = await Http.SendAsync(req))
                    {
                        string raw = await resp.Content.ReadAsStringAsync();
                        if (!resp.IsSuccessStatusCode)
                        {
                            res.Success = false;
                            res.ErrorMessage = string.Format("LLM HTTP {0}: {1}", (int)resp.StatusCode, raw.Length > 160 ? raw.Substring(0, 160) : raw);
                            return res;
                        }

                        Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(raw);
                        StringBuilder sb = new StringBuilder();
                        if (root != null && root.ContainsKey("content"))
                        {
                            ArrayList arr = root["content"] as ArrayList;
                            if (arr != null)
                            {
                                for (int i = 0; i < arr.Count; i++)
                                {
                                    Dictionary<string, object> block = arr[i] as Dictionary<string, object>;
                                    if (block != null && block.ContainsKey("text")) sb.Append(Convert.ToString(block["text"]));
                                }
                            }
                        }
                        ParseReplyCommands(sb.ToString(), res);
                        res.Success = true;
                        return res;
                    }
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = "LLM bağlantı hatası: " + ex.Message;
                return res;
            }
        }

        private static void ParseReplyCommands(string raw, AssistantReply res)
        {
            if (string.IsNullOrEmpty(raw))
            {
                res.DisplayText = "";
                return;
            }
            MatchCollection matches = Regex.Matches(raw, @"\[CMD:([^\]]+)\]");
            for (int i = 0; i < matches.Count; i++)
            {
                string tag = matches[i].Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(tag)) res.Commands.Add(tag);
            }
            res.DisplayText = Regex.Replace(raw, @"\[CMD:[^\]]+\]", "").Trim();
        }
    }

    public class AssistantWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly ThemePalette _palette;
        private readonly AssistantCommandContext _cmdCtx;
        private readonly Action _saveSettings;
        private readonly Action<bool> _onWakeWordChanged;
        private readonly List<AssistantTurn> _history = new List<AssistantTurn>();

        private readonly StackPanel _chatStack;
        private readonly ScrollViewer _chatScroll;
        private readonly TextBox _inputBox;
        private readonly Button _micBtn;
        private readonly Border _micLevelFill;
        private readonly Border _settingsDrawer;
        private readonly PasswordBox _geminiKeyBox;
        private readonly TextBlock _providerPillText;
        private readonly TextBlock _statusText;
        private readonly Border _scanTogglePill;
        private readonly TextBlock _scanToggleText;
        private readonly Border _wakeTogglePill;
        private readonly TextBlock _wakeToggleText;
        private readonly Border _ttsTogglePill;
        private readonly TextBlock _ttsToggleText;

        private WaveInRecorder _recorder;
        private bool _isRecording;
        private bool _isBusy;
        private string _pendingScreenQuestion = "";

        public AssistantWindow(
            AppSettings settings,
            ThemePalette palette,
            AssistantCommandContext cmdCtx,
            Action saveSettings,
            Action<bool> onWakeWordChanged)
        {
            _settings = settings;
            _palette = palette ?? ThemeManager.GetPalette("DarkGlass");
            _cmdCtx = cmdCtx;
            _saveSettings = saveSettings;
            _onWakeWordChanged = onWakeWordChanged;

            Title = "Aura Asistan";
            Width = 460;
            Height = 590;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI");

            Left = Math.Round((SystemParameters.PrimaryScreenWidth - Width) / 2.0);
            Top = 54;

            Border card = new Border
            {
                CornerRadius = new CornerRadius(22),
                BorderThickness = new Thickness(1.2),
                Background = _palette.CardBackground,
                BorderBrush = _palette.CardBorder,
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(6)
            };

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });

            // Row 0: Header
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border badge = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = _palette.AccentBrush,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = WidgetBase.CreateMdl2Icon("\uE720", 12, _palette.TextOnAccent);

            StackPanel titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "Aura Asistan",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });

            Border providerPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            _providerPillText = new TextBlock
            {
                Text = AssistantAiClient.GetActiveProviderSummary(_settings),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.AccentBrush
            };
            providerPill.Child = _providerPillText;
            titleStack.Children.Add(providerPill);

            Button gearBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE713", 11, _palette.TextSecondary), 12, new Thickness(0));
            gearBtn.Width = 26;
            gearBtn.Height = 26;
            gearBtn.Margin = new Thickness(0, 0, 6, 0);
            gearBtn.Background = _palette.ButtonBackground;
            gearBtn.BorderBrush = _palette.SubCardBorder;
            gearBtn.ToolTip = "API Anahtarı Ayarları";

            Button closeBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE711", 10, _palette.TextSecondary), 12, new Thickness(0));
            closeBtn.Width = 26;
            closeBtn.Height = 26;
            closeBtn.Background = _palette.ButtonBackground;
            closeBtn.BorderBrush = _palette.SubCardBorder;
            closeBtn.Click += delegate(object s, RoutedEventArgs e) { Close(); };

            Grid.SetColumn(badge, 0);
            Grid.SetColumn(titleStack, 1);
            Grid.SetColumn(gearBtn, 2);
            Grid.SetColumn(closeBtn, 3);
            hdr.Children.Add(badge);
            hdr.Children.Add(titleStack);
            hdr.Children.Add(gearBtn);
            hdr.Children.Add(closeBtn);
            hdr.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                try { DragMove(); } catch { }
            };
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Row 1: Toggle bar (Consented Screen Scan, Wake Word, TTS)
            StackPanel toggleBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
            _scanToggleText = new TextBlock { FontSize = 10, FontWeight = FontWeights.SemiBold };
            _scanTogglePill = CreateTogglePill(_scanToggleText, "Her çağrıda ekranı izinli tarama (açık/kapalı)", delegate()
            {
                _settings.AssistantAutoScanScreen = !_settings.AssistantAutoScanScreen;
                if (_saveSettings != null) _saveSettings();
                RefreshToggleStyles();
            });
            _wakeToggleText = new TextBlock { FontSize = 10, FontWeight = FontWeights.SemiBold };
            _wakeTogglePill = CreateTogglePill(_wakeToggleText, "\"Hey Google\" / \"Hey Aura\" sesli uyandırma", delegate()
            {
                bool next = !_settings.AssistantWakeWordEnabled;
                if (_onWakeWordChanged != null) _onWakeWordChanged(next);
                else { _settings.AssistantWakeWordEnabled = next; if (_saveSettings != null) _saveSettings(); }
                RefreshToggleStyles();
            });
            _ttsToggleText = new TextBlock { FontSize = 10, FontWeight = FontWeights.SemiBold };
            _ttsTogglePill = CreateTogglePill(_ttsToggleText, "Türkçe sesli yanıt (Microsoft Tolga)", delegate()
            {
                _settings.AssistantVoiceReply = !_settings.AssistantVoiceReply;
                if (!_settings.AssistantVoiceReply) TurkishTtsService.StopSpeaking();
                if (_saveSettings != null) _saveSettings();
                RefreshToggleStyles();
            });
            toggleBar.Children.Add(_scanTogglePill);
            toggleBar.Children.Add(_wakeTogglePill);
            toggleBar.Children.Add(_ttsTogglePill);
            Grid.SetRow(toggleBar, 1);
            root.Children.Add(toggleBar);

            // Row 2: Collapsible API Drawer
            _settingsDrawer = new Border
            {
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(12),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            Grid drawerGrid = new Grid();
            drawerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            drawerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            drawerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            drawerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock keyLbl = new TextBlock
            {
                Text = "Google Gemini API Anahtarı (AI Studio ücretsiz — opsiyonel, girilmezse evren LLM kullanılır):",
                FontSize = 9.5,
                Foreground = _palette.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 5)
            };
            Grid.SetColumnSpan(keyLbl, 2);
            Grid.SetRow(keyLbl, 0);
            drawerGrid.Children.Add(keyLbl);

            _geminiKeyBox = new PasswordBox
            {
                Height = 26,
                FontSize = 11,
                Foreground = _palette.TextPrimary,
                Background = _palette.CardBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 6, 0)
            };
            if (!string.IsNullOrEmpty(_settings.AssistantGeminiApiKey)) _geminiKeyBox.Password = _settings.AssistantGeminiApiKey;
            Grid.SetColumn(_geminiKeyBox, 0);
            Grid.SetRow(_geminiKeyBox, 1);
            drawerGrid.Children.Add(_geminiKeyBox);

            Button saveKeyBtn = WidgetBase.CreateFlatButton(new TextBlock { Text = "Kaydet", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = _palette.TextOnAccent }, 8, new Thickness(10, 4, 10, 4));
            saveKeyBtn.Background = _palette.AccentBrush;
            saveKeyBtn.BorderBrush = _palette.AccentBrush;
            saveKeyBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _settings.AssistantGeminiApiKey = (_geminiKeyBox.Password ?? "").Trim();
                if (_saveSettings != null) _saveSettings();
                _providerPillText.Text = AssistantAiClient.GetActiveProviderSummary(_settings);
                _settingsDrawer.Visibility = Visibility.Collapsed;
                SetStatus("✓ API ayarı kaydedildi (" + _providerPillText.Text + ")", false);
            };
            Grid.SetColumn(saveKeyBtn, 1);
            Grid.SetRow(saveKeyBtn, 1);
            drawerGrid.Children.Add(saveKeyBtn);
            _settingsDrawer.Child = drawerGrid;
            Grid.SetRow(_settingsDrawer, 2);
            root.Children.Add(_settingsDrawer);

            gearBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _settingsDrawer.Visibility = _settingsDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };

            // Row 3: Chat area
            Border chatBox = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = _palette.SubCardBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 8, 8)
            };
            _chatScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _chatStack = new StackPanel();
            _chatScroll.Content = _chatStack;
            chatBox.Child = _chatScroll;
            Grid.SetRow(chatBox, 3);
            root.Children.Add(chatBox);

            // Row 4: Input + Mic bar
            Grid inputRow = new Grid { Margin = new Thickness(0, 8, 0, 4) };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid micWrap = new Grid { Margin = new Thickness(0, 0, 6, 0) };
            _micBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE720", 14, _palette.TextOnAccent), 18, new Thickness(0));
            _micBtn.Width = 36;
            _micBtn.Height = 36;
            _micBtn.Background = _palette.AccentBrush;
            _micBtn.BorderBrush = _palette.AccentBrush;
            _micBtn.ToolTip = "Konuş / Durdur";
            _micBtn.Click += delegate(object s, RoutedEventArgs e) { ToggleMicRecording(); };

            Border micLevelTrack = new Border
            {
                Width = 30,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = _palette.RingTrack,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2),
                IsHitTestVisible = false
            };
            _micLevelFill = new Border
            {
                Width = 0,
                Height = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            micLevelTrack.Child = _micLevelFill;
            micWrap.Children.Add(_micBtn);
            micWrap.Children.Add(micLevelTrack);

            Border inputBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 0)
            };
            _inputBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = _palette.TextPrimary,
                CaretBrush = _palette.AccentBrush,
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _inputBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitInputText();
                }
            };
            inputBorder.Child = _inputBox;

            Button sendBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE724", 13, _palette.TextOnAccent), 12, new Thickness(12, 0, 12, 0));
            sendBtn.Height = 36;
            sendBtn.Background = _palette.AccentBrush;
            sendBtn.BorderBrush = _palette.AccentBrush;
            sendBtn.ToolTip = "Gönder";
            sendBtn.Click += delegate(object s, RoutedEventArgs e) { SubmitInputText(); };

            Grid.SetColumn(micWrap, 0);
            Grid.SetColumn(inputBorder, 1);
            Grid.SetColumn(sendBtn, 2);
            inputRow.Children.Add(micWrap);
            inputRow.Children.Add(inputBorder);
            inputRow.Children.Add(sendBtn);
            Grid.SetRow(inputRow, 4);
            root.Children.Add(inputRow);

            // Row 5: Status bar
            _statusText = new TextBlock
            {
                Text = "Alt+Shift+A • \"Hey Google\" / \"Hey Aura\" veya mikrofon düğmesi",
                FontSize = 10,
                Foreground = _palette.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetRow(_statusText, 5);
            root.Children.Add(_statusText);

            card.Child = root;
            Content = card;

            RefreshToggleStyles();
            AddWelcomeBubble();

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    TurkishTtsService.StopSpeaking();
                    Close();
                }
            };
            Closed += delegate(object s, EventArgs e)
            {
                StopMicSilently();
                TurkishTtsService.StopSpeaking();
            };
        }

        private Border CreateTogglePill(TextBlock lbl, string tip, Action onClick)
        {
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
                Child = lbl
            };
            pill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { onClick(); };
            return pill;
        }

        private void RefreshToggleStyles()
        {
            StylePill(_scanTogglePill, _scanToggleText, _settings.AssistantAutoScanScreen, "Ekran Taraması: Açık", "Ekran Taraması: İzinli");
            StylePill(_wakeTogglePill, _wakeToggleText, _settings.AssistantWakeWordEnabled, "Hey Google/Aura: Açık", "Hey Google/Aura: Kapalı");
            StylePill(_ttsTogglePill, _ttsToggleText, _settings.AssistantVoiceReply, "Sesli Yanıt: Açık", "Sesli Yanıt: Sessiz");
        }

        private void StylePill(Border pill, TextBlock txt, bool active, string onText, string offText)
        {
            pill.Background = active ? _palette.AccentSoft : _palette.InputBackground;
            pill.BorderBrush = active ? _palette.AccentBrush : _palette.SubCardBorder;
            txt.Foreground = active ? _palette.AccentBrush : _palette.TextSecondary;
            txt.Text = active ? onText : offText;
        }

        private void SetStatus(string text, bool isError)
        {
            _statusText.Text = text ?? "";
            _statusText.Foreground = isError ? _palette.DangerBrush : _palette.TextMuted;
        }

        private void AddWelcomeBubble()
        {
            AddAssistantBubble("Merhaba! Windows komutlarını çalıştırabilir, sorularını yanıtlayabilir veya izninle ekranını tarayıp ekranda ne yaptığını açıklayabilirim.", null);
            WrapPanel chips = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            AddSuggestionChip(chips, "Ekranda ne var?", true);
            AddSuggestionChip(chips, "Sesi %50 yap", false);
            AddSuggestionChip(chips, "Hava durumu", false);
            AddSuggestionChip(chips, "Sistem durumu", false);
            _chatStack.Children.Add(chips);
        }

        private void AddSuggestionChip(WrapPanel parent, string label, bool requireScreenConsent)
        {
            TextBlock tb = new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = _palette.AccentBrush };
            Button b = WidgetBase.CreateFlatButton(tb, 10, new Thickness(8, 3, 8, 3));
            b.Background = _palette.InputBackground;
            b.BorderBrush = _palette.SubCardBorder;
            b.Margin = new Thickness(0, 0, 6, 4);
            b.Click += async delegate(object s, RoutedEventArgs e)
            {
                await HandleUserPromptAsync(label, null, requireScreenConsent);
            };
            parent.Children.Add(b);
        }

        private void AddUserBubble(string text)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12, 12, 4, 12),
                Background = _palette.AccentBrush,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(48, 3, 2, 6),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            b.Child = new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = _palette.TextOnAccent,
                TextWrapping = TextWrapping.Wrap
            };
            _chatStack.Children.Add(b);
            _chatScroll.ScrollToEnd();
        }

        private void AddAssistantBubble(string text, List<string> actionBadges)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12, 12, 12, 4),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(2, 3, 36, 6),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = _palette.TextPrimary,
                TextWrapping = TextWrapping.Wrap
            });
            if (actionBadges != null && actionBadges.Count > 0)
            {
                TextBlock actTb = new TextBlock
                {
                    Text = "✓ " + string.Join(" • ", actionBadges.ToArray()),
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _palette.SuccessBrush,
                    Margin = new Thickness(0, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                };
                sp.Children.Add(actTb);
            }
            b.Child = sp;
            _chatStack.Children.Add(b);
            _chatScroll.ScrollToEnd();
        }

        private void AddConsentBubble(string question)
        {
            _pendingScreenQuestion = question;
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = _palette.InputBackground,
                BorderBrush = _palette.AccentBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(2, 3, 24, 6)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = "İzninle şu anki ekranını tarayıp analiz edebilirim (yalnız bu istek için bellekte işlenir):",
                FontSize = 11,
                Foreground = _palette.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
            Button allowBtn = WidgetBase.CreateFlatButton(new TextBlock
            {
                Text = "İzin Ver ve Ekranı Tara",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.TextOnAccent
            }, 8, new Thickness(10, 5, 10, 5));
            allowBtn.Background = _palette.AccentBrush;
            allowBtn.BorderBrush = _palette.AccentBrush;
            allowBtn.HorizontalAlignment = HorizontalAlignment.Left;
            allowBtn.Click += async delegate(object s, RoutedEventArgs e)
            {
                allowBtn.IsEnabled = false;
                await HandleUserPromptAsync(_pendingScreenQuestion, null, true);
            };
            sp.Children.Add(allowBtn);
            b.Child = sp;
            _chatStack.Children.Add(b);
            _chatScroll.ScrollToEnd();
        }

        public async void StartExternalQuery(bool autoListen, string initialPrompt)
        {
            Activate();
            if (!string.IsNullOrWhiteSpace(initialPrompt))
            {
                bool autoScan = _settings.AssistantAutoScanScreen;
                await HandleUserPromptAsync(initialPrompt, null, autoScan);
                return;
            }
            if (autoListen)
            {
                StartMicRecording();
            }
            else
            {
                _inputBox.Focus();
            }
        }

        private void ToggleMicRecording()
        {
            if (_isRecording) StopMicAndTranscribe();
            else StartMicRecording();
        }

        private void StartMicRecording()
        {
            if (_isRecording || _isBusy) return;
            if (!WaveInRecorder.HasMicrophone())
            {
                SetStatus("Mikrofon algılanamadı.", true);
                return;
            }
            TurkishTtsService.StopSpeaking();
            _recorder = new WaveInRecorder();
            bool ok = _recorder.Start(
                delegate(double level)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _micLevelFill.Width = Math.Round(30.0 * Math.Max(0.05, Math.Min(1.0, level)));
                    }));
                },
                delegate(byte[] wav)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        OnRecordedAudioReady(wav);
                    }));
                },
                true,
                14);
            if (!ok)
            {
                _recorder.Dispose();
                _recorder = null;
                SetStatus("Mikrofon açılamadı.", true);
                return;
            }
            _isRecording = true;
            _micBtn.Background = _palette.DangerBrush;
            _micBtn.BorderBrush = _palette.DangerBrush;
            SetStatus("Dinleniyor... Konuşmanız bitince otomatik durur.", false);
        }

        private void StopMicAndTranscribe()
        {
            if (!_isRecording || _recorder == null) return;
            byte[] wav = _recorder.StopAndBuildWav();
            _recorder.Dispose();
            _recorder = null;
            OnRecordedAudioReady(wav);
        }

        private void StopMicSilently()
        {
            _isRecording = false;
            if (_recorder != null)
            {
                try { _recorder.Dispose(); } catch { }
                _recorder = null;
            }
        }

        private async void OnRecordedAudioReady(byte[] wav)
        {
            _isRecording = false;
            if (_recorder != null)
            {
                try { _recorder.Dispose(); } catch { }
                _recorder = null;
            }
            _micLevelFill.Width = 0;
            _micBtn.Background = _palette.AccentBrush;
            _micBtn.BorderBrush = _palette.AccentBrush;

            if (wav == null || wav.Length < 2000)
            {
                SetStatus("Ses algılanamadı, tekrar deneyin.", false);
                return;
            }

            SetStatus("Ses yazıya çevriliyor...", false);
            string transcript = await SpeechToTextService.TranscribeWavAsync(wav);
            bool hasGemini = !string.IsNullOrEmpty(AssistantAiClient.GetConfiguredGeminiKey(_settings));

            if (string.IsNullOrWhiteSpace(transcript) && !hasGemini)
            {
                SetStatus("Konuşma çözümlenemedi (internet veya net mikrofon gerekir).", true);
                return;
            }

            await HandleUserPromptAsync(transcript, hasGemini ? wav : null, _settings.AssistantAutoScanScreen);
        }

        private async void SubmitInputText()
        {
            string text = (_inputBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text) || _isBusy) return;
            _inputBox.Text = "";
            await HandleUserPromptAsync(text, null, _settings.AssistantAutoScanScreen);
        }

        private async Task HandleUserPromptAsync(string text, byte[] wavBytes, bool scanScreenWithConsent)
        {
            if (_isBusy) return;
            _isBusy = true;
            try
            {
                string displayUser = string.IsNullOrWhiteSpace(text) ? "🎤 (Sesli mesaj)" : text;
                AddUserBubble(displayUser);

                // 1. Instant local command match first (when not a screen-inspection question)
                if (!string.IsNullOrWhiteSpace(text) && !AssistantAiClient.NeedsScreenPermissionPrompt(text))
                {
                    string localResult = await AssistantCommandExecutor.TryExecuteLocalCommandAsync(text, _cmdCtx);
                    if (!string.IsNullOrEmpty(localResult))
                    {
                        AddAssistantBubble(localResult, new List<string> { "Yerel Komut" });
                        SetStatus("✓ Komut yürütüldü", false);
                        if (_settings.AssistantVoiceReply)
                        {
                            try { await TurkishTtsService.SpeakAsync(localResult); } catch { }
                        }
                        return;
                    }
                }

                // 2. Ask consent if screen analysis is requested without prior permission toggle
                if (!scanScreenWithConsent && !string.IsNullOrWhiteSpace(text) && AssistantAiClient.NeedsScreenPermissionPrompt(text))
                {
                    AddConsentBubble(text);
                    SetStatus("Ekran taraması için onay bekleniyor...", false);
                    return;
                }

                // 3. Optional consented screen capture (briefly hide AssistantWindow so it captures user's real screen)
                byte[] jpeg = null;
                string ocr = "";
                if (scanScreenWithConsent)
                {
                    SetStatus("İzninle ekran taranıyor...", false);
                    Opacity = 0;
                    await Task.Delay(130);
                    try
                    {
                        ScreenCapturePayload cap = await AssistantAiClient.CaptureScreenAsync(1280);
                        if (cap != null)
                        {
                            jpeg = cap.JpegBytes;
                            ocr = cap.OcrText;
                        }
                    }
                    finally
                    {
                        Opacity = 1;
                        Activate();
                    }
                }

                SetStatus("Yanıt hazırlanıyor...", false);
                AssistantReply reply = await AssistantAiClient.AskAsync(text, wavBytes, jpeg, ocr, _settings, _history);
                if (!reply.Success)
                {
                    AddAssistantBubble(reply.ErrorMessage ?? "Yanıt alınamadı.", null);
                    SetStatus(reply.ProviderLabel ?? "Hata", true);
                    return;
                }

                List<string> badges = new List<string>();
                if (reply.Commands != null)
                {
                    for (int i = 0; i < reply.Commands.Count; i++)
                    {
                        string badge = await AssistantCommandExecutor.ExecuteAiActionTagAsync(reply.Commands[i], _cmdCtx);
                        if (!string.IsNullOrEmpty(badge)) badges.Add(badge);
                    }
                }
                if (jpeg != null) badges.Add("Ekran Tarandı");

                _history.Add(new AssistantTurn { Role = "user", Text = displayUser });
                _history.Add(new AssistantTurn { Role = "assistant", Text = reply.DisplayText });
                if (_history.Count > 10) _history.RemoveRange(0, _history.Count - 10);

                string finalText = string.IsNullOrWhiteSpace(reply.DisplayText) ? "İşlem tamamlandı." : reply.DisplayText;
                AddAssistantBubble(finalText, badges);
                SetStatus("✓ " + (reply.ProviderLabel ?? "Hazır"), false);

                if (_settings.AssistantVoiceReply)
                {
                    try { await TurkishTtsService.SpeakAsync(finalText); } catch { }
                }
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("AssistantHandlePrompt", ex);
                AddAssistantBubble("Bir hata oluştu: " + ex.Message, null);
                SetStatus("Hata", true);
            }
            finally
            {
                Opacity = 1;
                _isBusy = false;
            }
        }
    }
}
