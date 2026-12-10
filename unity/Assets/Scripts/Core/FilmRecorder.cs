using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// The camera of -autoshot-film (Core/Film.cs): records the game's own picture and sound, frame for frame.
/// <list type="bullet">
/// <item>The picture: every frame of the window as it was drawn, whole and at its own size (nothing cropped, nothing
/// scaled), goes down a pipe to ffmpeg, which packs it as H.264.</item>
/// <item>The sound: Unity's AudioRenderer mixes exactly one frame's worth after each frame, so picture and sound stay
/// together however long a frame takes to draw and to pack. While it runs nothing is heard from the speakers.</item>
/// <item>Photographs: the same frame, saved as a PNG.</item>
/// </list>
/// A film run uses the stepped clock (-autoshot-fixedstep, 1/60 s a frame), so the film is 60 frames a second whatever
/// speed the PC manages. ffmpeg has to be installed: on the PATH, or named with -film-ffmpeg. It is started through the
/// Windows API, not System.Diagnostics.Process, which the IL2CPP build does not have.
/// </summary>
internal static class FilmRecorder
{
    private const int FPS = 60;

    private static string ffmpeg = "ffmpeg";
    private static string preset = "medium";
    private static int crf = 14;
    private static bool keepParts;

    // ---------------------------------------------------------------- sound

    private static bool audioOn, audioWarned;
    private static int channels = 2, sampleRate = 48000;
    private static float[] audioFloats;
    private static byte[] audioBytes;
    private static FileStream wav;
    private static long wavBytes;
    private static int audioFramesLogged;

    // ---------------------------------------------------------------- picture

    private static Texture2D tex, photoTex;
    private static byte[] frame;
    private static IntPtr pipe = IntPtr.Zero, process = IntPtr.Zero;
    private static int w, h;
    private static bool failed;
    private static string workDir, stem, videoPath, wavPath, finalPath;
    private static float startedAt;
    private static string photoPath;

    /// <summary>True while a clip is being recorded.</summary>
    internal static bool Recording { get; private set; }

    /// <summary>Frames in the clip so far.</summary>
    internal static int Frames { get; private set; }

    /// <summary>
    /// Once, before the first scene loads: reads the film's own options and takes the sound away from the speakers.
    /// `work` is where a clip's parts lie while it is being made.
    /// </summary>
    internal static void Setup(string[] args, string work)
    {
        workDir = work;
        Directory.CreateDirectory(workDir);
        string opt(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        ffmpeg = opt("-film-ffmpeg") ?? ffmpeg;
        preset = opt("-film-preset") ?? preset;
        if (int.TryParse(opt("-film-crf"), out int c)) crf = c;
        keepParts = Array.IndexOf(args, "-film-keep-parts") >= 0;

        sampleRate = AudioSettings.outputSampleRate;
        channels = ChannelsOf(AudioSettings.speakerMode);
        audioOn = AudioRenderer.Start();
        Debug.Log($"[Film] recorder: ffmpeg \"{ffmpeg}\", x264 {preset} crf {crf}; sound {(audioOn ? "rendered with the frames" : "NOT available (AudioRenderer would not start)")}, {sampleRate} Hz, {channels} channels");
        // the sound of a frame has to be asked for while the frame is being worked out (LateUpdate), not once it is drawn:
        // by then Unity has let it go
        var pump = new GameObject("FilmRecorder");
        UnityEngine.Object.DontDestroyOnLoad(pump);
        pump.AddComponent<FilmSoundPump>();
        Application.quitting += () =>
        {
            if (Recording) End();
            if (audioOn) AudioRenderer.Stop();
            audioOn = false;
        };
    }

    private static int ChannelsOf(AudioSpeakerMode mode)
    {
        switch (mode)
        {
            case AudioSpeakerMode.Mono: return 1;
            case AudioSpeakerMode.Quad: return 4;
            case AudioSpeakerMode.Surround: return 5;
            case AudioSpeakerMode.Mode5point1: return 6;
            case AudioSpeakerMode.Mode7point1: return 8;
            default: return 2;
        }
    }

    /// <summary>Starts a clip that ends up at `path` (an .mp4). False if ffmpeg could not be started.</summary>
    internal static bool Begin(string path)
    {
        if (Recording) End();
        w = Screen.width;
        h = Screen.height;
        finalPath = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        stem = Path.Combine(workDir, Path.GetFileNameWithoutExtension(path));
        videoPath = stem + ".video.mp4";
        wavPath = stem + ".audio.wav";
        failed = false;
        Frames = 0;
        if (tex == null || tex.width != w || tex.height != h)
        {
            if (tex != null) UnityEngine.Object.Destroy(tex);
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            frame = new byte[w * h * 4];
        }
        // the frames arrive bottom row first; the colours are the screen's own (sRGB), packed the way video players expect
        // (BT.709, limited range). An odd width or height loses its last pixel: H.264's colour needs even sizes
        string crop = (w % 2 != 0 || h % 2 != 0) ? "crop=trunc(iw/2)*2:trunc(ih/2)*2," : "";
        string cmd = $"\"{ffmpeg}\" -hide_banner -loglevel warning -nostats -y -f rawvideo -pixel_format rgba -video_size {w}x{h} -framerate {FPS} -i pipe:0 "
            + $"-vf \"{crop}vflip,scale=out_color_matrix=bt709:out_range=tv:flags=accurate_rnd+full_chroma_int,format=yuv420p,setparams=color_primaries=bt709:color_trc=bt709:colorspace=bt709\" "
            + $"-c:v libx264 -preset {preset} -crf {crf} -profile:v high -g {FPS} -x264-params colorprim=bt709:transfer=bt709:colormatrix=bt709 -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -an \"{videoPath}\"";
        if (!Spawn(cmd, true, stem + ".video.log", out process, out pipe))
        {
            Debug.LogError($"[Film] could not start ffmpeg for {Path.GetFileName(path)}; is it installed? ({cmd})");
            return false;
        }
        if (audioOn)
        {
            wav = new FileStream(wavPath, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            wav.Write(new byte[44], 0, 44);
            wavBytes = 0;
        }
        Recording = true;
        startedAt = Time.realtimeSinceStartup;
        Debug.Log($"[Film] rolling: {Path.GetFileName(path)}, {w}x{h} at {FPS} frames a second");
        return true;
    }

    /// <summary>Asks for a photograph of this frame (a PNG of the whole picture) at `path`.</summary>
    internal static void Photo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        photoPath = path;
    }

    /// <summary>
    /// At the end of every frame of a film run, once the frame is drawn: its picture goes to the clip being recorded (and
    /// to a photograph, if one was asked for).
    /// </summary>
    internal static void EndOfFrame()
    {
        if (photoPath != null)
        {
            string path = photoPath;
            photoPath = null;
            int pw = Screen.width, ph = Screen.height;
            if (photoTex == null || photoTex.width != pw || photoTex.height != ph)
            {
                if (photoTex != null) UnityEngine.Object.Destroy(photoTex);
                // no alpha: what the window's alpha holds is not for a picture
                photoTex = new Texture2D(pw, ph, TextureFormat.RGB24, false);
            }
            photoTex.ReadPixels(new Rect(0, 0, pw, ph), 0, 0, false);
            File.WriteAllBytes(path, photoTex.EncodeToPNG());
            Debug.Log($"[Film] photo: {Path.GetFileName(path)}, {pw}x{ph}{(Recording ? $" (frame {Frames} of the clip)" : "")}");
        }
        if (Recording && !failed)
        {
            if (Screen.width != w || Screen.height != h)
            {
                Debug.LogError($"[Film] the window changed size while recording ({w}x{h} to {Screen.width}x{Screen.height}); the clip stops here");
                failed = true;
            }
            else
            {
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                tex.GetRawTextureData<byte>().CopyTo(frame);
                if (Write(frame, frame.Length)) Frames++;
            }
        }
    }

    /// <summary>
    /// Every frame of a film run, in LateUpdate: mixes the sound that belongs to this frame, into the clip being recorded
    /// or away. It has to be taken every frame, also when there is none to take, or Unity drops it.
    /// </summary>
    internal static void SoundFrame()
    {
        if (!audioOn) return;
        int n = Math.Max(0, AudioRenderer.GetSampleCountForCaptureFrame());
        int len = n * channels;
        var buf = new NativeArray<float>(len, Allocator.Temp);
        bool ok = AudioRenderer.Render(buf);
        if (!ok && !audioWarned)
        {
            audioWarned = true;
            Debug.LogWarning("[Film] the sound of a frame could not be rendered");
        }
        if (Recording && audioFramesLogged < 4)
        {
            audioFramesLogged++;
            float peak = 0;
            for (int i = 0; i < len; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
            Debug.Log($"[Film] sound: {n} samples for this frame ({(ok ? "rendered" : "failed")}), loudest {peak:0.0000}");
        }
        if (ok && wav != null && len > 0)
        {
            if (audioFloats == null || audioFloats.Length < len)
            {
                audioFloats = new float[len];
                audioBytes = new byte[len * 4];
            }
            NativeArray<float>.Copy(buf, audioFloats, len);
            Buffer.BlockCopy(audioFloats, 0, audioBytes, 0, len * 4);
            wav.Write(audioBytes, 0, len * 4);
            wavBytes += len * 4;
        }
        buf.Dispose();
    }

    /// <summary>Ends the clip: ffmpeg finishes the picture, and the sound is put with it. The game waits meanwhile.</summary>
    internal static void End()
    {
        if (!Recording) return;
        Recording = false;
        float took = Time.realtimeSinceStartup - startedAt;
        CloseHandle(pipe);
        pipe = IntPtr.Zero;
        uint code = WaitFor(process, 600000);
        process = IntPtr.Zero;
        bool hasSound = false;
        if (wav != null)
        {
            WriteWavHeader();
            wav.Dispose();
            wav = null;
            hasSound = wavBytes > 0;
        }
        string name = Path.GetFileName(finalPath);
        if (code != 0 || !File.Exists(videoPath))
        {
            Debug.LogError($"[Film] ffmpeg ended with code {code} for {name}; see {stem}.video.log");
            return;
        }
        // the sound goes in beside the picture, which is copied as it is (not packed a second time)
        string cmd = hasSound
            ? $"\"{ffmpeg}\" -hide_banner -loglevel warning -nostats -nostdin -y -i \"{videoPath}\" -i \"{wavPath}\" -map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -b:a 320k -ac 2 -movflags +faststart \"{finalPath}\""
            : $"\"{ffmpeg}\" -hide_banner -loglevel warning -nostats -nostdin -y -i \"{videoPath}\" -c copy -movflags +faststart \"{finalPath}\"";
        uint muxed = 1;
        if (Spawn(cmd, false, stem + ".mux.log", out IntPtr mux, out _)) muxed = WaitFor(mux, 600000);
        if (muxed != 0 || !File.Exists(finalPath))
        {
            Debug.LogError($"[Film] the sound could not be put with the picture for {name} (code {muxed}); the parts are kept: {videoPath}, {wavPath}");
            return;
        }
        if (!keepParts)
        {
            File.Delete(videoPath);
            if (File.Exists(wavPath)) File.Delete(wavPath);
        }
        double mb = new FileInfo(finalPath).Length / (1024.0 * 1024.0);
        Debug.Log($"[Film] cut: {name}, {Frames} frames ({Frames / (double)FPS:0.0} s), {mb:0} MB, {(hasSound ? "with sound" : "NO sound")}; recorded at {Frames / Math.Max(0.01, took):0} frames a second{(failed ? "; the recording broke off early" : "")}");
    }

    private static bool Write(byte[] data, int count)
    {
        int off = 0;
        while (off < count)
        {
            if (!WriteFile(pipe, ref data[off], (uint)(count - off), out uint done, IntPtr.Zero) || done == 0)
            {
                failed = true;
                Debug.LogError($"[Film] ffmpeg stopped taking frames (Windows error {Marshal.GetLastWin32Error()}); see {stem}.video.log");
                return false;
            }
            off += (int)done;
        }
        return true;
    }

    /// <summary>The 44 bytes at the head of the sound file: 32-bit float samples, as the mixer gives them.</summary>
    private static void WriteWavHeader()
    {
        var head = new MemoryStream(44);
        var bw = new BinaryWriter(head);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write((uint)(36 + wavBytes));
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)3); // IEEE float
        bw.Write((short)channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * 4);
        bw.Write((short)(channels * 4));
        bw.Write((short)32);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write((uint)wavBytes);
        bw.Flush();
        wav.Seek(0, SeekOrigin.Begin);
        wav.Write(head.ToArray(), 0, 44);
    }

    // ---------------------------------------------------------------- ffmpeg, through the Windows API

    [StructLayout(LayoutKind.Sequential)]
    private struct SECURITY_ATTRIBUTES
    {
        public int nLength;
        public IntPtr lpSecurityDescriptor;
        public int bInheritHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct STARTUPINFO
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out IntPtr hRead, out IntPtr hWrite, ref SECURITY_ATTRIBUTES sa, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetHandleInformation(IntPtr h, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr procAttrs, IntPtr threadAttrs, bool inherit, uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, ref SECURITY_ATTRIBUTES sa, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr h, ref byte buffer, uint count, out uint written, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr h, uint ms);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr h, out uint code);

    private static readonly IntPtr INVALID = new IntPtr(-1);

    /// <summary>
    /// Starts a program with no window. With `piped`, `write` is the end of a pipe that is the program's standard input.
    /// What the program prints goes to the file `log`.
    /// </summary>
    private static bool Spawn(string commandLine, bool piped, string log, out IntPtr proc, out IntPtr write)
    {
        proc = IntPtr.Zero;
        write = IntPtr.Zero;
        var sa = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf(typeof(SECURITY_ATTRIBUTES)), bInheritHandle = 1 };
        IntPtr read = IntPtr.Zero;
        if (piped)
        {
            // a few frames of room, so the game can draw the next frame while ffmpeg is busy with this one
            if (!CreatePipe(out read, out write, ref sa, 64u << 20)) return false;
            // only the reading end is for ffmpeg: if it also held the writing end the pipe would never end
            SetHandleInformation(write, 1, 0);
        }
        const uint GENERIC_WRITE = 0x40000000, FILE_SHARE_READ = 1, CREATE_ALWAYS = 2, FILE_ATTRIBUTE_NORMAL = 0x80;
        IntPtr logFile = CreateFileW(log, GENERIC_WRITE, FILE_SHARE_READ, ref sa, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
        if (logFile == INVALID) logFile = IntPtr.Zero;
        const int STARTF_USESTDHANDLES = 0x100;
        const uint CREATE_NO_WINDOW = 0x08000000;
        var si = new STARTUPINFO
        {
            cb = Marshal.SizeOf(typeof(STARTUPINFO)),
            dwFlags = STARTF_USESTDHANDLES,
            hStdInput = read,
            hStdOutput = logFile,
            hStdError = logFile,
        };
        bool ok = CreateProcessW(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, true, CREATE_NO_WINDOW, IntPtr.Zero, null, ref si, out var pi);
        int err = Marshal.GetLastWin32Error();
        if (read != IntPtr.Zero) CloseHandle(read);
        if (logFile != IntPtr.Zero) CloseHandle(logFile);
        if (!ok)
        {
            Debug.LogError($"[Film] CreateProcess failed (Windows error {err})");
            if (write != IntPtr.Zero) CloseHandle(write);
            write = IntPtr.Zero;
            return false;
        }
        CloseHandle(pi.hThread);
        proc = pi.hProcess;
        return true;
    }

    /// <summary>Waits for a program to end and gives its exit code (or 9999 if it is still running after `ms`).</summary>
    private static uint WaitFor(IntPtr proc, uint ms)
    {
        if (proc == IntPtr.Zero) return 9998;
        uint code = 9999;
        if (WaitForSingleObject(proc, ms) == 0) GetExitCodeProcess(proc, out code);
        CloseHandle(proc);
        return code;
    }
}

/// <summary>Takes each frame's sound for the film (FilmRecorder.SoundFrame), after everything that makes sound has run.</summary>
[DefaultExecutionOrder(32000)]
internal class FilmSoundPump : MonoBehaviour
{
    private void LateUpdate() => FilmRecorder.SoundFrame();
}
