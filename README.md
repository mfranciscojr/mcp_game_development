# Unity MCP

A Unity Editor package that exposes Unity Editor state to Claude Code via a local HTTP server on port 6400, enabling Claude to inspect and control the Editor while you develop.

## What it provides

| MCP Tool | HTTP Endpoint | Description |
|---|---|---|
| `get_compile_status` | `GET /compile` | Is Unity compiling? Any errors or warnings? |
| `get_logs` | `GET /logs` | Recent console logs (filter by `error`/`warning`/`log`) |
| `get_scene_hierarchy` | `GET /scene` | Active scene as a JSON tree |
| `set_play_mode` | `POST /playmode` | Enter, exit, or pause Play Mode |
| `get_gameobject` | `GET /gameobject` | Component list or field/property values for a specific GameObject |
| `set_component` | `POST /setcomponent` | Set a public field on a component by name |
| `mutate_gameobject` | `POST /gameobject` | Create, delete, duplicate, rename, or toggle active on GameObjects |
| `modify_component` | `POST /component` | Add or remove a component by type name |
| `get_stats` | `GET /stats` | FPS, frame time, memory, GC collections, object count |
| `undo_redo` | `POST /undo` | Undo or redo the last Editor action |
| `get_project` | `GET /project` | Build target, product name, scenes in build, scripting backend |
| `search_assets` | `GET /assets` | Search project assets by name and type |

> All mutation endpoints integrate with Unity's Undo system — every change is Ctrl+Z reversible.

## Installation

1. Open Unity → **Window → Package Manager**
2. Click **+** → **Add package from disk...**
3. Select `unity-packages/com.unity-mcp/package.json`
4. Wait for compilation — `[UnityMCP] Listening on port 6400` will appear in the Console

The server starts automatically on every Editor launch and stops cleanly on domain reload or close.

> **Note:** Only one Unity project can hold port 6400 at a time. To disable without uninstalling, rename `Editor/` to `Editor~` inside the package folder.

## Architecture

```
Claude Code  ←→  Node.js MCP server (Office_Souls_2d/unity-mcp/)
                        ↕  HTTP  (localhost:6400)
              Unity Editor package (this repo)
```

The Unity package (`unity-packages/com.unity-mcp/`) is an Editor-only C# assembly. It runs an `HttpListener` on a background thread and dispatches all Unity API calls to the main thread via `EditorApplication.update`.

## Repository layout

```
unity-packages/
  com.unity-mcp/
    Editor/
      UnityMCPServer.cs     # HTTP listener, request routing
      MainThreadQueue.cs    # Background → main thread dispatch
      CompileBuffer.cs      # Tracks compile errors/warnings
      LogBuffer.cs          # Ring buffer of 1000 log entries
      McpResponse.cs        # JSON envelope helpers
      GameObjectFinder.cs   # Shared utility — finds active+inactive GameObjects by path
      Handlers/
        CompileHandler.cs   # GET /compile
        LogHandler.cs       # GET /logs
        SceneHandler.cs     # GET /scene
        PlayModeHandler.cs  # POST /playmode
        GameObjectHandler.cs          # GET /gameobject
        SetComponentHandler.cs        # POST /setcomponent
        GameObjectMutationHandler.cs  # POST /gameobject
        ComponentHandler.cs           # POST /component
        StatsHandler.cs               # GET /stats
        UndoHandler.cs                # POST /undo
        ProjectHandler.cs             # GET /project
        AssetHandler.cs               # GET /assets
```

## Requirements

- Unity 2021.3 or later
- The companion Node.js MCP server configured in `~/.claude/settings.json`
