using System;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Video;

namespace Ro3Ios.Hooks;

// Backing implementation for AVProVideo's NullMediaPlayer on iOS using Unity's built-in
// VideoPlayer (AVFoundation hardware H.264 + direct AAC audio). Each MediaPlayer instance
// gets its own VideoBridge entry keyed via ConditionalWeakTable so VideoManager's 3 channels
// (Main, Secondary, Loading) operate independently without modifying NullMediaPlayer's fields.
public sealed class VideoBridge
{
    private static readonly object _gate = new();
    private static readonly ConditionalWeakTable<object, VideoBridge> _instances = new();

    private GameObject _go;
    private VideoPlayer _vp;
    private RenderTexture _rt;
    private bool _prepared;
    private bool _preparing;
    private int _openGen;
    private int _preparingGen;
    private bool _wantPlay;
    private bool _isPlaying;
    private bool _isPaused;
    private bool _isLooping;
    private bool _isFinished;
    private bool _isSeeking;
    private float _seekStartTime;
    private double _pendingSeek = -1.0;
    private bool _muted;
    private float _volume = 1f;
    private float _playbackRate = 1f;
    private int _frameCount;
    private bool _loggedFirstTex;
    private int _width = 256;
    private int _height = 256;
    private double _duration;
    private int _lastError; // 0=None, 100=LoadFailed, 200=DecodeFailed

    private static VideoBridge Get(object owner)
    {
        if (owner == null) return null;
        lock (_gate)
        {
            if (!_instances.TryGetValue(owner, out var b))
            {
                b = new VideoBridge();
                _instances.Add(owner, b);
            }
            return b;
        }
    }

    public static string GetVersion() => "2.9.0-ios";

    public static bool Open(object owner, string path)
    {
        var b = Get(owner);
        if (b == null || string.IsNullOrEmpty(path)) return false;
        return b.OpenInternal(path);
    }

    public static void Close(object owner) => Get(owner)?.CloseInternal();
    public static void Dispose(object owner)
    {
        if (owner == null) return;
        lock (_gate)
        {
            if (_instances.TryGetValue(owner, out var b))
            {
                b.DisposeInternal();
                _instances.Remove(owner);
            }
        }
    }
    public static void Play(object owner) => Get(owner)?.PlayInternal();
    public static void Pause(object owner) => Get(owner)?.PauseInternal();
    public static void Stop(object owner) => Get(owner)?.StopInternal();
    public static void Update(object owner) => Get(owner)?.UpdateInternal();

    public static void SetLooping(object owner, bool loop)
    {
        var b = Get(owner);
        if (b == null) return;
        b._isLooping = loop;
        if (b._vp != null) b._vp.isLooping = loop;
    }

    public static bool IsLooping(object owner) => Get(owner)?._isLooping ?? false;
    public static bool HasMetaData(object owner) => Get(owner)?._prepared ?? false;
    public static bool CanPlay(object owner) => Get(owner)?._prepared ?? false;
    public static bool HasVideo(object owner)
    {
        var b = Get(owner);
        return b != null && b._prepared && b._width > 0 && b._height > 0;
    }
    public static bool HasAudio(object owner)
    {
        var b = Get(owner);
        return b != null && b._prepared && b._vp != null && b._vp.audioTrackCount > 0;
    }
    public static bool IsSeeking(object owner) => Get(owner)?._isSeeking ?? false;
    public static bool IsPlaying(object owner)
    {
        var b = Get(owner);
        if (b == null) return false;
        return b._vp != null && b._prepared ? (b._vp.isPlaying && !b._isPaused) : b._isPlaying;
    }
    public static bool IsPaused(object owner) => Get(owner)?._isPaused ?? false;
    public static bool IsFinished(object owner) => Get(owner)?._isFinished ?? false;
    public static bool IsBuffering(object owner) => false;

    public static double GetDuration(object owner) => Get(owner)?._duration ?? 0.0;
    public static int GetVideoWidth(object owner) => Get(owner)?._width ?? 256;
    public static int GetVideoHeight(object owner) => Get(owner)?._height ?? 256;
    public static float GetVideoFrameRate(object owner)
    {
        var b = Get(owner);
        return b?._vp != null && b._vp.frameRate > 0f ? b._vp.frameRate : 30f;
    }

    public static Texture GetTexture(object owner)
    {
        var b = Get(owner);
        if (b == null || !b._prepared || b._rt == null) return null;
        if (!b._loggedFirstTex)
        {
            b._loggedFirstTex = true;
            Debug.Log($"[Ro3Ios.Video] GetTexture returning RT {b._rt.width}x{b._rt.height} (frameCount={b._frameCount})");
        }
        return b._rt;
    }

    public static int GetTextureFrameCount(object owner) => Get(owner)?._frameCount ?? 0;
    public static bool RequiresVerticalFlip() => false;

    public static void Seek(object owner, double time)
    {
        var b = Get(owner);
        if (b == null || b._vp == null) return;
        double target = Math.Max(0.0, time);
        b._isFinished = false;
        if (!b._prepared)
        {
            b._pendingSeek = target;
            return;
        }
        if (Math.Abs(b._vp.time - target) < 0.01)
        {
            b._isSeeking = false;
            return;
        }
        b._isSeeking = true;
        b._seekStartTime = Time.realtimeSinceStartup;
        b._vp.time = target;
    }

    public static double GetCurrentTime(object owner)
    {
        var b = Get(owner);
        return b?._vp != null ? b._vp.time : 0.0;
    }

    public static void SetPlaybackRate(object owner, float rate)
    {
        var b = Get(owner);
        if (b == null) return;
        b._playbackRate = rate;
        if (b._vp != null && b._vp.canSetPlaybackSpeed)
            b._vp.playbackSpeed = rate;
    }

    public static float GetPlaybackRate(object owner) => Get(owner)?._playbackRate ?? 1f;

    public static void MuteAudio(object owner, bool muted)
    {
        var b = Get(owner);
        if (b == null) return;
        b._muted = muted;
        if (b._vp != null && b._vp.audioOutputMode == VideoAudioOutputMode.Direct)
            b._vp.SetDirectAudioMute(0, muted);
    }

    public static bool IsMuted(object owner) => Get(owner)?._muted ?? false;

    public static void SetVolume(object owner, float volume)
    {
        var b = Get(owner);
        if (b == null) return;
        b._volume = Mathf.Clamp01(volume);
        if (b._vp != null && b._vp.audioOutputMode == VideoAudioOutputMode.Direct)
            b._vp.SetDirectAudioVolume(0, b._volume);
    }

    public static float GetVolume(object owner) => Get(owner)?._volume ?? 1f;
    public static int PollLastError(object owner)
    {
        var b = Get(owner);
        if (b == null) return 0;
        int e = b._lastError;
        b._lastError = 0;
        return e;
    }

    private static string ToFileUri(string filePath)
    {
        string p = filePath.Replace('\\', '/');
        if (!p.StartsWith("/")) p = "/" + p;
        string[] segs = p.Split('/');
        for (int i = 0; i < segs.Length; i++)
        {
            string s = segs[i];
            if (s.Length == 0) continue;
            if (i == 1 && s.Length == 2 && s[1] == ':') continue;
            segs[i] = Uri.EscapeDataString(s);
        }
        return "file://" + string.Join("/", segs);
    }

    private bool OpenInternal(string path)
    {
        CloseInternal();

        string normalized = path.Replace('\\', '/');
        if (!normalized.Contains("://"))
        {
            if (!File.Exists(normalized))
            {
                string alt = Path.Combine(Paths.StreamingAssets(), normalized.TrimStart('/')).Replace('\\', '/');
                if (File.Exists(alt)) normalized = alt;
                else
                {
                    string docAlt = Path.Combine(Application.persistentDataPath, normalized.TrimStart('/')).Replace('\\', '/');
                    if (File.Exists(docAlt)) normalized = docAlt;
                }
            }
            if (!File.Exists(normalized))
            {
                Debug.LogWarning($"[Ro3Ios.Video] file not found: {normalized}");
                _lastError = 100; // ErrorCode.LoadFailed
                return false;
            }
            normalized = ToFileUri(normalized);
        }

        EnsurePlayer();
        _prepared = false;
        _preparing = true;
        _preparingGen = _openGen;
        _wantPlay = false;
        _isPlaying = false;
        _isPaused = false;
        _isFinished = false;
        _isSeeking = false;
        _pendingSeek = -1.0;
        _frameCount = 0;
        _loggedFirstTex = false;
        _duration = 0.0;
        _lastError = 0;

        _vp.source = VideoSource.Url;
        _vp.url = normalized;
        _vp.isLooping = _isLooping;
        _vp.Prepare();
        Debug.Log($"[Ro3Ios.Video] OpenMedia preparing: {normalized}");
        return true;
    }

    private void EnsurePlayer()
    {
        if (_go == null)
        {
            _go = new GameObject("[Ro3Ios] VideoPlayer");
            _go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_go);
            _vp = _go.AddComponent<VideoPlayer>();
            _vp.playOnAwake = false;
            _vp.renderMode = VideoRenderMode.RenderTexture;
            _vp.audioOutputMode = VideoAudioOutputMode.Direct;
            _vp.aspectRatio = VideoAspectRatio.Stretch;
            _vp.skipOnDrop = true;
            _vp.waitForFirstFrame = true;
            _vp.prepareCompleted += OnPrepareCompleted;
            _vp.loopPointReached += OnLoopPointReached;
            _vp.errorReceived += OnErrorReceived;
            _vp.seekCompleted += OnSeekCompleted;
        }
    }

    private void OnPrepareCompleted(VideoPlayer vp)
    {
        if (!_preparing || _preparingGen != _openGen || _vp == null) return;
        _preparing = false;

        _width = vp.width > 0 ? (int)vp.width : 1280;
        _height = vp.height > 0 ? (int)vp.height : 720;
        _duration = vp.length;

        if (_rt == null || _rt.width != _width || _rt.height != _height)
        {
            if (_rt != null)
            {
                _vp.targetTexture = null;
                _rt.Release();
                UnityEngine.Object.Destroy(_rt);
            }
            _rt = new RenderTexture(_width, _height, 0, RenderTextureFormat.ARGB32)
            {
                name = "[Ro3Ios] VideoRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _rt.Create();
        }
        _vp.targetTexture = _rt;
        _vp.isLooping = _isLooping;
        if (_vp.canSetPlaybackSpeed) _vp.playbackSpeed = _playbackRate;
        if (_vp.audioOutputMode == VideoAudioOutputMode.Direct)
        {
            _vp.SetDirectAudioVolume(0, _volume);
            _vp.SetDirectAudioMute(0, _muted);
        }

        _prepared = true;
        _frameCount = 1;
        if (_pendingSeek >= 0.0)
        {
            double target = _pendingSeek;
            _pendingSeek = -1.0;
            if (Math.Abs(_vp.time - target) >= 0.01)
            {
                _isSeeking = true;
                _seekStartTime = Time.realtimeSinceStartup;
                _vp.time = target;
            }
        }
        Debug.Log($"[Ro3Ios.Video] prepared {_width}x{_height} dur={_duration:F2}s audioTracks={_vp.audioTrackCount}");
        if (_wantPlay)
        {
            _wantPlay = false;
            _isPlaying = true;
            _isPaused = false;
            _vp.Play();
        }
    }

    private void OnLoopPointReached(VideoPlayer vp)
    {
        if (!_isLooping)
        {
            _isPlaying = false;
            _isFinished = true;
            Debug.Log("[Ro3Ios.Video] finished playing");
        }
    }

    private void OnSeekCompleted(VideoPlayer vp)
    {
        _isSeeking = false;
    }

    private void OnErrorReceived(VideoPlayer vp, string msg)
    {
        Debug.LogError($"[Ro3Ios.Video] VideoPlayer error: {msg}");
        _lastError = 200; // ErrorCode.DecodeFailed
        _preparing = false;
        _isPlaying = false;
        _isSeeking = false;
        _pendingSeek = -1.0;
    }

    private void PlayInternal()
    {
        _isPaused = false;
        _isFinished = false;
        if (!_prepared || _vp == null)
        {
            _wantPlay = true;
            return;
        }
        _isPlaying = true;
        if (!_vp.isPlaying) _vp.Play();
    }

    private void PauseInternal()
    {
        _wantPlay = false;
        _isPlaying = false;
        _isPaused = true;
        if (_vp != null && _vp.isPlaying) _vp.Pause();
    }

    private void StopInternal()
    {
        _wantPlay = false;
        _isPlaying = false;
        _isPaused = false;
        _isSeeking = false;
        _pendingSeek = -1.0;
        if (_vp != null) _vp.Stop();
    }

    private void UpdateInternal()
    {
        if (_vp == null || !_prepared) return;
        if (_isSeeking && (!_vp.isPrepared || Time.realtimeSinceStartup - _seekStartTime > 1.5f))
            _isSeeking = false;
        if (_vp.isPlaying)
        {
            int f = _vp.frame >= 0 ? (int)_vp.frame + 1 : _frameCount + 1;
            if (f > _frameCount) _frameCount = f;
        }
        if (_isPlaying && !_isPaused && !_isLooping && _duration > 0.05 && _vp.frameCount > 0 && !_vp.isPlaying && _vp.time >= _duration - 0.05 && (_vp.frame > 0 || _frameCount > 1))
        {
            _isPlaying = false;
            _isFinished = true;
        }
    }

    private void CloseInternal()
    {
        _openGen++;
        _preparing = false;
        _prepared = false;
        _wantPlay = false;
        _isPlaying = false;
        _isPaused = false;
        _isFinished = false;
        _isSeeking = false;
        _pendingSeek = -1.0;
        _frameCount = 0;
        if (_vp != null)
        {
            _vp.Stop();
            _vp.targetTexture = null;
        }
        if (_rt != null)
        {
            _rt.Release();
            UnityEngine.Object.Destroy(_rt);
            _rt = null;
        }
    }

    private void DisposeInternal()
    {
        CloseInternal();
        if (_vp != null)
        {
            _vp.prepareCompleted -= OnPrepareCompleted;
            _vp.loopPointReached -= OnLoopPointReached;
            _vp.errorReceived -= OnErrorReceived;
            _vp.seekCompleted -= OnSeekCompleted;
            _vp = null;
        }
        if (_go != null)
        {
            UnityEngine.Object.Destroy(_go);
            _go = null;
        }
    }
}
