// UnityMCPServer.cs
using System;
using System.Net;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityMCP.Handlers;

namespace UnityMCP
{
    [InitializeOnLoad]
    public static class UnityMCPServer
    {
        private static HttpListener _listener;
        private static Thread       _listenerThread;
        private const  string       Prefix = "http://localhost:6400/";

        static UnityMCPServer()
        {
            // Stop before domain reload so port is freed before [InitializeOnLoad] runs again
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            Start();
        }

        private static void Start()
        {
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add(Prefix);
                _listener.Start();

                _listenerThread = new Thread(ListenLoop)
                {
                    IsBackground = true,
                    Name         = "UnityMCP-Listener"
                };
                _listenerThread.Start();

                Debug.Log("[UnityMCP] Listening on port 6400");
            }
            catch (Exception ex)
            {
                // ErrorCode 183 = ERROR_ALREADY_EXISTS on Windows; message check covers Mac
                if (ex is HttpListenerException hle &&
                    (hle.ErrorCode == 183 || hle.Message.Contains("already") || hle.Message.Contains("in use")))
                {
                    Debug.LogError("[UnityMCP] Failed to start: port 6400 already in use");
                }
                else
                {
                    Debug.LogError($"[UnityMCP] Failed to start: {ex.Message}");
                }
            }
        }

        private static void Stop()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            try { _listener?.Stop(); _listener?.Close(); } catch { /* ignore */ }
            _listener = null;
        }

        private static void ListenLoop()
        {
            while (_listener != null && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = _listener.GetContext(); // blocks until a request arrives
                }
                catch
                {
                    break; // listener was stopped
                }

                // Handle each request on a thread-pool thread
                ThreadPool.QueueUserWorkItem(_ => HandleRequest(ctx));
            }
        }

        private static void HandleRequest(HttpListenerContext ctx)
        {
            var req    = ctx.Request;
            var res    = ctx.Response;
            string path   = req.Url.AbsolutePath.TrimEnd('/').ToLower();
            string method = req.HttpMethod.ToUpper();

            try
            {
                if      (path == "/compile"      && method == "GET")  CompileHandler.Handle(req, res);
                else if (path == "/logs"         && method == "GET")  LogHandler.Handle(req, res);
                else if (path == "/scene"        && method == "GET")  SceneHandler.Handle(req, res);
                else if (path == "/playmode"     && method == "POST") PlayModeHandler.Handle(req, res);
                else if (path == "/gameobject"   && method == "GET")  GameObjectHandler.Handle(req, res);
                else if (path == "/gameobject"   && method == "POST") GameObjectMutationHandler.Handle(req, res);
                else if (path == "/setcomponent" && method == "POST") SetComponentHandler.Handle(req, res);
                else if (path == "/component"    && method == "POST") ComponentHandler.Handle(req, res);
                else if (path == "/stats"        && method == "GET")  StatsHandler.Handle(req, res);
                else if (path == "/undo"         && method == "POST") UndoHandler.Handle(req, res);
                else if (path == "/project"      && method == "GET")  ProjectHandler.Handle(req, res);
                else if (path == "/assets"       && method == "GET")  AssetHandler.Handle(req, res);
                else    CompileHandler.Send(res, 404, McpResponse.Error("Not found"));
            }
            catch (Exception ex)
            {
                try { CompileHandler.Send(res, 500, McpResponse.Error(ex.Message)); }
                catch { /* response already closed */ }
            }
        }
    }
}
