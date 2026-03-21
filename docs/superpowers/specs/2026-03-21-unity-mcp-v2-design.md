# Unity MCP v2 — Improvements Design Spec

**Date**: 2026-03-21
**Status**: Draft
**Scope**: 6 new endpoints, 1 shared utility, Undo integration, inactive GameObject support

## Context

The Unity MCP package (`com.unity-mcp`) exposes Unity Editor state to Claude Code via a local HTTP server on port 6400. It currently has 6 endpoints: compile status, logs, scene hierarchy, play mode control, gameobject inspection, and component field setting.

This design adds tools across three categories — scene authoring, debugging/iteration, and project awareness — plus cross-cutting improvements to the existing mutation tools.

## Cross-Cutting Improvements

### GameObjectFinder utility

A new `Editor/GameObjectFinder.cs` providing `GameObjectFinder.Find(string path)` that replaces all `GameObject.Find` calls.

**Behavior**:
- Walks all root GameObjects in the active scene via `SceneManager.GetActiveScene().GetRootGameObjects()`
- Resolves `/`-separated paths by traversing `transform.Find()` for child segments
- Finds both active and inactive GameObjects (unlike `GameObject.Find` which skips inactive)
- Returns `null` if not found
- Must be called on the main thread (inside `MainThreadQueue.Dispatch`)

**Callers updated**: `GameObjectHandler`, `SetComponentHandler`, and all new mutation handlers.

### Undo integration

All mutation endpoints call `Undo.RecordObject(target, "MCP: <description>")` before modifying state. This makes every Claude-initiated change reversible via Ctrl+Z in Unity.

Applies to:
- `SetComponentHandler` — before `field.SetValue`
- `GameObjectMutationHandler` — all actions
- `ComponentHandler` — add/remove

## New Endpoints

### POST /gameobject — Scene Authoring

**Handler**: `Editor/Handlers/GameObjectMutationHandler.cs`

**Request body**:
```json
{"action": "<action>", "name": "<path>", ...action-specific fields}
```

**Actions**:

| Action | Additional fields | Behavior |
|---|---|---|
| `create` | `parent` (optional path) | Creates empty GameObject. If `parent` set, parents it. Uses `Undo.RegisterCreatedObjectUndo`. Returns new object path/name. |
| `delete` | — | Finds object by `name`, destroys it via `Undo.DestroyObjectImmediate`. |
| `duplicate` | — | Finds object by `name`, duplicates via `Undo.RegisterCreatedObjectUndo` on the clone. Returns new object path/name. |
| `rename` | `newName` (string) | Finds object by `name`, renames via `Undo.RecordObject`. |
| `setactive` | `active` (bool) | Finds object by `name`, calls `SetActive`. Uses `Undo.RecordObject`. |

**Response**: `{"success":true,"data":{"name":"<name>","action":"<action>"},"error":null}`

**Error cases** (400): missing/invalid action, missing name, object not found, parent not found for create.

### POST /component — Scene Authoring

**Handler**: `Editor/Handlers/ComponentHandler.cs`

**Request body**:
```json
{"name": "<GameObject path>", "action": "add"|"remove", "component": "<TypeName>"}
```

**Behavior**:
- **add**: Looks up type by name across all loaded assemblies (`AppDomain.CurrentDomain.GetAssemblies()`). Uses `Undo.AddComponent(go, type)`. Returns the component type name.
- **remove**: Finds component instance on object (case-insensitive name match). Destroys via `Undo.DestroyObjectImmediate(component)`.

**Response**: `{"success":true,"data":{"gameObject":"<name>","component":"<TypeName>","action":"<action>"},"error":null}`

**Error cases** (400): missing fields, object not found, type not found (add), component not found on object (remove).

### GET /stats — Debugging

**Handler**: `Editor/Handlers/StatsHandler.cs`

**Query params**: None.

**Response**:
```json
{
  "success": true,
  "data": {
    "fps": float,
    "frameTime": float,
    "memoryUsedMB": float,
    "gcCollections": int,
    "totalObjectCount": int
  },
  "error": null
}
```

**Implementation**:
- `fps`: `1f / Time.unscaledDeltaTime` (0 if not in play mode)
- `frameTime`: `Time.unscaledDeltaTime` (0 if not in play mode)
- `memoryUsedMB`: `Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)`
- `gcCollections`: `GC.CollectionCount(0)` (gen-0 collections)
- `totalObjectCount`: `Resources.FindObjectsOfTypeAll<GameObject>().Length`

### POST /undo — Debugging

**Handler**: `Editor/Handlers/UndoHandler.cs`

**Request body**:
```json
{"action": "undo"|"redo"}
```

**Behavior**: Calls `Undo.PerformUndo()` or `Undo.PerformRedo()`.

**Response**: `{"success":true,"data":{"performed":"undo"|"redo"},"error":null}`

**Error cases** (400): missing/invalid action.

### GET /project — Project Awareness

**Handler**: `Editor/Handlers/ProjectHandler.cs`

**Query params**: None.

**Response**:
```json
{
  "success": true,
  "data": {
    "productName": "string",
    "companyName": "string",
    "buildTarget": "string",
    "scriptingBackend": "string",
    "scenes": [
      {"path": "string", "enabled": bool}
    ]
  },
  "error": null
}
```

**Implementation**:
- `productName`: `PlayerSettings.productName`
- `companyName`: `PlayerSettings.companyName`
- `buildTarget`: `EditorUserBuildSettings.activeBuildTarget.ToString()`
- `scriptingBackend`: `PlayerSettings.GetScriptingBackend(EditorUserBuildSettings.selectedBuildTargetGroup).ToString()`
- `scenes`: `EditorBuildSettings.scenes` array with path and enabled flag

### GET /assets — Project Awareness

**Handler**: `Editor/Handlers/AssetHandler.cs`

**Query params**:
- `query` (required): Search string passed to `AssetDatabase.FindAssets`
- `type` (optional): Type filter (e.g. "Prefab", "Sprite", "Material") — appended as `t:<type>` to the search filter
- `count` (optional, default 25, max 100): Number of results

**Response**:
```json
{
  "success": true,
  "data": {
    "assets": [
      {"path": "string", "type": "string", "guid": "string"}
    ],
    "truncated": bool
  },
  "error": null
}
```

**Implementation**:
- Builds filter string: `query` + ` t:<type>` if type is provided
- Calls `AssetDatabase.FindAssets(filter)`
- Converts GUIDs to paths via `AssetDatabase.GUIDToAssetPath`
- Gets type name via `AssetDatabase.GetMainAssetTypeAtPath(path).Name`
- Caps results at `count`; sets `truncated` to true if more results exist

**Error cases** (400): missing query param.

## Routing Changes

`UnityMCPServer.HandleRequest` adds these routes:

```
POST /gameobject   → GameObjectMutationHandler.Handle
POST /component    → ComponentHandler.Handle
GET  /stats        → StatsHandler.Handle
POST /undo         → UndoHandler.Handle
GET  /project      → ProjectHandler.Handle
GET  /assets       → AssetHandler.Handle
```

Note: `GET /gameobject` continues to route to the existing `GameObjectHandler` (read-only inspection). `POST /gameobject` routes to the new `GameObjectMutationHandler` (mutations).

## File Inventory

### New files (7 source + 7 meta = 14 files)

- `Editor/GameObjectFinder.cs` — shared find utility
- `Editor/Handlers/GameObjectMutationHandler.cs` — POST /gameobject
- `Editor/Handlers/ComponentHandler.cs` — POST /component
- `Editor/Handlers/StatsHandler.cs` — GET /stats
- `Editor/Handlers/UndoHandler.cs` — POST /undo
- `Editor/Handlers/ProjectHandler.cs` — GET /project
- `Editor/Handlers/AssetHandler.cs` — GET /assets

### Modified files (4 files)

- `Editor/UnityMCPServer.cs` — add 6 new routes
- `Editor/Handlers/GameObjectHandler.cs` — use `GameObjectFinder.Find`
- `Editor/Handlers/SetComponentHandler.cs` — use `GameObjectFinder.Find` + `Undo.RecordObject`
- `README.md` and `CLAUDE.md` — document new tools
