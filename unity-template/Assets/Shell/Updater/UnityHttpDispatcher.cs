using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Ro3Ios.Updater
{
    /// <summary>
    /// Thread-safe dispatcher that runs HTTP GET requests via UnityWebRequest on Unity's main thread.
    /// Caps concurrent requests so NSURLSession queues do not starve and trigger 25s timeouts or Jetsam OOM.
    /// </summary>
    public static class UnityHttpDispatcher
    {
        class Request
        {
            public Uri Uri;
            public TaskCompletionSource<(int Status, byte[] Body)> Tcs;
            public int TimeoutSeconds;
            public CancellationToken Ct;
            public CancellationTokenRegistration Reg;
        }

        static readonly ConcurrentQueue<Request> _queue = new ConcurrentQueue<Request>();
        public static int MaxInFlight = 8;
        static int _inFlight;
        static volatile bool _paused;

        public static void SetPaused(bool paused) => _paused = paused;

        public static Task<(int Status, byte[] Body)> GetAsync(Uri uri, CancellationToken ct, int timeoutSeconds = 45)
        {
            var tcs = new TaskCompletionSource<(int Status, byte[] Body)>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (ct.IsCancellationRequested)
            {
                tcs.SetCanceled();
                return tcs.Task;
            }

            var req = new Request { Uri = uri, Tcs = tcs, TimeoutSeconds = timeoutSeconds, Ct = ct };
            req.Reg = ct.Register(() =>
            {
                req.Tcs.TrySetCanceled();
                req.Reg.Dispose();
            });
            _queue.Enqueue(req);
            return tcs.Task;
        }

        public static void ProcessQueue(MonoBehaviour host)
        {
            if (_paused) return;
            while (_inFlight < MaxInFlight && _queue.TryDequeue(out var req))
            {
                if (req.Ct.IsCancellationRequested || req.Tcs.Task.IsCanceled)
                {
                    req.Reg.Dispose();
                    continue;
                }
                _inFlight++;
                host.StartCoroutine(ExecuteRequest(req));
            }
        }

        static IEnumerator ExecuteRequest(Request req)
        {
            try
            {
                using (var uwr = UnityWebRequest.Get(req.Uri))
                {
                    uwr.timeout = req.TimeoutSeconds;
                    uwr.SetRequestHeader("User-Agent", "Ro3Ios/1.0");
                    var op = uwr.SendWebRequest();
                    while (!op.isDone)
                    {
                        if (req.Ct.IsCancellationRequested || req.Tcs.Task.IsCanceled)
                        {
                            uwr.Abort();
                            yield break;
                        }
                        yield return null;
                    }

                    if (req.Ct.IsCancellationRequested || req.Tcs.Task.IsCanceled) yield break;

                    int status = (int)uwr.responseCode;
                    if (uwr.result == UnityWebRequest.Result.Success)
                    {
                        byte[] data = uwr.downloadHandler != null ? uwr.downloadHandler.data : null;
                        req.Tcs.TrySetResult((status > 0 ? status : 200, data ?? Array.Empty<byte>()));
                    }
                    else
                    {
                        byte[] data = uwr.downloadHandler != null ? uwr.downloadHandler.data : null;
                        if (status > 0 && data != null)
                        {
                            req.Tcs.TrySetResult((status, data));
                        }
                        else
                        {
                            req.Tcs.TrySetException(new IOException($"UnityWebRequest error: {uwr.error} ({uwr.result}) for {req.Uri}"));
                        }
                    }
                }
            }
            finally
            {
                req.Reg.Dispose();
                if (_inFlight > 0) _inFlight--;
            }
        }
    }
}
