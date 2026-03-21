// Handlers/SceneHandler.cs
using System.Collections.Generic;
using System.Net;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityMCP.Handlers
{
    public static class SceneHandler
    {
        private const int MaxObjects = 200;
        private const int MaxDepth   = 5;

        public static void Handle(HttpListenerRequest req, HttpListenerResponse res)
        {
            string json = MainThreadQueue.Dispatch(() =>
            {
                var scene = SceneManager.GetActiveScene();

                int objectCount = 0;
                bool anyTruncated = false;
                var sb = new StringBuilder();

                sb.Append("{");
                sb.Append($"\"sceneName\":\"{McpResponse.Escape(scene.name)}\",");

                var roots = new List<GameObject>();
                scene.GetRootGameObjects(roots);

                var rootsSb = new StringBuilder();
                bool firstRoot = true;

                foreach (var root in roots)
                {
                    if (objectCount >= MaxObjects) { anyTruncated = true; break; }
                    if (!firstRoot) rootsSb.Append(",");
                    firstRoot = false;
                    SerializeObject(root, 0, rootsSb, ref objectCount, ref anyTruncated);
                }

                sb.Append($"\"truncated\":{anyTruncated.ToString().ToLower()},");
                sb.Append("\"objects\":[");
                sb.Append(rootsSb);
                sb.Append("]}");

                return McpResponse.Ok(sb.ToString());
            });

            CompileHandler.Send(res, 200, json);
        }

        private static void SerializeObject(
            GameObject obj, int depth, StringBuilder sb,
            ref int count, ref bool anyTruncated)
        {
            count++;

            sb.Append("{");
            sb.Append($"\"name\":\"{McpResponse.Escape(obj.name)}\",");
            sb.Append($"\"active\":{obj.activeSelf.ToString().ToLower()},");
            sb.Append($"\"tag\":\"{McpResponse.Escape(obj.tag)}\",");
            sb.Append($"\"layer\":{obj.layer},");

            // Component type names
            var components = obj.GetComponents<Component>();
            sb.Append("\"components\":[");
            bool firstComp = true;
            foreach (var comp in components)
            {
                if (comp == null) continue;
                if (!firstComp) sb.Append(",");
                firstComp = false;
                sb.Append($"\"{McpResponse.Escape(comp.GetType().Name)}\"");
            }
            sb.Append("],");

            // Children
            bool childrenTruncated = false;
            var childrenSb = new StringBuilder();

            if (depth >= MaxDepth)
            {
                // Do not traverse deeper; mark truncated if there are children
                if (obj.transform.childCount > 0)
                {
                    childrenTruncated = true;
                    anyTruncated = true;
                }
            }
            else
            {
                bool firstChild = true;
                for (int i = 0; i < obj.transform.childCount; i++)
                {
                    if (count >= MaxObjects) { childrenTruncated = true; anyTruncated = true; break; }
                    if (!firstChild) childrenSb.Append(",");
                    firstChild = false;
                    SerializeObject(obj.transform.GetChild(i).gameObject, depth + 1,
                                    childrenSb, ref count, ref anyTruncated);
                }
            }

            sb.Append($"\"childrenTruncated\":{childrenTruncated.ToString().ToLower()},");
            sb.Append("\"children\":[");
            sb.Append(childrenSb);
            sb.Append("]}");
        }
    }
}
