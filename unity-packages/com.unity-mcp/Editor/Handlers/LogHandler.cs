// Handlers/LogHandler.cs
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace UnityMCP.Handlers
{
    public static class LogHandler
    {
        private static readonly HashSet<string> ValidFilters =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "error", "warning", "log" };

        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            var query = req.QueryString;
            int count = 50;
            string filter = null;

            // Validate count
            if (query["count"] != null)
            {
                if (!int.TryParse(query["count"], out count) || count <= 0)
                {
                    CompileHandler.Send(res, 400, McpResponse.Error("count must be a positive integer"));
                    return;
                }
                if (count > 500) count = 500;
            }

            // Validate filter
            if (query["filter"] != null)
            {
                filter = query["filter"];
                if (!ValidFilters.Contains(filter))
                {
                    CompileHandler.Send(res, 400, McpResponse.Error("Unknown filter value. Use: error, warning, log"));
                    return;
                }
            }

            int capturedCount = count;
            string capturedFilter = filter;

            string json = MainThreadQueue.Dispatch(() =>
            {
                var entries = LogBuffer.GetEntries(capturedCount, capturedFilter);

                var sb = new StringBuilder();
                sb.Append("{\"logs\":[");
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    var e = entries[i];
                    sb.Append("{");
                    sb.Append($"\"message\":\"{McpResponse.Escape(e.Message)}\",");
                    sb.Append($"\"stackTrace\":\"{McpResponse.Escape(e.StackTrace)}\",");
                    sb.Append($"\"type\":\"{e.Type}\",");
                    sb.Append($"\"timestamp\":{e.Timestamp}");
                    sb.Append("}");
                }
                sb.Append("]}");

                return McpResponse.Ok(sb.ToString());
            });

            CompileHandler.Send(res, 200, json);
        }
    }
}
