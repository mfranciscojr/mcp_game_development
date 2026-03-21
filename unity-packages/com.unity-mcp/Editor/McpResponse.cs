// McpResponse.cs
namespace UnityMCP
{
    public static class McpResponse
    {
        public static string Ok(string dataJson)
            => $"{{\"success\":true,\"data\":{dataJson},\"error\":null}}";

        public static string Error(string message)
            => $"{{\"success\":false,\"data\":null,\"error\":\"{Escape(message)}\"}}";

        /// <summary>Escapes a string for embedding inside a JSON double-quoted value.</summary>
        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new System.Text.StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"':  sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n");  break;
                    case '\r': sb.Append("\\r");  break;
                    case '\t': sb.Append("\\t");  break;
                    case '\b': sb.Append("\\b");  break;
                    case '\f': sb.Append("\\f");  break;
                    default:
                        if (c < 0x20)
                            sb.Append($"\\u{(int)c:x4}");
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
