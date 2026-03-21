// Handlers/StatsHandler.cs
// GET /stats
using System;
using System.Globalization;
using System.Net;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

namespace UnityMCP.Handlers
{
    public static class StatsHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string json = MainThreadQueue.Dispatch(() =>
            {
                bool playing = EditorApplication.isPlaying;
                float fps       = playing ? 1f / Time.unscaledDeltaTime : 0f;
                float frameTime = playing ? Time.unscaledDeltaTime : 0f;
                float memoryMB  = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
                int gcCount     = GC.CollectionCount(0);
                int objectCount = Resources.FindObjectsOfTypeAll<GameObject>().Length;

                var ci = CultureInfo.InvariantCulture;
                var sb = new StringBuilder();
                sb.Append("{");
                sb.Append($"\"fps\":{fps.ToString(ci)},");
                sb.Append($"\"frameTime\":{frameTime.ToString(ci)},");
                sb.Append($"\"memoryUsedMB\":{memoryMB.ToString(ci)},");
                sb.Append($"\"gcCollections\":{gcCount},");
                sb.Append($"\"totalObjectCount\":{objectCount}");
                sb.Append("}");

                return McpResponse.Ok(sb.ToString());
            });

            CompileHandler.Send(res, 200, json);
        }
    }
}
