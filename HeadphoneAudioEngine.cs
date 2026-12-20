using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FloatingClockApp
{
    public sealed class AudioOutputDeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsHeadphone { get; set; }
        public bool IsHandsFree { get; set; }
        public bool IsDefault { get; set; }

        public string DisplayLabel
        {
            get
            {
                if (IsHeadphone && !IsHandsFree)
                {
                    return "[耳机] " + Name;
                }
                if (IsHeadphone)
                {
                    return "[耳机/通话] " + Name;
                }
                return Name;
            }
        }

        public override string ToString()
        {
            return DisplayLabel;
        }
    }

    public sealed class PcmAudioClip
    {
        public float[] InterleavedSamples { get; private set; }
        public int SampleRate { get; private set; }
        public int Channels { get; private set; }

        public PcmAudioClip(float[] interleavedSamples, int sampleRate, int channels)
        {
            InterleavedSamples = interleavedSamples;
            SampleRate = sampleRate;
            Channels = channels;
        }

        public int FrameCount
        {
            get
            {
                if (InterleavedSamples == null || Channels <= 0) return 0;
                return InterleavedSamples.Length / Channels;
            }
        }
    }

    public sealed class HeadphoneAudioEngine : IDisposable
    {
        private readonly object _sync = new object();
        private Thread _playThread;
        private volatile bool _stopRequested;
        private volatile bool _isPlaying;
        private float _targetVolume = 0.65f;
        private Action<string> _onDeviceDisconnected;

        public bool IsPlaying
        {
            get { return _isPlaying; }
        }

        public void SetVolume(double volume)
        {
            float clamped = (float)Math.Max(0.0, Math.Min(1.0, volume));
            _targetVolume = clamped;
        }

        public static List<AudioOutputDeviceInfo> GetActiveOutputDevices()
        {
            List<AudioOutputDeviceInfo> result = new List<AudioOutputDeviceInfo>();
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;
            string defaultId = null;

            try
            {
                enumerator = CreateDeviceEnumerator();
                if (enumerator == null) return result;

                IMMDevice defaultDev = null;
                try
                {
                    if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out defaultDev) == 0 && defaultDev != null)
                    {
                        string id;
                        if (defaultDev.GetId(out id) == 0)
                        {
                            defaultId = id;
                        }
                    }
                }
                catch
                {
                    // Ignore when no default endpoint exists
                }
                finally
                {
                    ReleaseCom(defaultDev);
                }

                int hr = enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceStateActive, out collection);
                if (hr != 0 || collection == null) return result;

                uint count;
                if (collection.GetCount(out count) != 0) return result;

                for (uint i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    try
                    {
                        if (collection.Item(i, out device) != 0 || device == null) continue;
                        string id;
                        if (device.GetId(out id) != 0 || string.IsNullOrEmpty(id)) continue;

                        string name = GetDeviceFriendlyName(device);
                        if (string.IsNullOrEmpty(name)) name = id;

                        uint formFactor = GetDeviceFormFactor(device);
                        bool isHandsFree = IsHandsFreeName(name);
                        bool isHeadphone = (formFactor == EndpointFormFactorHeadphones || formFactor == EndpointFormFactorHeadset) ||
                                           IsHeadphoneName(name);

                        AudioOutputDeviceInfo info = new AudioOutputDeviceInfo();
                        info.Id = id;
                        info.Name = name;
                        info.IsHeadphone = isHeadphone;
                        info.IsHandsFree = isHandsFree;
                        info.IsDefault = string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase);
                        result.Add(info);
                    }
                    finally
                    {
                        ReleaseCom(device);
                    }
                }
            }
            catch
            {
                // Return partial/empty list on COM error
            }
            finally
            {
                ReleaseCom(collection);
                ReleaseCom(enumerator);
            }

            result.Sort(delegate(AudioOutputDeviceInfo a, AudioOutputDeviceInfo b)
            {
                int scoreA = GetDevicePriorityScore(a);
                int scoreB = GetDevicePriorityScore(b);
                if (scoreA != scoreB) return scoreB.CompareTo(scoreA);
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            return result;
        }

        private static int GetDevicePriorityScore(AudioOutputDeviceInfo d)
        {
            int score = 0;
            if (d.IsHeadphone) score += 100;
            if (d.IsHeadphone && !d.IsHandsFree) score += 40;
            if (d.IsDefault) score += 10;
            return score;
        }

        public static AudioOutputDeviceInfo FindPreferredHeadphone(List<AudioOutputDeviceInfo> devices)
        {
            if (devices == null || devices.Count == 0) return null;
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i].IsHeadphone && !devices[i].IsHandsFree)
                {
                    return devices[i];
                }
            }
            for (int i = 0; i < devices.Count; i++)
            {
                if (devices[i].IsHeadphone)
                {
                    return devices[i];
                }
            }
            return null;
        }

        public static bool IsDeviceOnline(string deviceId, out string liveName)
        {
            liveName = null;
            if (string.IsNullOrEmpty(deviceId)) return false;

            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = CreateDeviceEnumerator();
                if (enumerator == null) return false;

                if (enumerator.GetDevice(deviceId, out device) != 0 || device == null)
                {
                    return false;
                }

                int state;
                if (device.GetState(out state) != 0)
                {
                    return false;
                }

                liveName = GetDeviceFriendlyName(device);
                return state == DeviceStateActive;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        /// <summary>
        /// Strictly plays audio ONLY on the pinned deviceId. Never falls back to system default output.
        /// </summary>
        public bool StartPlaybackOnPinnedDevice(
            string deviceId,
            bool useCustomFile,
            string customFilePath,
            double volume,
            double fadeInSeconds,
            bool loop,
            Action<string> onDeviceDisconnected,
            out string errorMessage)
        {
            errorMessage = null;
            Stop();

            if (string.IsNullOrEmpty(deviceId))
            {
                errorMessage = "尚未绑定耳机输出设备，已禁止播放以防外放。";
                return false;
            }

            string liveName;
            if (!IsDeviceOnline(deviceId, out liveName))
            {
                errorMessage = "绑定的耳机设备当前未连接或未启用，已静音防外放。";
                return false;
            }

            PcmAudioClip clip = null;
            if (useCustomFile)
            {
                if (string.IsNullOrEmpty(customFilePath) || !File.Exists(customFilePath))
                {
                    errorMessage = "自定义铃声文件不存在，已自动改用内置柔和铃声。";
                    clip = GenerateGentleChimeClip(48000);
                }
                else
                {
                    string decodeError;
                    clip = DecodeAudioFile(customFilePath, out decodeError);
                    if (clip == null || clip.FrameCount == 0)
                    {
                        errorMessage = "无法解码所选音频文件（" + (decodeError ?? "格式不支持") + "），已改用内置柔和铃声。";
                        clip = GenerateGentleChimeClip(48000);
                    }
                }
            }
            else
            {
                clip = GenerateGentleChimeClip(48000);
            }

            lock (_sync)
            {
                _stopRequested = false;
                _isPlaying = true;
                _targetVolume = (float)Math.Max(0.0, Math.Min(1.0, volume));
                _onDeviceDisconnected = onDeviceDisconnected;

                Thread thread = new Thread(delegate()
                {
                    RunWasapiPlaybackLoop(deviceId, clip, fadeInSeconds, loop);
                });
                thread.IsBackground = true;
                thread.Name = "HeadphoneAlarmPlayback";
                thread.SetApartmentState(ApartmentState.MTA);
                _playThread = thread;
                thread.Start();
            }

            return true;
        }

        public void Stop()
        {
            Thread threadToJoin = null;
            lock (_sync)
            {
                _stopRequested = true;
                threadToJoin = _playThread;
            }

            if (threadToJoin != null && threadToJoin != Thread.CurrentThread)
            {
                try
                {
                    threadToJoin.Join(1500);
                }
                catch
                {
                    // Ignore join errors
                }
            }

            lock (_sync)
            {
                if (_playThread == threadToJoin)
                {
                    _playThread = null;
                }
                _isPlaying = false;
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void RunWasapiPlaybackLoop(string deviceId, PcmAudioClip sourceClip, double fadeInSeconds, bool loop)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient audioClient = null;
            IAudioRenderClient renderClient = null;
            IntPtr mixFormatPtr = IntPtr.Zero;
            string disconnectReason = null;

            try
            {
                enumerator = CreateDeviceEnumerator();
                if (enumerator == null)
                {
                    disconnectReason = "无法初始化音频设备管理器。";
                    return;
                }

                // STRICT: GetDevice by exact pinned ID only — never GetDefaultAudioEndpoint.
                if (enumerator.GetDevice(deviceId, out device) != 0 || device == null)
                {
                    disconnectReason = "绑定的耳机设备已不可用，已自动静音防外放。";
                    return;
                }

                int state;
                if (device.GetState(out state) != 0 || state != DeviceStateActive)
                {
                    disconnectReason = "绑定的耳机设备已断开，已自动静音防外放。";
                    return;
                }

                Guid iidAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
                object audioClientObj;
                int hr = device.Activate(ref iidAudioClient, ClsCtxAll, IntPtr.Zero, out audioClientObj);
                if (hr != 0 || audioClientObj == null)
                {
                    disconnectReason = "无法打开绑定耳机音频通道，已静音防外放。";
                    return;
                }
                audioClient = (IAudioClient)audioClientObj;

                hr = audioClient.GetMixFormat(out mixFormatPtr);
                if (hr != 0 || mixFormatPtr == IntPtr.Zero)
                {
                    disconnectReason = "无法读取耳机音频格式。";
                    return;
                }

                WaveFormatInfo mixInfo = ParseWaveFormat(mixFormatPtr);
                if (mixInfo.SampleRate <= 0 || mixInfo.Channels <= 0 || (!mixInfo.IsFloat32 && !mixInfo.IsPcm16))
                {
                    disconnectReason = "耳机混音格式不受支持。";
                    return;
                }

                // 200ms shared-mode buffer
                long bufferDurationHns = 2000000;
                hr = audioClient.Initialize(
                    AudioClientShareModeShared,
                    0,
                    bufferDurationHns,
                    0,
                    mixFormatPtr,
                    IntPtr.Zero);
                if (hr != 0)
                {
                    disconnectReason = "绑定耳机音频初始化失败，已静音防外放。";
                    return;
                }

                uint bufferFrameCount;
                hr = audioClient.GetBufferSize(out bufferFrameCount);
                if (hr != 0 || bufferFrameCount == 0)
                {
                    disconnectReason = "耳机音频缓冲区初始化失败。";
                    return;
                }

                Guid iidRenderClient = new Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
                object renderObj;
                hr = audioClient.GetService(ref iidRenderClient, out renderObj);
                if (hr != 0 || renderObj == null)
                {
                    disconnectReason = "无法获取耳机音频渲染服务。";
                    return;
                }
                renderClient = (IAudioRenderClient)renderObj;

                // Resample source clip once to match the pinned headphone's exact mix sample rate & channels
                float[] resampled = ResampleToMixFormat(sourceClip, mixInfo.SampleRate, mixInfo.Channels);
                int totalFrames = resampled.Length / mixInfo.Channels;
                if (totalFrames <= 0) return;

                // 0.25s silent lead-in to wake Bluetooth A2DP cleanly without clipping the first chime note
                int leadInFrames = (int)(mixInfo.SampleRate * 0.25);
                long fadeFrames = fadeInSeconds > 0.05 ? (long)(mixInfo.SampleRate * fadeInSeconds) : 0;

                int playFrameCursor = 0;
                long renderedFramesTotal = 0;
                bool finishedClip = false;

                // Pre-fill initial silence buffer before Start
                IntPtr initBuf;
                uint prefillFrames = Math.Min(bufferFrameCount, (uint)Math.Max(1, mixInfo.SampleRate / 20));
                if (renderClient.GetBuffer(prefillFrames, out initBuf) == 0 && initBuf != IntPtr.Zero)
                {
                    ZeroMemory(initBuf, (int)(prefillFrames * mixInfo.BlockAlign));
                    renderClient.ReleaseBuffer(prefillFrames, 0);
                }

                hr = audioClient.Start();
                if (hr != 0)
                {
                    disconnectReason = "启动耳机播放失败。";
                    return;
                }

                int sleepMs = Math.Max(10, Math.Min(40, (int)((bufferFrameCount * 1000L) / (mixInfo.SampleRate * 4L))));

                while (!_stopRequested)
                {
                    uint padding;
                    hr = audioClient.GetCurrentPadding(out padding);
                    if (hr == AudclntEDeviceInvalidated || hr != 0)
                    {
                        disconnectReason = "耳机在响铃期间已断开，已自动静音防外放。";
                        break;
                    }

                    // Double-check live endpoint state periodically (~every 500ms)
                    if (renderedFramesTotal % Math.Max(1, mixInfo.SampleRate / 2) < bufferFrameCount)
                    {
                        int liveState;
                        if (device.GetState(out liveState) != 0 || liveState != DeviceStateActive)
                        {
                            disconnectReason = "耳机在响铃期间已断开，已自动静音防外放。";
                            break;
                        }
                    }

                    uint available = bufferFrameCount > padding ? bufferFrameCount - padding : 0;
                    if (available == 0)
                    {
                        Thread.Sleep(sleepMs);
                        continue;
                    }

                    IntPtr dataPtr;
                    hr = renderClient.GetBuffer(available, out dataPtr);
                    if (hr == AudclntEDeviceInvalidated || hr != 0 || dataPtr == IntPtr.Zero)
                    {
                        disconnectReason = "耳机输出中断，已自动静音防外放。";
                        break;
                    }

                    float masterVol = _targetVolume;
                    int channels = mixInfo.Channels;
                    int framesToWrite = (int)available;

                    if (mixInfo.IsFloat32)
                    {
                        float[] outBuf = new float[framesToWrite * channels];
                        for (int f = 0; f < framesToWrite; f++)
                        {
                            if (renderedFramesTotal < leadInFrames)
                            {
                                renderedFramesTotal++;
                                continue;
                            }

                            if (finishedClip)
                            {
                                renderedFramesTotal++;
                                continue;
                            }

                            long activeFrame = renderedFramesTotal - leadInFrames;
                            float fadeGain = 1.0f;
                            if (fadeFrames > 0 && activeFrame < fadeFrames)
                            {
                                double ratio = (double)activeFrame / (double)fadeFrames;
                                // Gentle S-curve / quadratic ramp from 10% to 100%
                                fadeGain = (float)(0.10 + 0.90 * (ratio * ratio));
                            }

                            float gain = masterVol * fadeGain;
                            int srcOffset = playFrameCursor * channels;
                            int dstOffset = f * channels;
                            for (int c = 0; c < channels; c++)
                            {
                                float sample = resampled[srcOffset + c] * gain;
                                if (sample > 0.98f) sample = 0.98f;
                                else if (sample < -0.98f) sample = -0.98f;
                                outBuf[dstOffset + c] = sample;
                            }

                            playFrameCursor++;
                            if (playFrameCursor >= totalFrames)
                            {
                                if (loop)
                                {
                                    playFrameCursor = 0;
                                }
                                else
                                {
                                    finishedClip = true;
                                }
                            }
                            renderedFramesTotal++;
                        }
                        Marshal.Copy(outBuf, 0, dataPtr, outBuf.Length);
                    }
                    else
                    {
                        short[] outBuf = new short[framesToWrite * channels];
                        for (int f = 0; f < framesToWrite; f++)
                        {
                            if (renderedFramesTotal < leadInFrames || finishedClip)
                            {
                                renderedFramesTotal++;
                                continue;
                            }

                            long activeFrame = renderedFramesTotal - leadInFrames;
                            float fadeGain = 1.0f;
                            if (fadeFrames > 0 && activeFrame < fadeFrames)
                            {
                                double ratio = (double)activeFrame / (double)fadeFrames;
                                fadeGain = (float)(0.10 + 0.90 * (ratio * ratio));
                            }

                            float gain = masterVol * fadeGain;
                            int srcOffset = playFrameCursor * channels;
                            int dstOffset = f * channels;
                            for (int c = 0; c < channels; c++)
                            {
                                float sample = resampled[srcOffset + c] * gain;
                                if (sample > 0.98f) sample = 0.98f;
                                else if (sample < -0.98f) sample = -0.98f;
                                outBuf[dstOffset + c] = (short)(sample * 32767.0f);
                            }

                            playFrameCursor++;
                            if (playFrameCursor >= totalFrames)
                            {
                                if (loop)
                                {
                                    playFrameCursor = 0;
                                }
                                else
                                {
                                    finishedClip = true;
                                }
                            }
                            renderedFramesTotal++;
                        }
                        Marshal.Copy(outBuf, 0, dataPtr, outBuf.Length);
                    }

                    hr = renderClient.ReleaseBuffer(available, 0);
                    if (hr == AudclntEDeviceInvalidated || hr != 0)
                    {
                        disconnectReason = "耳机输出中断，已自动静音防外放。";
                        break;
                    }

                    if (finishedClip && !loop)
                    {
                        // Let tail drain briefly
                        Thread.Sleep(220);
                        break;
                    }

                    Thread.Sleep(sleepMs);
                }

                try
                {
                    audioClient.Stop();
                }
                catch
                {
                    // Ignore stop error if invalidated
                }
            }
            catch
            {
                if (!_stopRequested && disconnectReason == null)
                {
                    disconnectReason = "耳机音频通道异常，已停止播放防外放。";
                }
            }
            finally
            {
                if (mixFormatPtr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(mixFormatPtr);
                }
                ReleaseCom(renderClient);
                ReleaseCom(audioClient);
                ReleaseCom(device);
                ReleaseCom(enumerator);

                _isPlaying = false;

                if (!_stopRequested && !string.IsNullOrEmpty(disconnectReason))
                {
                    Action<string> callback = _onDeviceDisconnected;
                    if (callback != null)
                    {
                        try
                        {
                            callback(disconnectReason);
                        }
                        catch
                        {
                            // Ignore UI callback errors
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Synthesizes a soothing, warm multi-chord Rhodes/chime phrase designed for gentle waking on noise-canceling headphones.
        /// Loop length: 5.0 seconds.
        /// </summary>
        public static PcmAudioClip GenerateGentleChimeClip(int sampleRate)
        {
            int channels = 2;
            double durationSeconds = 5.0;
            int totalFrames = (int)(sampleRate * durationSeconds);
            float[] buffer = new float[totalFrames * channels];

            // Warm Cmaj9 -> Fmaj7 gentle pentatonic arpeggio notes:
            // (startSec, freqHz, noteDurationSec, amp, pan [-1..1])
            double[,] notes = new double[,]
            {
                // Phrase 1: Cmaj9 rising softly
                { 0.05, 523.25, 1.50, 0.24, -0.25 }, // C5
                { 0.30, 659.25, 1.45, 0.22,  0.10 }, // E5
                { 0.55, 783.99, 1.40, 0.20,  0.25 }, // G5
                { 0.80, 987.77, 1.50, 0.16, -0.10 }, // B5
                { 1.05, 1174.66, 1.65, 0.14, 0.20 }, // D6
                // Subtle warm bass pad under phrase 1
                { 0.05, 261.63, 2.00, 0.14,  0.00 }, // C4

                // Phrase 2: Fmaj9 gentle response
                { 2.35, 349.23, 2.10, 0.14,  0.00 }, // F4 pad
                { 2.35, 587.33, 1.50, 0.20,  0.20 }, // D5
                { 2.60, 698.46, 1.45, 0.21, -0.20 }, // F5
                { 2.85, 880.00, 1.50, 0.18,  0.15 }, // A5
                { 3.10, 1046.50, 1.65, 0.16, -0.15 }, // C6
                { 3.40, 783.99, 1.40, 0.15,  0.00 }  // G5 gentle resolve
            };

            int noteCount = notes.GetLength(0);
            for (int n = 0; n < noteCount; n++)
            {
                double startSec = notes[n, 0];
                double freq = notes[n, 1];
                double lenSec = notes[n, 2];
                double amp = notes[n, 3];
                double pan = notes[n, 4];

                int startFrame = (int)(startSec * sampleRate);
                int lenFrames = (int)(lenSec * sampleRate);
                int endFrame = Math.Min(totalFrames, startFrame + lenFrames);

                double leftGain = Math.Cos((pan + 1.0) * Math.PI * 0.25);
                double rightGain = Math.Sin((pan + 1.0) * Math.PI * 0.25);

                double attackSec = 0.035;
                double decayRate = 3.1 / lenSec;

                for (int f = startFrame; f < endFrame; f++)
                {
                    double t = (double)(f - startFrame) / sampleRate;
                    double env;
                    if (t < attackSec)
                    {
                        double a = t / attackSec;
                        env = a * a * (3.0 - 2.0 * a); // smoothstep attack, zero click
                    }
                    else
                    {
                        env = Math.Exp(-(t - attackSec) * decayRate);
                    }

                    // Smooth tail fade out near end of note
                    double remain = lenSec - t;
                    if (remain < 0.08)
                    {
                        env *= Math.Max(0.0, remain / 0.08);
                    }

                    // Soft warm bell/Rhodes timbre: fundamental + soft 2nd harmonic + faint 3rd
                    double phase = 2.0 * Math.PI * freq * t;
                    double harmonic2Env = Math.Exp(-t * 4.5);
                    double harmonic3Env = Math.Exp(-t * 7.0);
                    double sample = Math.Sin(phase)
                                  + 0.22 * harmonic2Env * Math.Sin(2.0 * phase)
                                  + 0.06 * harmonic3Env * Math.Sin(3.0 * phase);

                    double value = sample * env * amp;
                    int idx = f * channels;
                    buffer[idx] += (float)(value * leftGain);
                    buffer[idx + 1] += (float)(value * rightGain);
                }
            }

            // Soft limiter / normalize peak to 0.85
            float peak = 0.0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float abs = Math.Abs(buffer[i]);
                if (abs > peak) peak = abs;
            }
            if (peak > 0.85f)
            {
                float scale = 0.85f / peak;
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] *= scale;
                }
            }

            return new PcmAudioClip(buffer, sampleRate, channels);
        }

        public static PcmAudioClip DecodeAudioFile(string filePath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                error = "文件不存在";
                return null;
            }

            // Fast native parser for standard uncompressed .wav first
            if (string.Equals(Path.GetExtension(filePath), ".wav", StringComparison.OrdinalIgnoreCase))
            {
                PcmAudioClip wavClip = TryDecodeStandardWav(filePath);
                if (wavClip != null && wavClip.FrameCount > 0)
                {
                    return wavClip;
                }
            }

            // General Windows Media Foundation decoder (.mp3, .wav, .m4a, .wma, .aac, etc.)
            return DecodeWithMediaFoundation(filePath, out error);
        }

        private static PcmAudioClip TryDecodeStandardWav(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 44) return null;
                    string riff = Encoding.ASCII.GetString(br.ReadBytes(4));
                    br.ReadUInt32();
                    string wave = Encoding.ASCII.GetString(br.ReadBytes(4));
                    if (riff != "RIFF" || wave != "WAVE") return null;

                    ushort audioFormat = 0;
                    ushort channels = 0;
                    int sampleRate = 0;
                    ushort bitsPerSample = 0;
                    byte[] dataBytes = null;

                    while (fs.Position + 8 <= fs.Length)
                    {
                        string chunkId = Encoding.ASCII.GetString(br.ReadBytes(4));
                        uint chunkSize = br.ReadUInt32();
                        long nextPos = fs.Position + chunkSize + (chunkSize % 2);
                        if (nextPos > fs.Length) nextPos = fs.Length;

                        if (chunkId == "fmt " && chunkSize >= 16)
                        {
                            audioFormat = br.ReadUInt16();
                            channels = br.ReadUInt16();
                            sampleRate = (int)br.ReadUInt32();
                            br.ReadUInt32(); // byteRate
                            br.ReadUInt16(); // blockAlign
                            bitsPerSample = br.ReadUInt16();
                        }
                        else if (chunkId == "data" && chunkSize > 0)
                        {
                            int toRead = (int)Math.Min(chunkSize, (uint)(fs.Length - fs.Position));
                            // Cap at ~60MB decoded data to keep memory safe
                            toRead = Math.Min(toRead, 60 * 1024 * 1024);
                            dataBytes = br.ReadBytes(toRead);
                        }

                        fs.Position = nextPos;
                    }

                    if (dataBytes == null || channels == 0 || sampleRate <= 0) return null;

                    if (audioFormat == 1 && bitsPerSample == 16)
                    {
                        int sampleCount = dataBytes.Length / 2;
                        float[] samples = new float[sampleCount];
                        for (int i = 0; i < sampleCount; i++)
                        {
                            short s = BitConverter.ToInt16(dataBytes, i * 2);
                            samples[i] = s / 32768.0f;
                        }
                        return new PcmAudioClip(samples, sampleRate, channels);
                    }
                    else if (audioFormat == 1 && bitsPerSample == 24)
                    {
                        int sampleCount = dataBytes.Length / 3;
                        float[] samples = new float[sampleCount];
                        for (int i = 0; i < sampleCount; i++)
                        {
                            int b0 = dataBytes[i * 3];
                            int b1 = dataBytes[i * 3 + 1];
                            int b2 = (sbyte)dataBytes[i * 3 + 2];
                            int val = (b2 << 16) | (b1 << 8) | b0;
                            samples[i] = val / 8388608.0f;
                        }
                        return new PcmAudioClip(samples, sampleRate, channels);
                    }
                    else if (audioFormat == 3 && bitsPerSample == 32)
                    {
                        int sampleCount = dataBytes.Length / 4;
                        float[] samples = new float[sampleCount];
                        Buffer.BlockCopy(dataBytes, 0, samples, 0, sampleCount * 4);
                        return new PcmAudioClip(samples, sampleRate, channels);
                    }
                    else if (audioFormat == 1 && bitsPerSample == 8)
                    {
                        int sampleCount = dataBytes.Length;
                        float[] samples = new float[sampleCount];
                        for (int i = 0; i < sampleCount; i++)
                        {
                            samples[i] = (dataBytes[i] - 128) / 128.0f;
                        }
                        return new PcmAudioClip(samples, sampleRate, channels);
                    }
                }
            }
            catch
            {
                // Fall back to Media Foundation
            }
            return null;
        }

        private static PcmAudioClip DecodeWithMediaFoundation(string filePath, out string error)
        {
            error = null;
            bool mfStarted = false;
            IMFSourceReader reader = null;
            IMFAttributes partialType = null;
            IMFAttributes currentType = null;
            IntPtr waveFmtPtr = IntPtr.Zero;

            try
            {
                int hr = MFStartup(MfVersion, MfStartupLite);
                if (hr != 0)
                {
                    error = "Media Foundation 启动失败";
                    return null;
                }
                mfStarted = true;

                hr = MFCreateSourceReaderFromURL(filePath, IntPtr.Zero, out reader);
                if (hr != 0 || reader == null)
                {
                    error = "无法打开音频文件";
                    return null;
                }

                // Select only first audio stream
                reader.SetStreamSelection(MfSourceReaderAllStreams, false);
                hr = reader.SetStreamSelection(MfSourceReaderFirstAudioStream, true);
                if (hr != 0)
                {
                    error = "文件中未找到音频轨";
                    return null;
                }

                // Request uncompressed PCM 16-bit output from Media Foundation
                hr = MFCreateMediaType(out partialType);
                if (hr != 0 || partialType == null)
                {
                    error = "创建音频解码类型失败";
                    return null;
                }

                Guid majorAudio = MfMediaTypeAudio;
                Guid subPcm = MfAudioFormatPcm;
                partialType.SetGUID(ref MfMtMajorType, ref majorAudio);
                partialType.SetGUID(ref MfMtSubtype, ref subPcm);
                partialType.SetUINT32(ref MfMtAudioBitsPerSample, 16);

                hr = reader.SetCurrentMediaType(MfSourceReaderFirstAudioStream, IntPtr.Zero, partialType);
                if (hr != 0)
                {
                    error = "不支持解码此音频格式";
                    return null;
                }

                hr = reader.GetCurrentMediaType(MfSourceReaderFirstAudioStream, out currentType);
                if (hr != 0 || currentType == null)
                {
                    error = "无法读取解码输出格式";
                    return null;
                }

                uint cbFormat;
                hr = MFCreateWaveFormatExFromMFMediaType(currentType, out waveFmtPtr, out cbFormat, 0);
                if (hr != 0 || waveFmtPtr == IntPtr.Zero)
                {
                    error = "无法获取音频采样参数";
                    return null;
                }

                WaveFormatInfo fmt = ParseWaveFormat(waveFmtPtr);
                if (fmt.SampleRate <= 0 || fmt.Channels <= 0)
                {
                    error = "无效的音频采样率或声道数";
                    return null;
                }

                // Cap decode at 120 seconds (max ring duration) to keep memory small
                int maxSamples = fmt.SampleRate * fmt.Channels * 120;
                List<float> allSamples = new List<float>(fmt.SampleRate * fmt.Channels * 10);

                while (allSamples.Count < maxSamples)
                {
                    uint actualStream;
                    uint streamFlags;
                    long timestamp;
                    IMFSample sample = null;

                    hr = reader.ReadSample(
                        MfSourceReaderFirstAudioStream,
                        0,
                        out actualStream,
                        out streamFlags,
                        out timestamp,
                        out sample);

                    if (hr != 0) break;

                    if (sample != null)
                    {
                        IMFMediaBuffer mediaBuffer = null;
                        try
                        {
                            if (sample.ConvertToContiguousBuffer(out mediaBuffer) == 0 && mediaBuffer != null)
                            {
                                IntPtr rawPtr;
                                uint maxLen;
                                uint curLen;
                                if (mediaBuffer.Lock(out rawPtr, out maxLen, out curLen) == 0 && rawPtr != IntPtr.Zero && curLen > 0)
                                {
                                    try
                                    {
                                        if (fmt.IsFloat32)
                                        {
                                            int count = (int)(curLen / 4);
                                            float[] chunk = new float[count];
                                            Marshal.Copy(rawPtr, chunk, 0, count);
                                            for (int i = 0; i < count && allSamples.Count < maxSamples; i++)
                                            {
                                                allSamples.Add(chunk[i]);
                                            }
                                        }
                                        else
                                        {
                                            int count = (int)(curLen / 2);
                                            short[] chunk = new short[count];
                                            Marshal.Copy(rawPtr, chunk, 0, count);
                                            for (int i = 0; i < count && allSamples.Count < maxSamples; i++)
                                            {
                                                allSamples.Add(chunk[i] / 32768.0f);
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        mediaBuffer.Unlock();
                                    }
                                }
                            }
                        }
                        finally
                        {
                            ReleaseCom(mediaBuffer);
                            ReleaseCom(sample);
                        }
                    }

                    if ((streamFlags & MfSourceReaderFlagEndOfStream) != 0)
                    {
                        break;
                    }
                }

                if (allSamples.Count == 0)
                {
                    error = "音频文件为空";
                    return null;
                }

                return new PcmAudioClip(allSamples.ToArray(), fmt.SampleRate, fmt.Channels);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
            finally
            {
                if (waveFmtPtr != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(waveFmtPtr);
                }
                ReleaseCom(currentType);
                ReleaseCom(partialType);
                ReleaseCom(reader);
                if (mfStarted)
                {
                    try { MFShutdown(); } catch { }
                }
            }
        }

        private static float[] ResampleToMixFormat(PcmAudioClip src, int dstRate, int dstChannels)
        {
            int srcFrames = src.FrameCount;
            int srcChannels = src.Channels;
            int srcRate = src.SampleRate;
            float[] srcData = src.InterleavedSamples;

            if (srcFrames <= 0) return new float[0];

            int dstFrames = (srcRate == dstRate)
                ? srcFrames
                : Math.Max(1, (int)Math.Round((double)srcFrames * dstRate / srcRate));

            float[] dst = new float[dstFrames * dstChannels];
            double step = (double)srcRate / (double)dstRate;

            for (int f = 0; f < dstFrames; f++)
            {
                double srcPos = f * step;
                int idx0 = (int)srcPos;
                if (idx0 >= srcFrames) idx0 = srcFrames - 1;
                int idx1 = idx0 + 1 < srcFrames ? idx0 + 1 : idx0;
                float frac = (float)(srcPos - idx0);

                // Extract left/right from source frame
                float left;
                float right;
                if (srcChannels == 1)
                {
                    float s0 = srcData[idx0];
                    float s1 = srcData[idx1];
                    left = s0 + (s1 - s0) * frac;
                    right = left;
                }
                else
                {
                    float l0 = srcData[idx0 * srcChannels];
                    float l1 = srcData[idx1 * srcChannels];
                    float r0 = srcData[idx0 * srcChannels + 1];
                    float r1 = srcData[idx1 * srcChannels + 1];
                    left = l0 + (l1 - l0) * frac;
                    right = r0 + (r1 - r0) * frac;
                }

                int dstOffset = f * dstChannels;
                if (dstChannels == 1)
                {
                    dst[dstOffset] = 0.5f * (left + right);
                }
                else
                {
                    dst[dstOffset] = left;
                    dst[dstOffset + 1] = right;
                    for (int c = 2; c < dstChannels; c++)
                    {
                        dst[dstOffset + c] = 0.0f;
                    }
                }
            }

            return dst;
        }

        private static bool IsHeadphoneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return name.IndexOf("耳机", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("耳麦", StringComparison.OrdinalIgnoreCase) >= 0
                || lower.IndexOf("headphone", StringComparison.Ordinal) >= 0
                || lower.IndexOf("headset", StringComparison.Ordinal) >= 0
                || lower.IndexOf("earphone", StringComparison.Ordinal) >= 0
                || lower.IndexOf("earbud", StringComparison.Ordinal) >= 0
                || lower.IndexOf("airpods", StringComparison.Ordinal) >= 0
                || lower.IndexOf("wh-1000", StringComparison.Ordinal) >= 0
                || lower.IndexOf("wf-1000", StringComparison.Ordinal) >= 0
                || lower.IndexOf("buds", StringComparison.Ordinal) >= 0;
        }

        private static bool IsHandsFreeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return lower.IndexOf("hands-free", StringComparison.Ordinal) >= 0
                || lower.IndexOf("handsfree", StringComparison.Ordinal) >= 0
                || name.IndexOf("免提", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static IMMDeviceEnumerator CreateDeviceEnumerator()
        {
            Type type = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (type == null) return null;
            return (IMMDeviceEnumerator)Activator.CreateInstance(type);
        }

        private static string GetDeviceFriendlyName(IMMDevice device)
        {
            IPropertyStore store = null;
            PROPVARIANT pv = new PROPVARIANT();
            try
            {
                if (device.OpenPropertyStore(StgmRead, out store) != 0 || store == null) return null;
                PROPERTYKEY key = PkeyDeviceFriendlyName;
                if (store.GetValue(ref key, out pv) != 0) return null;
                if (pv.vt == VtLpwstr && pv.ptrVal != IntPtr.Zero)
                {
                    return Marshal.PtrToStringUni(pv.ptrVal);
                }
            }
            catch
            {
                // Ignore property read errors
            }
            finally
            {
                try { PropVariantClear(ref pv); } catch { }
                ReleaseCom(store);
            }
            return null;
        }

        private static uint GetDeviceFormFactor(IMMDevice device)
        {
            IPropertyStore store = null;
            PROPVARIANT pv = new PROPVARIANT();
            try
            {
                if (device.OpenPropertyStore(StgmRead, out store) != 0 || store == null) return 0;
                PROPERTYKEY key = PkeyAudioEndpointFormFactor;
                if (store.GetValue(ref key, out pv) != 0) return 0;
                if (pv.vt == VtUi4)
                {
                    return (uint)(pv.ptrVal.ToInt64() & 0xFFFFFFFFL);
                }
            }
            catch
            {
                // Ignore
            }
            finally
            {
                try { PropVariantClear(ref pv); } catch { }
                ReleaseCom(store);
            }
            return 0;
        }

        private static WaveFormatInfo ParseWaveFormat(IntPtr ptr)
        {
            WaveFormatInfo info = new WaveFormatInfo();
            ushort formatTag = (ushort)Marshal.ReadInt16(ptr, 0);
            info.Channels = (ushort)Marshal.ReadInt16(ptr, 2);
            info.SampleRate = Marshal.ReadInt32(ptr, 4);
            info.BlockAlign = (ushort)Marshal.ReadInt16(ptr, 12);
            info.BitsPerSample = (ushort)Marshal.ReadInt16(ptr, 14);

            if (formatTag == WaveFormatIeeeFloat && info.BitsPerSample == 32)
            {
                info.IsFloat32 = true;
            }
            else if (formatTag == WaveFormatPcm && info.BitsPerSample == 16)
            {
                info.IsPcm16 = true;
            }
            else if (formatTag == WaveFormatExtensible)
            {
                ushort cbSize = (ushort)Marshal.ReadInt16(ptr, 16);
                if (cbSize >= 22)
                {
                    byte[] guidBytes = new byte[16];
                    Marshal.Copy(new IntPtr(ptr.ToInt64() + 24), guidBytes, 0, 16);
                    Guid subFormat = new Guid(guidBytes);
                    if (subFormat == KsDataFormatSubtypeIeeeFloat && info.BitsPerSample == 32)
                    {
                        info.IsFloat32 = true;
                    }
                    else if (subFormat == KsDataFormatSubtypePcm && info.BitsPerSample == 16)
                    {
                        info.IsPcm16 = true;
                    }
                }
            }

            return info;
        }

        private static void ZeroMemory(IntPtr ptr, int byteCount)
        {
            if (byteCount <= 0) return;
            byte[] zeros = new byte[byteCount];
            Marshal.Copy(zeros, 0, ptr, byteCount);
        }

        private static void ReleaseCom(object obj)
        {
            if (obj != null && Marshal.IsComObject(obj))
            {
                try
                {
                    Marshal.ReleaseComObject(obj);
                }
                catch
                {
                    // Ignore release errors
                }
            }
        }

        #region Native Core Audio & Media Foundation Interop

        private const int DeviceStateActive = 1;
        private const int StgmRead = 0;
        private const int ClsCtxAll = 23;
        private const int AudioClientShareModeShared = 0;
        private const int AudclntEDeviceInvalidated = unchecked((int)0x88890004);
        private const uint EndpointFormFactorHeadphones = 3;
        private const uint EndpointFormFactorHeadset = 5;
        private const ushort VtUi4 = 19;
        private const ushort VtLpwstr = 31;

        private const ushort WaveFormatPcm = 1;
        private const ushort WaveFormatIeeeFloat = 3;
        private const ushort WaveFormatExtensible = 0xFFFE;

        private static readonly Guid KsDataFormatSubtypePcm = new Guid("00000001-0000-0010-8000-00AA00389B71");
        private static readonly Guid KsDataFormatSubtypeIeeeFloat = new Guid("00000003-0000-0010-8000-00AA00389B71");

        private static readonly PROPERTYKEY PkeyDeviceFriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14
        };

        private static readonly PROPERTYKEY PkeyAudioEndpointFormFactor = new PROPERTYKEY
        {
            fmtid = new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"),
            pid = 0
        };

        private const uint MfVersion = 0x00020070;
        private const uint MfStartupLite = 1;
        private const uint MfSourceReaderAllStreams = 0xFFFFFFFE;
        private const uint MfSourceReaderFirstAudioStream = 0xFFFFFFFD;
        private const uint MfSourceReaderFlagEndOfStream = 0x00000002;

        private static Guid MfMtMajorType = new Guid("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");
        private static Guid MfMtSubtype = new Guid("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");
        private static Guid MfMtAudioBitsPerSample = new Guid("F2DEB57F-40FA-4764-AA33-ED4F2D1FF669");
        private static readonly Guid MfMediaTypeAudio = new Guid("73647561-0000-0010-8000-00AA00389B71");
        private static readonly Guid MfAudioFormatPcm = new Guid("00000001-0000-0010-8000-00AA00389B71");

        private struct WaveFormatInfo
        {
            public int SampleRate;
            public int Channels;
            public int BitsPerSample;
            public int BlockAlign;
            public bool IsFloat32;
            public bool IsPcm16;
        }

        private enum EDataFlow
        {
            eRender = 0,
            eCapture = 1,
            eAll = 2
        }

        private enum ERole
        {
            eConsole = 0,
            eMultimedia = 1,
            eCommunications = 2
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPVARIANT
        {
            public ushort vt;
            public ushort wReserved1;
            public ushort wReserved2;
            public ushort wReserved3;
            public IntPtr ptrVal;
            public IntPtr extraVal;
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PROPVARIANT pvar);

        [DllImport("mfplat.dll")]
        private static extern int MFStartup(uint version, uint dwFlags);

        [DllImport("mfplat.dll")]
        private static extern int MFShutdown();

        [DllImport("mfplat.dll")]
        private static extern int MFCreateMediaType(out IMFAttributes ppMFType);

        [DllImport("mfplat.dll")]
        private static extern int MFCreateWaveFormatExFromMFMediaType(
            IMFAttributes pMFType,
            out IntPtr ppWF,
            out uint pcbSize,
            uint flags);

        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
        private static extern int MFCreateSourceReaderFromURL(
            string pwszURL,
            IntPtr pAttributes,
            out IMFSourceReader ppSourceReader);

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);

            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);

            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(
                ref Guid iid,
                int dwClsCtx,
                IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

            [PreserveSig]
            int GetState(out int pdwState);
        }

        [ComImport]
        [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig]
            int GetCount(out uint cProps);

            [PreserveSig]
            int GetAt(uint iProp, out PROPERTYKEY pkey);

            [PreserveSig]
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);

            [PreserveSig]
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);

            [PreserveSig]
            int Commit();
        }

        [ComImport]
        [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig]
            int Initialize(
                int shareMode,
                uint streamFlags,
                long hnsBufferDuration,
                long hnsPeriodicity,
                IntPtr pFormat,
                IntPtr audioSessionGuid);

            [PreserveSig]
            int GetBufferSize(out uint pNumBufferFrames);

            [PreserveSig]
            int GetStreamLatency(out long phnsLatency);

            [PreserveSig]
            int GetCurrentPadding(out uint pNumPaddingFrames);

            [PreserveSig]
            int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);

            [PreserveSig]
            int GetMixFormat(out IntPtr ppDeviceFormat);

            [PreserveSig]
            int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);

            [PreserveSig]
            int Start();

            [PreserveSig]
            int Stop();

            [PreserveSig]
            int Reset();

            [PreserveSig]
            int SetEventHandle(IntPtr eventHandle);

            [PreserveSig]
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport]
        [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioRenderClient
        {
            [PreserveSig]
            int GetBuffer(uint numFramesRequested, out IntPtr ppData);

            [PreserveSig]
            int ReleaseBuffer(uint numFramesWritten, uint dwFlags);
        }

        [ComImport]
        [Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFAttributes
        {
            [PreserveSig] int GetItem(ref Guid guidKey, IntPtr pValue);
            [PreserveSig] int GetItemType(ref Guid guidKey, out int pType);
            [PreserveSig] int CompareItem(ref Guid guidKey, IntPtr value, out bool pbResult);
            [PreserveSig] int Compare(IMFAttributes pTheirs, int matchType, out bool pbResult);
            [PreserveSig] int GetUINT32(ref Guid guidKey, out uint punValue);
            [PreserveSig] int GetUINT64(ref Guid guidKey, out ulong punValue);
            [PreserveSig] int GetDouble(ref Guid guidKey, out double pfValue);
            [PreserveSig] int GetGUID(ref Guid guidKey, out Guid pguidValue);
            [PreserveSig] int GetStringLength(ref Guid guidKey, out uint pcchLength);
            [PreserveSig] int GetString(ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, out uint pcchLength);
            [PreserveSig] int GetAllocatedString(ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
            [PreserveSig] int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
            [PreserveSig] int GetBlob(ref Guid guidKey, [Out] byte[] pBuf, uint cbBufSize, out uint pcbBlobSize);
            [PreserveSig] int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            [PreserveSig] int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int SetItem(ref Guid guidKey, IntPtr value);
            [PreserveSig] int DeleteItem(ref Guid guidKey);
            [PreserveSig] int DeleteAllItems();
            [PreserveSig] int SetUINT32(ref Guid guidKey, uint unValue);
            [PreserveSig] int SetUINT64(ref Guid guidKey, ulong unValue);
            [PreserveSig] int SetDouble(ref Guid guidKey, double fValue);
            [PreserveSig] int SetGUID(ref Guid guidKey, ref Guid guidValue);
            [PreserveSig] int SetString(ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            [PreserveSig] int SetBlob(ref Guid guidKey, [In] byte[] pBuf, uint cbBufSize);
            [PreserveSig] int SetUnknown(ref Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
            [PreserveSig] int LockStore();
            [PreserveSig] int UnlockStore();
            [PreserveSig] int GetCount(out uint pcItems);
            [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            [PreserveSig] int CopyAllItems(IMFAttributes pDest);
        }

        [ComImport]
        [Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSample : IMFAttributes
        {
            [PreserveSig] new int GetItem(ref Guid guidKey, IntPtr pValue);
            [PreserveSig] new int GetItemType(ref Guid guidKey, out int pType);
            [PreserveSig] new int CompareItem(ref Guid guidKey, IntPtr value, out bool pbResult);
            [PreserveSig] new int Compare(IMFAttributes pTheirs, int matchType, out bool pbResult);
            [PreserveSig] new int GetUINT32(ref Guid guidKey, out uint punValue);
            [PreserveSig] new int GetUINT64(ref Guid guidKey, out ulong punValue);
            [PreserveSig] new int GetDouble(ref Guid guidKey, out double pfValue);
            [PreserveSig] new int GetGUID(ref Guid guidKey, out Guid pguidValue);
            [PreserveSig] new int GetStringLength(ref Guid guidKey, out uint pcchLength);
            [PreserveSig] new int GetString(ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, out uint pcchLength);
            [PreserveSig] new int GetAllocatedString(ref Guid guidKey, out IntPtr ppwszValue, out uint pcchLength);
            [PreserveSig] new int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
            [PreserveSig] new int GetBlob(ref Guid guidKey, [Out] byte[] pBuf, uint cbBufSize, out uint pcbBlobSize);
            [PreserveSig] new int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            [PreserveSig] new int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
            [PreserveSig] new int SetItem(ref Guid guidKey, IntPtr value);
            [PreserveSig] new int DeleteItem(ref Guid guidKey);
            [PreserveSig] new int DeleteAllItems();
            [PreserveSig] new int SetUINT32(ref Guid guidKey, uint unValue);
            [PreserveSig] new int SetUINT64(ref Guid guidKey, ulong unValue);
            [PreserveSig] new int SetDouble(ref Guid guidKey, double fValue);
            [PreserveSig] new int SetGUID(ref Guid guidKey, ref Guid guidValue);
            [PreserveSig] new int SetString(ref Guid guidKey, [MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            [PreserveSig] new int SetBlob(ref Guid guidKey, [In] byte[] pBuf, uint cbBufSize);
            [PreserveSig] new int SetUnknown(ref Guid guidKey, [MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
            [PreserveSig] new int LockStore();
            [PreserveSig] new int UnlockStore();
            [PreserveSig] new int GetCount(out uint pcItems);
            [PreserveSig] new int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            [PreserveSig] new int CopyAllItems(IMFAttributes pDest);

            [PreserveSig] int GetSampleFlags(out uint pdwSampleFlags);
            [PreserveSig] int SetSampleFlags(uint dwSampleFlags);
            [PreserveSig] int GetSampleTime(out long phnsSampleTime);
            [PreserveSig] int SetSampleTime(long hnsSampleTime);
            [PreserveSig] int GetSampleDuration(out long phnsSampleDuration);
            [PreserveSig] int SetSampleDuration(long hnsSampleDuration);
            [PreserveSig] int GetBufferCount(out uint pdwBufferCount);
            [PreserveSig] int GetBufferByIndex(uint dwIndex, out IMFMediaBuffer ppBuffer);
            [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
        }

        [ComImport]
        [Guid("045FA593-8799-42B8-BC8D-8968C6453507")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFMediaBuffer
        {
            [PreserveSig] int Lock(out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);
            [PreserveSig] int Unlock();
            [PreserveSig] int GetCurrentLength(out uint pcbCurrentLength);
            [PreserveSig] int SetCurrentLength(uint cbCurrentLength);
            [PreserveSig] int GetMaxLength(out uint pcbMaxLength);
        }

        [ComImport]
        [Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSourceReader
        {
            [PreserveSig]
            int GetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] out bool pfSelected);

            [PreserveSig]
            int SetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] bool fSelected);

            [PreserveSig]
            int GetNativeMediaType(uint dwStreamIndex, uint dwMediaTypeIndex, out IMFAttributes ppMediaType);

            [PreserveSig]
            int GetCurrentMediaType(uint dwStreamIndex, out IMFAttributes ppMediaType);

            [PreserveSig]
            int SetCurrentMediaType(uint dwStreamIndex, IntPtr pdwReserved, IMFAttributes pMediaType);

            [PreserveSig]
            int SetCurrentPosition(ref Guid guidTimeFormat, IntPtr varPosition);

            [PreserveSig]
            int ReadSample(
                uint dwStreamIndex,
                uint dwControlFlags,
                out uint pdwActualStreamIndex,
                out uint pdwStreamFlags,
                out long pllTimestamp,
                out IMFSample ppSample);

            [PreserveSig]
            int Flush(uint dwStreamIndex);

            [PreserveSig]
            int GetServiceForStream(uint dwStreamIndex, ref Guid guidService, ref Guid riid, out IntPtr ppvObject);

            [PreserveSig]
            int GetPresentationAttribute(uint dwStreamIndex, ref Guid guidAttribute, IntPtr pvarAttribute);
        }

        #endregion
    }
}
