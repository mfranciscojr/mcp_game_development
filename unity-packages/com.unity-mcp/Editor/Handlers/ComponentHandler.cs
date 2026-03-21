// Handlers/ComponentHandler.cs
// POST /component
// Body: {"name":"<path>","action":"add"|"remove","component":"<TypeName>"}
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityMCP.Handlers
{
    public static class ComponentHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            string objName  = ExtractString(body, "name");
            string action   = ExtractString(body, "action");
            string compName = ExtractString(body, "component");

            if (string.IsNullOrEmpty(objName) || string.IsNullOrEmpty(action) || string.IsNullOrEmpty(compName))
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Missing required fields: name, action, component"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                var go = GameObjectFinder.Find(objName);
                if (go == null)
                    return McpResponse.Error($"GameObject not found: {objName}");

                switch (action.ToLower())
                {
                    case "add":    return DoAdd(go, compName);
                    case "remove": return DoRemove(go, compName);
                    default:       return McpResponse.Error("Unknown action. Use: add, remove");
                }
            });

            int status = json.Contains("\"success\":false") ? 400 : 200;
            CompileHandler.Send(res, status, json);
        }

        private static string DoAdd(GameObject go, string typeName)
        {
            Type type = FindType(typeName);
            if (type == null)
                return McpResponse.Error($"Type not found: {typeName}");

            if (!typeof(Component).IsAssignableFrom(type))
                return McpResponse.Error($"Type '{typeName}' is not a Component");

            var comp = Undo.AddComponent(go, type);
            return McpResponse.Ok(
                $"{{\"gameObject\":\"{McpResponse.Escape(go.name)}\"," +
                $"\"component\":\"{McpResponse.Escape(comp.GetType().Name)}\"," +
                $"\"action\":\"add\"}}");
        }

        private static string DoRemove(GameObject go, string typeName)
        {
            Component found = null;
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null) continue; // skip missing scripts
                if (string.Equals(c.GetType().Name, typeName, StringComparison.OrdinalIgnoreCase))
                { found = c; break; }
            }

            if (found == null)
                return McpResponse.Error($"Component '{typeName}' not found on '{go.name}'");

            Undo.DestroyObjectImmediate(found);
            return McpResponse.Ok(
                $"{{\"gameObject\":\"{McpResponse.Escape(go.name)}\"," +
                $"\"component\":\"{McpResponse.Escape(typeName)}\"," +
                $"\"action\":\"remove\"}}");
        }

        private static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (var t in asm.GetTypes())
                {
                    if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
                        return t;
                }
            }
            return null;
        }

        private static string ExtractString(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }
    }
}
