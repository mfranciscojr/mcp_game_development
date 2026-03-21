// Handlers/PlayModeHandler.cs
using System.IO;
using System.Net;
using System.Text;
using UnityEditor;

namespace UnityMCP.Handlers
{
    public static class PlayModeHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            // Read and parse JSON body: {"action":"enter"}
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            string action = ParseAction(body);
            if (action == null)
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Unknown action. Use: enter, exit, pause"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                if (EditorApplication.isCompiling)
                    return McpResponse.Error("Cannot change play mode while Unity is compiling");

                switch (action)
                {
                    case "enter": EditorApplication.isPlaying  = true;  break;
                    case "exit":  EditorApplication.isPlaying  = false; break;
                    case "pause": EditorApplication.isPaused   = !EditorApplication.isPaused; break;
                }

                // For enter/exit: response reflects requested state (transition is async).
                // For pause: isPaused is set synchronously so we return the new value.
                bool isPlaying = action switch
                {
                    "enter" => true,
                    "exit"  => false,
                    _       => EditorApplication.isPlaying
                };
                bool isPaused = EditorApplication.isPaused;

                string data = $"{{\"isPlaying\":{isPlaying.ToString().ToLower()},\"isPaused\":{isPaused.ToString().ToLower()}}}";
                return McpResponse.Ok(data);
            });

            // Return 400 if the Dispatch lambda returned an error (e.g. isCompiling)
            int status = json.Contains("\"success\":false") ? 400 : 200;
            CompileHandler.Send(res, status, json);
        }

        // Minimal JSON parse for {"action":"<value>"}.
        // Looks for the first "action" key, extracts quoted value after colon.
        // Handles optional whitespace around colon.
        // Returns null if key is missing, body is empty, or value is not a known action.
        private static string ParseAction(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            // Match: "action" \s* : \s* " <value> "
            var match = System.Text.RegularExpressions.Regex.Match(
                json, "\"action\"\\s*:\\s*\"([^\"]+)\"");
            if (!match.Success) return null;
            string value = match.Groups[1].Value.ToLower();
            return value is "enter" or "exit" or "pause" ? value : null;
        }
    }
}
