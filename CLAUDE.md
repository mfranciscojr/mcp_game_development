# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What This Is

A Unity Editor package (`com.unity-mcp`) that exposes Unity Editor state to Claude Code via a local HTTP server on port 6400. The Node.js MCP server that wraps this HTTP API lives separately at `Office_Souls_2d/unity-mcp/`; Claude Code's MCP config in `~/.claude/settings.json` points to that Node.js server.

## Installing into a Unity Project

1. Unity → **Window → Package Manager** → **+** → **Add package from disk...**
2. Select `unity-packages/com.unity-mcp/package.json`
3. Confirm `[UnityMCP] Listening on port 6400` appears in the Console

Only one Unity project can hold port 6400 at a time. To disable without uninstalling, rename `Editor/` to `Editor~` inside the package folder.

## Package Structure

All C# lives under `unity-packages/com.unity-mcp/Editor/` in the `UnityMCP` namespace, Editor-only assembly (`UnityMCP.Editor.asmdef`):

- **`UnityMCPServer.cs`** — `[InitializeOnLoad]` entry point; starts `HttpListener` on port 6400, routes requests to handlers, stops cleanly on `AssemblyReloadEvents.beforeAssemblyReload`
- **`MainThreadQueue.cs`** — Cross-thread bridge; HTTP handler threads enqueue lambdas and block (up to 5 s) while `EditorApplication.update` drains them on the main thread
- **`CompileBuffer.cs`** — Subscribes to `CompilationPipeline` events; accumulates errors/warnings across assembly compilation; thread-safe via `lock`
- **`LogBuffer.cs`** — Subscribes to `Application.logMessageReceived`; ring buffer of 1 000 log entries; thread-safe via `lock`
- **`McpResponse.cs`** — Serialization helpers: `Ok(dataJson)` / `Error(message)` + manual JSON string escaping (no external JSON library)
- **`Handlers/CompileHandler.cs`** — `GET /compile`; also owns the shared `Send()` helper used by all handlers
- **`Handlers/LogHandler.cs`** — `GET /logs?count=N&filter=error|warning|log`
- **`Handlers/SceneHandler.cs`** — `GET /scene`; serializes active scene hierarchy (max 200 objects, depth 5)
- **`Handlers/PlayModeHandler.cs`** — `POST /playmode` with `{"action":"enter"|"exit"|"pause"}`
- **`Handlers/GameObjectHandler.cs`** — `GET /gameobject?name=<path>[&component=<TypeName>]`; without `component` returns the component list; with `component` reflects public fields and properties up to depth 2
- **`Handlers/SetComponentHandler.cs`** — `POST /setcomponent` with `{"name":"<path>","component":"<TypeName>","field":"<fieldName>","value":<jsonValue>}`; sets a public instance field via reflection; supports bool, numerics, string, enum, Vector2/3/4, Quaternion, Color; Undo-integrated
- **`GameObjectFinder.cs`** — Shared utility; finds GameObjects by `/`-separated path including inactive objects; uses `SceneManager.GetActiveScene().GetRootGameObjects()` + `transform.Find()`; must be called on main thread
- **`Handlers/GameObjectMutationHandler.cs`** — `POST /gameobject` with `{"action":"create"|"delete"|"duplicate"|"rename"|"setactive", "name":"<path>", ...}`; all actions Undo-integrated
- **`Handlers/ComponentHandler.cs`** — `POST /component` with `{"name":"<path>","action":"add"|"remove","component":"<TypeName>"}`; type lookup via `AppDomain.CurrentDomain.GetAssemblies()`; Undo-integrated
- **`Handlers/StatsHandler.cs`** — `GET /stats`; returns fps, frameTime (0 when not playing), memoryUsedMB, gcCollections, totalObjectCount
- **`Handlers/UndoHandler.cs`** — `POST /undo` with `{"action":"undo"|"redo"}`; calls `Undo.PerformUndo/PerformRedo`
- **`Handlers/ProjectHandler.cs`** — `GET /project`; returns productName, companyName, buildTarget, scriptingBackend, scenes in build settings
- **`Handlers/AssetHandler.cs`** — `GET /assets?query=<search>[&type=<TypeName>][&count=25]`; searches via `AssetDatabase.FindAssets`; max 100 results

## Key Architecture Constraints

- All Unity API calls (`EditorApplication`, `SceneManager`, etc.) **must** run on the main thread via `MainThreadQueue.Dispatch()`. The listener and handler methods run on background threads.
- JSON is built with `StringBuilder` — there is no `Newtonsoft.Json` or `System.Text.Json` dependency. Keep it that way; the package has no external references.
- `CompileBuffer.GetState()` and `LogBuffer.GetEntries()` use their own `lock` internally and can be called from `Dispatch` lambdas safely.
- The response envelope is always `{"success":bool,"data":<json>|null,"error":"string"|null}`.

## Aseprite MCP Server

TypeScript MCP server at `aseprite-mcp/` that enables Claude Code to create and edit Aseprite pixel art files.

### Architecture

```
Claude Code → @modelcontextprotocol/sdk (stdio) → aseprite-mcp
                                                        ↓
                               aseprite -b --script /tmp/mcp-xxxx.lua
                                                        ↓
                                           Lua script → JSON stdout
```

Each tool call generates a Lua script, spawns Aseprite in batch mode, and parses JSON from stdout. The source sprite is never modified unless the tool explicitly saves it.

### Key Files

- **`aseprite-mcp/src/aseprite.ts`** — Binary discovery (`ASEPRITE_PATH` env var or platform scan), `luaEscape()` helper, `runLua()` executor
- **`aseprite-mcp/src/lua-json.ts`** — `LUA_PREAMBLE` string prepended to every Lua script; contains JSON serializer, `jsonArray()`, `hexToColor()`, `ok()`/`fail()` helpers
- **`aseprite-mcp/src/tools/sprites.ts`** — create, open, save, info, resize
- **`aseprite-mcp/src/tools/layers.ts`** — list, create, delete, set properties, flatten
- **`aseprite-mcp/src/tools/frames.ts`** — list frames, create frame, list tags, create tag
- **`aseprite-mcp/src/tools/drawing.ts`** — pixel, line, rect, circle, flood fill
- **`aseprite-mcp/src/tools/palette.ts`** — get, set color, load
- **`aseprite-mcp/src/tools/export.ts`** — png, spritesheet, gif, slices
- **`aseprite-mcp/src/index.ts`** — MCP server entry point; registers all 26 tools with zod schemas

### Build

```bash
cd aseprite-mcp && npm run build
```

### Safety

All string parameters interpolated into Lua scripts are sanitized with `luaEscape()` before use. Never interpolate user-controlled strings directly into Lua without escaping.
