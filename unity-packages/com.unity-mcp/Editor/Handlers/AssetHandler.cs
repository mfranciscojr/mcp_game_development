// Handlers/AssetHandler.cs
// GET /assets?query=<search>[&type=<TypeName>][&count=25]
using System;
using System.Net;
using System.Text;
using UnityEditor;

namespace UnityMCP.Handlers
{
    public static class AssetHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string query = req.QueryString["query"];
            string type  = req.QueryString["type"];
            int count    = 25;

            if (string.IsNullOrWhiteSpace(query))
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Missing required query param: query"));
                return;
            }

            if (req.QueryString["count"] != null)
            {
                if (!int.TryParse(req.QueryString["count"], out count) || count <= 0)
                {
                    CompileHandler.Send(res, 400, McpResponse.Error("count must be a positive integer"));
                    return;
                }
                if (count > 100) count = 100;
            }

            int capturedCount = count;

            string json = MainThreadQueue.Dispatch(() =>
            {
                string filter = query;
                if (!string.IsNullOrEmpty(type))
                    filter += $" t:{type}";

                string[] guids = AssetDatabase.FindAssets(filter);
                bool truncated = guids.Length > capturedCount;
                int resultCount = Math.Min(guids.Length, capturedCount);

                var sb = new StringBuilder();
                sb.Append("{\"assets\":[");

                for (int i = 0; i < resultCount; i++)
                {
                    if (i > 0) sb.Append(",");
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    Type assetType = AssetDatabase.GetMainAssetTypeAtPath(path);
                    string typeName = assetType != null ? assetType.Name : "Unknown";

                    sb.Append("{");
                    sb.Append($"\"path\":\"{McpResponse.Escape(path)}\",");
                    sb.Append($"\"type\":\"{McpResponse.Escape(typeName)}\",");
                    sb.Append($"\"guid\":\"{McpResponse.Escape(guids[i])}\"");
                    sb.Append("}");
                }

                sb.Append("],");
                sb.Append($"\"truncated\":{truncated.ToString().ToLower()}");
                sb.Append("}");

                return McpResponse.Ok(sb.ToString());
            });

            CompileHandler.Send(res, 200, json);
        }
    }
}
