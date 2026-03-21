// GameObjectFinder.cs
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityMCP
{
    /// <summary>
    /// Finds GameObjects by slash-separated path, including inactive objects.
    /// Must be called on the main thread (inside MainThreadQueue.Dispatch).
    /// </summary>
    public static class GameObjectFinder
    {
        /// <summary>
        /// Finds a GameObject by name or slash-separated path (e.g. "Canvas/Panel/Button").
        /// Searches all root objects in the active scene, including inactive ones.
        /// Returns null if not found.
        /// </summary>
        public static GameObject Find(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            var scene = SceneManager.GetActiveScene();
            var roots = new List<GameObject>();
            scene.GetRootGameObjects(roots);

            // Split into segments: first segment matches a root, rest resolved via transform.Find
            int slashIndex = path.IndexOf('/');
            string rootName = slashIndex < 0 ? path : path.Substring(0, slashIndex);
            string childPath = slashIndex < 0 ? null : path.Substring(slashIndex + 1);

            foreach (var root in roots)
            {
                if (root.name != rootName) continue;

                if (childPath == null)
                    return root;

                // transform.Find works on inactive children
                var child = root.transform.Find(childPath);
                return child != null ? child.gameObject : null;
            }

            return null;
        }
    }
}
