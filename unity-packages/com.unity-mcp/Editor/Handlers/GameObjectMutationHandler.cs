// Handlers/GameObjectMutationHandler.cs
// POST /gameobject
// Body: {"action":"create"|"delete"|"duplicate"|"rename"|"setactive", "name":"<path>", ...}
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityMCP.Handlers
{
    public static class GameObjectMutationHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            string action  = ExtractString(body, "action");
            string objName = ExtractString(body, "name");

            if (string.IsNullOrEmpty(action))
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Missing required field: action"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                switch (action.ToLower())
                {
                    case "create":    return DoCreate(body, objName);
                    case "delete":    return DoDelete(objName);
                    case "duplicate": return DoDuplicate(objName);
                    case "rename":    return DoRename(body, objName);
                    case "setactive": return DoSetActive(body, objName);
                    default:          return McpResponse.Error("Unknown action. Use: create, delete, duplicate, rename, setactive");
                }
            });

            int status = json.Contains("\"success\":false") ? 400 : 200;
            CompileHandler.Send(res, status, json);
        }

        private static string DoCreate(string body, string name)
        {
            string parentPath = ExtractString(body, "parent");
            var go = new GameObject(string.IsNullOrEmpty(name) ? "New GameObject" : name);
            Undo.RegisterCreatedObjectUndo(go, "MCP: create");

            if (!string.IsNullOrEmpty(parentPath))
            {
                var parent = GameObjectFinder.Find(parentPath);
                if (parent == null)
                {
                    Undo.DestroyObjectImmediate(go);
                    return McpResponse.Error($"Parent not found: {parentPath}");
                }
                go.transform.SetParent(parent.transform, false);
            }

            return McpResponse.Ok($"{{\"name\":\"{McpResponse.Escape(go.name)}\",\"action\":\"create\"}}");
        }

        private static string DoDelete(string name)
        {
            if (string.IsNullOrEmpty(name))
                return McpResponse.Error("Missing required field: name");

            var go = GameObjectFinder.Find(name);
            if (go == null)
                return McpResponse.Error($"GameObject not found: {name}");

            Undo.DestroyObjectImmediate(go);
            return McpResponse.Ok($"{{\"name\":\"{McpResponse.Escape(name)}\",\"action\":\"delete\"}}");
        }

        private static string DoDuplicate(string name)
        {
            if (string.IsNullOrEmpty(name))
                return McpResponse.Error("Missing required field: name");

            var go = GameObjectFinder.Find(name);
            if (go == null)
                return McpResponse.Error($"GameObject not found: {name}");

            var clone = Object.Instantiate(go);
            clone.transform.SetParent(go.transform.parent, false);
            Undo.RegisterCreatedObjectUndo(clone, "MCP: duplicate");

            return McpResponse.Ok($"{{\"name\":\"{McpResponse.Escape(clone.name)}\",\"action\":\"duplicate\"}}");
        }

        private static string DoRename(string body, string name)
        {
            if (string.IsNullOrEmpty(name))
                return McpResponse.Error("Missing required field: name");

            string newName = ExtractString(body, "newName");
            if (string.IsNullOrEmpty(newName))
                return McpResponse.Error("Missing required field: newName");

            var go = GameObjectFinder.Find(name);
            if (go == null)
                return McpResponse.Error($"GameObject not found: {name}");

            Undo.RecordObject(go, "MCP: rename");
            go.name = newName;

            return McpResponse.Ok($"{{\"name\":\"{McpResponse.Escape(go.name)}\",\"action\":\"rename\"}}");
        }

        private static string DoSetActive(string body, string name)
        {
            if (string.IsNullOrEmpty(name))
                return McpResponse.Error("Missing required field: name");

            string activeRaw = ExtractRawValue(body, "active");
            if (activeRaw == null)
                return McpResponse.Error("Missing required field: active");

            bool active = activeRaw.Trim() == "true";

            var go = GameObjectFinder.Find(name);
            if (go == null)
                return McpResponse.Error($"GameObject not found: {name}");

            Undo.RecordObject(go, "MCP: setactive");
            go.SetActive(active);

            return McpResponse.Ok($"{{\"name\":\"{McpResponse.Escape(go.name)}\",\"action\":\"setactive\"}}");
        }

        // ── minimal JSON parsers (same pattern as SetComponentHandler) ────────

        private static string ExtractString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static string ExtractRawValue(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*");
            if (!m.Success) return null;
            int start = m.Index + m.Length;
            if (start >= json.Length) return null;
            var pm = Regex.Match(json.Substring(start), @"^[^\s,}\]]+");
            return pm.Success ? pm.Value : null;
        }
    }
}
