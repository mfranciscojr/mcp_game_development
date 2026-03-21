// Handlers/CompileHandler.cs
using System.Net;
using System.Text;

namespace UnityMCP.Handlers
{
    public static class CompileHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string json = MainThreadQueue.Dispatch(() =>
            {
                var (isCompiling, errors, warnings) = CompileBuffer.GetState();

                var sb = new StringBuilder();
                sb.Append("{");
                sb.Append($"\"isCompiling\":{isCompiling.ToString().ToLower()},");

                AppendErrorArray(sb, "errors",   errors);
                sb.Append(",");
                AppendErrorArray(sb, "warnings", warnings);
                sb.Append("}");

                return McpResponse.Ok(sb.ToString());
            });

            Send(res, 200, json);
        }

        private static void AppendErrorArray(StringBuilder sb, string key, System.Collections.Generic.List<CompileError> list)
        {
            sb.Append($"\"{key}\":[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{");
                sb.Append($"\"message\":\"{McpResponse.Escape(list[i].Message)}\",");
                sb.Append($"\"file\":\"{McpResponse.Escape(list[i].File)}\",");
                sb.Append($"\"line\":{list[i].Line}");
                sb.Append("}");
            }
            sb.Append("]");
        }

        /// <summary>Shared response sender used by all handlers.</summary>
        public static void Send(HttpListenerResponse res, int statusCode, string body)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            res.StatusCode        = statusCode;
            res.ContentType       = "application/json";
            res.ContentLength64   = bytes.Length;
            res.OutputStream.Write(bytes, 0, bytes.Length);
            res.OutputStream.Close();
        }
    }
}
