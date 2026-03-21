// Handlers/GameObjectHandler.cs
// GET /gameobject?name=<GameObject path>[&component=<TypeName>]
//
// Without `component`: returns the list of component type names on the object (same as /scene but for one object).
// With `component`:    returns the field and property values of that component, serialized via reflection.
//
// `name` uses the same slash-separated path syntax as GameObject.Find (e.g. "Canvas/Panel/Button").
using System;
using System.Collections;
using System.Net;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace UnityMCP.Handlers
{
    public static class GameObjectHandler
    {
        // How deep we follow object/struct references before printing the type name instead
        private const int MaxReflectionDepth = 2;

        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string objName    = req.QueryString["name"];
            string compName   = req.QueryString["component"]; // optional

            if (string.IsNullOrWhiteSpace(objName))
            {
                CompileHandler.Send(res, 400, McpResponse.Error("Missing required query param: name"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                var go = GameObjectFinder.Find(objName);
                if (go == null)
                    return McpResponse.Error($"GameObject not found: {objName}");

                if (string.IsNullOrWhiteSpace(compName))
                    return ListComponents(go);

                return SerializeComponent(go, compName);
            });

            int status = json.Contains("\"success\":false") ? 404 : 200;
            CompileHandler.Send(res, status, json);
        }

        // ── component list ────────────────────────────────────────────────────

        private static string ListComponents(GameObject go)
        {
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append($"\"name\":\"{McpResponse.Escape(go.name)}\",");
            sb.Append("\"components\":[");

            bool first = true;
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                if (!first) sb.Append(",");
                first = false;
                sb.Append($"\"{McpResponse.Escape(comp.GetType().Name)}\"");
            }

            sb.Append("]}");
            return McpResponse.Ok(sb.ToString());
        }

        // ── component serialization ───────────────────────────────────────────

        private static string SerializeComponent(GameObject go, string typeName)
        {
            Component found = null;
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp != null &&
                    string.Equals(comp.GetType().Name, typeName, StringComparison.OrdinalIgnoreCase))
                {
                    found = comp;
                    break;
                }
            }

            if (found == null)
                return McpResponse.Error($"Component '{typeName}' not found on '{go.name}'");

            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append($"\"gameObject\":\"{McpResponse.Escape(go.name)}\",");
            sb.Append($"\"component\":\"{McpResponse.Escape(found.GetType().Name)}\",");
            sb.Append("\"fields\":{");
            AppendMembers(sb, found, found.GetType(), 0);
            sb.Append("}}");

            return McpResponse.Ok(sb.ToString());
        }

        // ── reflection helpers ────────────────────────────────────────────────

        private static void AppendMembers(StringBuilder sb, object obj, Type type, int depth)
        {
            bool first = true;

            // Public instance fields
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!first) sb.Append(",");
                first = false;
                sb.Append($"\"{McpResponse.Escape(field.Name)}\":");
                AppendValue(sb, SafeGet(() => field.GetValue(obj)), field.FieldType, depth);
            }

            // Public instance properties (readable, no index parameters)
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanRead || prop.GetIndexParameters().Length > 0) continue;
                if (!first) sb.Append(",");
                first = false;
                sb.Append($"\"{McpResponse.Escape(prop.Name)}\":");
                AppendValue(sb, SafeGet(() => prop.GetValue(obj)), prop.PropertyType, depth);
            }
        }

        private static void AppendValue(StringBuilder sb, object value, Type declaredType, int depth)
        {
            if (value == null)      { sb.Append("null"); return; }
            if (value is bool b)    { sb.Append(b ? "true" : "false"); return; }
            if (value is string s)  { sb.Append($"\"{McpResponse.Escape(s)}\""); return; }
            if (IsNumeric(value))   { sb.Append(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)); return; }

            // Enum
            if (value is Enum)      { sb.Append($"\"{McpResponse.Escape(value.ToString())}\""); return; }

            // Unity Object reference (don't recurse — just capture the name)
            if (value is UnityEngine.Object uObj)
            {
                sb.Append($"\"{McpResponse.Escape(uObj.name)}\"");
                return;
            }

            // Collections
            if (value is IList list)
            {
                sb.Append("[");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    AppendValue(sb, list[i], typeof(object), depth);
                }
                sb.Append("]");
                return;
            }

            // Struct / class with depth budget
            Type t = value.GetType();
            if (!t.IsPrimitive && depth < MaxReflectionDepth)
            {
                sb.Append("{");
                AppendMembers(sb, value, t, depth + 1);
                sb.Append("}");
                return;
            }

            // Fallback: ToString
            sb.Append($"\"{McpResponse.Escape(value.ToString())}\"");
        }

        private static bool IsNumeric(object v)
            => v is int || v is uint || v is long || v is ulong ||
               v is short || v is ushort || v is byte || v is sbyte ||
               v is float || v is double || v is decimal;

        private static object SafeGet(Func<object> getter)
        {
            try   { return getter(); }
            catch { return null; }
        }
    }
}
