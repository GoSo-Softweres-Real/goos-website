using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace GoOSConsoleApp;

public sealed class VoiceChatManager : IDisposable
{
    public const int Port = 50555;
    private const int SampleRate = 16000;
    private const int FrameBytes = 640; // 20 ms, 16-bit mono PCM
    private const uint WAVE_MAPPER = 0xFFFFFFFF;
    private const uint CALLBACK_FUNCTION = 0x00030000;
    private const uint WIM_DATA = 0x03C0;
    private const uint WOM_DONE = 0x03BD;
    private const int InBufs = 4;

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

    private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);
    private delegate void WaveOutProc(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [DllImport("winmm.dll")] private static extern int waveInOpen(out IntPtr hwi, uint uDeviceID, ref WAVEFORMATEX lpFormat, WaveInProc dwCallback, IntPtr dwInstance, uint dwFlags);
    [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInStop(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveInClose(IntPtr hwi);
    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hwo, uint uDeviceID, ref WAVEFORMATEX lpFormat, WaveOutProc dwCallback, IntPtr dwInstance, uint dwFlags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hwo, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hwo);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hwo);

    private WAVEFORMATEX _fmt;
    private WaveInProc? _inProc;
    private WaveOutProc? _outProc;
    private IntPtr _hwi = IntPtr.Zero;
    private IntPtr _hwo = IntPtr.Zero;
    private readonly IntPtr[] _inHdrPtrs = new IntPtr[InBufs];
    private readonly GCHandle[] _inBufPins = new GCHandle[InBufs];
    private UdpClient? _udp;
    private IPEndPoint _target = new(IPAddress.Broadcast, Port);
    private Thread? _rx;
    private volatile bool _running;
    private int _pendingOut;
    private int _packetsSent;
    private int _packetsRecv;
    public volatile bool Muted;
    public volatile bool Transmitting = true;
    public double LastLevel;
    public double LastRxLevel;
    public string LastError = "";

    public bool IsRunning => _running;
    public bool MicActive => _hwi != IntPtr.Zero;
    public bool SpeakerActive => _hwo != IntPtr.Zero;

    public string StatusText
    {
        get
        {
            if (_running)
                return "CHANNEL ACTIVE - UDP " + Port + " - mic " + (MicActive ? "on" : "off") + " - speaker " + (SpeakerActive ? "on" : "off") + " - " + (Muted ? "MUTED" : "live") + " - TX " + _packetsSent + " / RX " + _packetsRecv;
            if (MicActive) return "MIC ACTIVE (not in channel)";
            return "OFF";
        }
    }

    public bool Start(string? peerIp)
    {
        try
        {
            Stop();
            LastError = "";
            _fmt = new WAVEFORMATEX
            {
                wFormatTag = 1,
                nChannels = 1,
                nSamplesPerSec = SampleRate,
                nAvgBytesPerSec = SampleRate * 2,
                nBlockAlign = 2,
                wBitsPerSample = 16,
                cbSize = 0
            };
            IPAddress? peer = null;
            if (!string.IsNullOrWhiteSpace(peerIp))
            {
                if (!IPAddress.TryParse(peerIp.Trim(), out peer) || peer.AddressFamily != AddressFamily.InterNetwork)
                {
                    LastError = "Invalid peer IP address.";
                    return false;
                }
            }
            StartMic();
            StartSpeaker();
            if (_hwi == IntPtr.Zero && _hwo == IntPtr.Zero)
            {
                if (string.IsNullOrEmpty(LastError)) LastError = "No microphone and no speaker found.";
                Stop();
                return false;
            }
            _target = peer != null ? new IPEndPoint(peer, Port) : new IPEndPoint(IPAddress.Broadcast, Port);
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.EnableBroadcast = true;
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            _running = true;
            _rx = new Thread(ReceiveLoop) { IsBackground = true, Name = "GoOS Voice RX" };
            _rx.Start();
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Stop();
            return false;
        }
    }

    private void StartMic()
    {
        try
        {
            _inProc = OnWaveIn;
            int r = waveInOpen(out _hwi, WAVE_MAPPER, ref _fmt, _inProc, IntPtr.Zero, CALLBACK_FUNCTION);
            if (r != 0) { _hwi = IntPtr.Zero; LastError += "waveInOpen failed (" + r + "). "; return; }
            int hdrSize = Marshal.SizeOf<WAVEHDR>();
            for (int i = 0; i < InBufs; i++)
            {
                var buf = new byte[FrameBytes];
                _inBufPins[i] = GCHandle.Alloc(buf, GCHandleType.Pinned);
                _inHdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                var h = new WAVEHDR { lpData = _inBufPins[i].AddrOfPinnedObject(), dwBufferLength = FrameBytes };
                Marshal.StructureToPtr(h, _inHdrPtrs[i], false);
                waveInPrepareHeader(_hwi, _inHdrPtrs[i], (uint)hdrSize);
                waveInAddBuffer(_hwi, _inHdrPtrs[i], (uint)hdrSize);
            }
            waveInStart(_hwi);
        }
        catch (Exception ex)
        {
            LastError += "Mic: " + ex.Message + ". ";
            var h = _hwi; _hwi = IntPtr.Zero;
            try { if (h != IntPtr.Zero) waveInClose(h); } catch { }
        }
    }

    private void OnWaveIn(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (uMsg != WIM_DATA) return;
        try
        {
            int idx = -1;
            for (int i = 0; i < InBufs; i++) if (_inHdrPtrs[i] == dwParam1) { idx = i; break; }
            if (idx < 0) return;
            var h = Marshal.PtrToStructure<WAVEHDR>(dwParam1);
            if (h.dwBytesRecorded > 0 && h.lpData != IntPtr.Zero)
            {
                int n = (int)Math.Min(h.dwBytesRecorded, (uint)FrameBytes);
                var data = new byte[n];
                Marshal.Copy(h.lpData, data, 0, n);
                double sum = 0;
                for (int i = 0; i + 1 < n; i += 2) { short s = (short)(data[i] | (data[i + 1] << 8)); sum += (double)s * s; }
                LastLevel = Math.Sqrt(sum / Math.Max(1, n / 2)) / 32768.0;
                var udp = _udp;
                if (_running && Transmitting && !Muted && n == FrameBytes && udp != null)
                {
                    var pkt = new byte[FrameBytes + 4];
                    pkt[0] = (byte)'G'; pkt[1] = (byte)'O'; pkt[2] = (byte)'S'; pkt[3] = (byte)'V';
                    Buffer.BlockCopy(data, 0, pkt, 4, FrameBytes);
                    try { udp.Send(pkt, pkt.Length, _target); Interlocked.Increment(ref _packetsSent); } catch { }
                }
            }
            var hdr = dwParam1;
            if (_hwi != IntPtr.Zero)
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { if (_hwi != IntPtr.Zero) waveInAddBuffer(_hwi, hdr, (uint)Marshal.SizeOf<WAVEHDR>()); } catch { }
                });
        }
        catch { }
    }

    private void StartSpeaker()
    {
        try
        {
            _outProc = OnWaveOut;
            int r = waveOutOpen(out _hwo, WAVE_MAPPER, ref _fmt, _outProc, IntPtr.Zero, CALLBACK_FUNCTION);
            if (r != 0) { _hwo = IntPtr.Zero; LastError += "waveOutOpen failed (" + r + "). "; }
        }
        catch (Exception ex)
        {
            LastError += "Speaker: " + ex.Message + ". ";
            _hwo = IntPtr.Zero;
        }
    }

    private void PlayFrame(byte[] pcm)
    {
        var hwo = _hwo;
        if (hwo == IntPtr.Zero) return;
        if (Interlocked.Increment(ref _pendingOut) > 10) { Interlocked.Decrement(ref _pendingOut); return; }
        try
        {
            int hdrSize = Marshal.SizeOf<WAVEHDR>();
            IntPtr dataPtr = Marshal.AllocHGlobal(pcm.Length);
            Marshal.Copy(pcm, 0, dataPtr, pcm.Length);
            IntPtr hdrPtr = Marshal.AllocHGlobal(hdrSize);
            var h = new WAVEHDR { lpData = dataPtr, dwBufferLength = (uint)pcm.Length };
            Marshal.StructureToPtr(h, hdrPtr, false);
            if (waveOutPrepareHeader(hwo, hdrPtr, (uint)hdrSize) != 0 || waveOutWrite(hwo, hdrPtr, (uint)hdrSize) != 0)
            {
                try { waveOutUnprepareHeader(hwo, hdrPtr, (uint)hdrSize); } catch { }
                Marshal.FreeHGlobal(hdrPtr);
                Marshal.FreeHGlobal(dataPtr);
                Interlocked.Decrement(ref _pendingOut);
            }
        }
        catch { Interlocked.Decrement(ref _pendingOut); }
    }

    private void OnWaveOut(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (uMsg != WOM_DONE) return;
        try
        {
            var h = Marshal.PtrToStructure<WAVEHDR>(dwParam1);
            try { waveOutUnprepareHeader(hwo, dwParam1, (uint)Marshal.SizeOf<WAVEHDR>()); } catch { }
            if (h.lpData != IntPtr.Zero) Marshal.FreeHGlobal(h.lpData);
            Marshal.FreeHGlobal(dwParam1);
            Interlocked.Decrement(ref _pendingOut);
        }
        catch { }
    }

    private void ReceiveLoop()
    {
        while (_running)
        {
            var u = _udp;
            if (u == null) break;
            try
            {
                var remote = new IPEndPoint(IPAddress.Any, 0);
                var data = u.Receive(ref remote);
                if (data.Length != FrameBytes + 4) continue;
                if (data[0] != (byte)'G' || data[1] != (byte)'O' || data[2] != (byte)'S' || data[3] != (byte)'V') continue;
                if (IsLocalAddress(remote.Address)) continue;
                Interlocked.Increment(ref _packetsRecv);
                double sum = 0;
                for (int i = 4; i + 1 < data.Length; i += 2) { short s = (short)(data[i] | (data[i + 1] << 8)); sum += (double)s * s; }
                LastRxLevel = Math.Sqrt(sum / (FrameBytes / 2)) / 32768.0;
                var pcm = new byte[FrameBytes];
                Buffer.BlockCopy(data, 4, pcm, 0, FrameBytes);
                PlayFrame(pcm);
            }
            catch (SocketException) { if (!_running) break; Thread.Sleep(15); }
            catch (ObjectDisposedException) { break; }
            catch { if (!_running) break; Thread.Sleep(15); }
        }
    }

    private static bool IsLocalAddress(IPAddress addr)
    {
        try
        {
            if (IPAddress.IsLoopback(addr)) return true;
            foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
                if (ip.Equals(addr)) return true;
        }
        catch { }
        return false;
    }

    public void Stop()
    {
        _running = false;
        var u = _udp;
        _udp = null;
        try { u?.Close(); } catch { }
        StopMic();
        StopSpeaker();
        _packetsSent = 0;
        _packetsRecv = 0;
    }

    private void StopMic()
    {
        var h = _hwi;
        _hwi = IntPtr.Zero;
        if (h != IntPtr.Zero)
        {
            try { waveInStop(h); waveInReset(h); } catch { }
            Thread.Sleep(30);
            for (int i = 0; i < InBufs; i++)
            {
                if (_inHdrPtrs[i] != IntPtr.Zero)
                {
                    try { waveInUnprepareHeader(h, _inHdrPtrs[i], (uint)Marshal.SizeOf<WAVEHDR>()); } catch { }
                    Marshal.FreeHGlobal(_inHdrPtrs[i]);
                    _inHdrPtrs[i] = IntPtr.Zero;
                }
                if (_inBufPins[i].IsAllocated) _inBufPins[i].Free();
            }
            try { waveInClose(h); } catch { }
        }
        _inProc = null;
        LastLevel = 0;
    }

    private void StopSpeaker()
    {
        var h = _hwo;
        _hwo = IntPtr.Zero;
        if (h != IntPtr.Zero)
        {
            try { waveOutReset(h); } catch { }
            Thread.Sleep(30);
            try { waveOutClose(h); } catch { }
        }
        _outProc = null;
        LastRxLevel = 0;
    }

    public void Dispose()
    {
        Stop();
    }
}
