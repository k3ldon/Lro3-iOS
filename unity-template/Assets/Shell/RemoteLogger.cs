using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Ro3Ios.Shell
{
    /// <summary>
    /// Captures Unity logs to a device file. UDP streaming to the host PC was removed:
    /// with thousands of lines per session it added per-line socket sends and AutoFlush
    /// file writes on the log hot path, contributing to load-time hitches.
    /// The file is batched (one flush per second) and pulled via pymobiledevice3.
    /// </summary>
    public static class RemoteLogger
    {
        static readonly ConcurrentQueue<string> _queue = new ConcurrentQueue<string>();
        static Thread _worker;
        static volatile bool _running;
        static string _logFile;
        static StreamWriter _fileWriter;
        static readonly StringBuilder _batch = new StringBuilder(64 * 1024);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Init()
        {
            if (_running) return;
            _running = true;

            try
            {
                _logFile = Path.Combine(Application.persistentDataPath, "game_live.log");
                _fileWriter = new StreamWriter(new FileStream(_logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite));
            }
            catch { }

            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "ro3-remote-logger" };
            _worker.Start();

            Application.logMessageReceivedThreaded += OnLog;
            LogRaw($"=== [RO3 iOS] RemoteLogger initialized at {DateTime.Now:O} (v{Application.version}) ===");
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            string prefix = type == LogType.Error || type == LogType.Exception ? " [ERR] " :
                            type == LogType.Warning ? " [WARN] " : " [INFO] ";
            string line = $"{DateTime.Now:HH:mm:ss.fff}{prefix}{condition}";
            if (!string.IsNullOrEmpty(stackTrace) && (type == LogType.Error || type == LogType.Exception))
            {
                line += "\n" + stackTrace;
            }
            LogRaw(line);
        }

        public static void LogRaw(string message)
        {
            _queue.Enqueue(message);
        }

        static void WorkerLoop()
        {
            while (_running || !_queue.IsEmpty)
            {
                bool hadData = false;
                while (_queue.TryDequeue(out var msg))
                {
                    hadData = true;
                    try { _fileWriter?.WriteLine(msg); } catch { }
                }

                if (hadData)
                {
                    try { _fileWriter?.Flush(); } catch { }
                    Thread.Sleep(1000);
                }
                else
                {
                    Thread.Sleep(200);
                }
            }
        }
    }
}
