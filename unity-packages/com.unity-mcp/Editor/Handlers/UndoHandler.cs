// Handlers/UndoHandler.cs
// POST /undo
// Body: {"action":"undo"|"redo"}
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

namespace UnityMCP.Handlers
{
    public static class UndoHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            string action = ExtractString(body, "action");
            if (action == null || (action != "undo" && action != "redo"))
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Unknown action. Use: undo, redo"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                if (action == "undo") Undo.PerformUndo();
                else                  Undo.PerformRedo();

                return McpResponse.Ok($"{{\"performed\":\"{action}\"}}");
            });

            CompileHandler.Send(res, 200, json);
        }

        private static string ExtractString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
