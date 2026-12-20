using System.Collections.Generic;
using UnityEngine;

namespace Ro3Ios.Hooks;

public static class Logs
{
    private static readonly HashSet<string> Seen = new();

    public static void Once(string message)
    {
        if (message == null) return;
        lock (Seen)
        {
            if (!Seen.Add(message)) return;
        }
        Debug.Log(message);
    }
}
