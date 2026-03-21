// Handlers/SetComponentHandler.cs
// POST /setcomponent
// Body: {"name":"<GameObject path>","component":"<TypeName>","field":"<fieldName>","value":<jsonValue>}
//
// Sets a public instance field on a component by name using reflection.
// The JSON value is coerced to the field's declared type.
// Only fields are supported (not properties) to keep mutation intentional.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityMCP.Handlers
{
    public static class SetComponentHandler
    {
        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string body;
            using (var reader = new StreamReader(req.InputStream, Encoding.UTF8))
                body = reader.ReadToEnd();

            if (!TryParseRequest(body, out string objName, out string compName, out string fieldName, out string rawValue))
            {
                CompileHandler.Send(res, 400, McpResponse.Error(
                    "Body must be JSON with string fields: name, component, field, value"));
                return;
            }

            string json = MainThreadQueue.Dispatch(() =>
            {
                var go = GameObjectFinder.Find(objName);
                if (go == null)
                    return McpResponse.Error($"GameObject not found: {objName}");

                Component comp = null;
                foreach (var c in go.GetComponents<Component>())
                {
                    if (c != null && string.Equals(c.GetType().Name, compName, StringComparison.OrdinalIgnoreCase))
                    { comp = c; break; }
                }
                if (comp == null)
                    return McpResponse.Error($"Component '{compName}' not found on '{go.name}'");

                var field = comp.GetType().GetField(fieldName,
                    BindingFlags.Public | BindingFlags.Instance);
                if (field == null)
                    return McpResponse.Error($"Public field '{fieldName}' not found on '{compName}'");

                object converted;
                try   { converted = ConvertValue(rawValue, field.FieldType); }
                catch (Exception ex) { return McpResponse.Error($"Cannot convert value: {ex.Message}"); }

                Undo.RecordObject(comp, "MCP: set field");
                field.SetValue(comp, converted);

                string result = $"{{\"gameObject\":\"{McpResponse.Escape(go.name)}\"," +
                                $"\"component\":\"{McpResponse.Escape(comp.GetType().Name)}\"," +
                                $"\"field\":\"{McpResponse.Escape(field.Name)}\"," +
                                $"\"value\":{rawValue}}}";
                return McpResponse.Ok(result);
            });

            int status = json.Contains("\"success\":false") ? 400 : 200;
            CompileHandler.Send(res, status, json);
        }

        // ── type coercion ─────────────────────────────────────────────────────

        private static object ConvertValue(string raw, Type target)
        {
            // Unwrap nullable
            Type t = Nullable.GetUnderlyingType(target) ?? target;

            // null literal
            if (raw == "null") return null;

            // bool
            if (t == typeof(bool))
                return raw == "true";

            // numeric primitives
            if (t == typeof(int))    return int.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(uint))   return uint.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(long))   return long.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(ulong))  return ulong.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(short))  return short.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(ushort)) return ushort.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(byte))   return byte.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(sbyte))  return sbyte.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(float))  return float.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
            if (t == typeof(double)) return double.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);

            // string — strip surrounding quotes
            if (t == typeof(string)) return StripQuotes(raw);

            // enum — accept numeric or name string
            if (t.IsEnum)
            {
                string s = StripQuotes(raw);
                return Enum.Parse(t, s, ignoreCase: true);
            }

            // Vector2 — [x,y]
            if (t == typeof(Vector2))
            {
                var nums = ParseNumberArray(raw);
                if (nums.Length < 2) throw new Exception("Vector2 requires [x,y]");
                return new Vector2(nums[0], nums[1]);
            }

            // Vector3 — [x,y,z]
            if (t == typeof(Vector3))
            {
                var nums = ParseNumberArray(raw);
                if (nums.Length < 3) throw new Exception("Vector3 requires [x,y,z]");
                return new Vector3(nums[0], nums[1], nums[2]);
            }

            // Vector4 / Quaternion — [x,y,z,w]
            if (t == typeof(Vector4))
            {
                var nums = ParseNumberArray(raw);
                if (nums.Length < 4) throw new Exception("Vector4 requires [x,y,z,w]");
                return new Vector4(nums[0], nums[1], nums[2], nums[3]);
            }
            if (t == typeof(Quaternion))
            {
                var nums = ParseNumberArray(raw);
                if (nums.Length < 4) throw new Exception("Quaternion requires [x,y,z,w]");
                return new Quaternion(nums[0], nums[1], nums[2], nums[3]);
            }

            // Color — [r,g,b] or [r,g,b,a]  (0–1 floats)
            if (t == typeof(Color))
            {
                var nums = ParseNumberArray(raw);
                if (nums.Length < 3) throw new Exception("Color requires [r,g,b] or [r,g,b,a]");
                return nums.Length >= 4
                    ? new Color(nums[0], nums[1], nums[2], nums[3])
                    : new Color(nums[0], nums[1], nums[2]);
            }

            throw new Exception($"Unsupported field type: {t.Name}");
        }

        // ── tiny parsers ──────────────────────────────────────────────────────

        private static string StripQuotes(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                s = s.Substring(1, s.Length - 2);
            return s;
        }

        // Extracts all numbers from a JSON array like [1,2.5,3]
        private static float[] ParseNumberArray(string raw)
        {
            var matches = Regex.Matches(raw, @"-?[\d]+(?:\.[\d]+)?(?:[eE][+-]?[\d]+)?");
            var result  = new float[matches.Count];
            for (int i = 0; i < matches.Count; i++)
                result[i] = float.Parse(matches[i].Value, System.Globalization.CultureInfo.InvariantCulture);
            return result;
        }

        // Minimal JSON parse for the four required string/any fields.
        // Extracts "name", "component", "field" as quoted strings and "value" as raw JSON token.
        private static bool TryParseRequest(string json,
            out string name, out string component, out string field, out string value)
        {
            name = component = field = value = null;
            if (string.IsNullOrWhiteSpace(json)) return false;

            name      = ExtractString(json, "name");
            component = ExtractString(json, "component");
            field     = ExtractString(json, "field");
            value     = ExtractRawValue(json, "value");

            return name != null && component != null && field != null && value != null;
        }

        // Extracts the string value of "key":"<value>"
        private static string ExtractString(string json, string key)
        {
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        // Extracts the raw JSON token after "key": (string, number, bool, array, object)
        private static string ExtractRawValue(string json, string key)
        {
            var m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*");
            if (!m.Success) return null;

            int start = m.Index + m.Length;
            if (start >= json.Length) return null;

            char first = json[start];

            // quoted string
            if (first == '"')
            {
                var sm = Regex.Match(json.Substring(start), "^\"(?:[^\"\\\\]|\\\\.)*\"");
                return sm.Success ? sm.Value : null;
            }

            // array
            if (first == '[')
            {
                int depth = 0, i = start;
                for (; i < json.Length; i++)
                {
                    if (json[i] == '[') depth++;
                    else if (json[i] == ']') { if (--depth == 0) return json.Substring(start, i - start + 1); }
                }
                return null;
            }

            // object
            if (first == '{')
            {
                int depth = 0, i = start;
                for (; i < json.Length; i++)
                {
                    if (json[i] == '{') depth++;
                    else if (json[i] == '}') { if (--depth == 0) return json.Substring(start, i - start + 1); }
                }
                return null;
            }

            // primitive (number / bool / null) — read until delimiter
            {
                var pm = Regex.Match(json.Substring(start), @"^[^\s,}\]]+");
                return pm.Success ? pm.Value : null;
            }
        }
    }
}
