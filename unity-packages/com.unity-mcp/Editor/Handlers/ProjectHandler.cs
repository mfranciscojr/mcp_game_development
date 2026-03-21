// Handlers/ProjectHandler.cs
// GET /project
using System.Net;
using System.Text;
using UnityEditor;

namespace UnityMCP.Handlers
{
    public static class ProjectHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string json = MainThreadQueue.Dispatch(() =>
            {
                var sb = new StringBuilder();
                sb.Append("{");
                sb.Append($"\"productName\":\"{McpResponse.Escape(PlayerSettings.productName)}\",");
                sb.Append($"\"companyName\":\"{McpResponse.Escape(PlayerSettings.companyName)}\",");
                sb.Append($"\"buildTarget\":\"{McpResponse.Escape(EditorUserBuildSettings.activeBuildTarget.ToString())}\",");
                sb.Append($"\"scriptingBackend\":\"{McpResponse.Escape(PlayerSettings.GetScriptingBackend(EditorUserBuildSettings.selectedBuildTargetGroup).ToString())}\",");

                sb.Append("\"scenes\":[");
                var scenes = EditorBuildSettings.scenes;
                for (int i = 0; i < scenes.Length; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append("{");
                    sb.Append($"\"path\":\"{McpResponse.Escape(scenes[i].path)}\",");
                    sb.Append($"\"enabled\":{scenes[i].enabled.ToString().ToLower()}");
                    sb.Append("}");
                }
                sb.Append("]");

                sb.Append("}");
                return McpResponse.Ok(sb.ToString());
            });

            CompileHandler.Send(res, 200, json);
        }
    }
}
