# Unity MCP

Exposes Unity Editor state to Claude Code via a local HTTP server on port 6400.

## Tools available in Claude Code

| Tool | Description |
|---|---|
| `get_compile_status` | Is Unity compiling? Any errors or warnings? |
| `get_logs` | Recent console logs (filter by error/warning/log) |
| `get_scene_hierarchy` | Active scene as a JSON tree |
| `set_play_mode` | Enter, exit, or pause Play Mode |
| `get_gameobject` | Component list or field/property values for a specific GameObject |
| `set_component` | Set a public field on a component by name |
| `mutate_gameobject` | Create, delete, duplicate, rename, or toggle active on GameObjects |
| `modify_component` | Add or remove a component by type name |
| `get_stats` | FPS, frame time, memory, GC collections, object count |
| `undo_redo` | Undo or redo the last Editor action |
| `get_project` | Build target, product name, scenes in build, scripting backend |
| `search_assets` | Search project assets by name and type |

All mutation tools integrate with Unity Undo — changes are Ctrl+Z reversible.

## Adding to a new Unity project

1. Open Unity → **Window → Package Manager**
2. Click **+** → **Add package from disk...**
3. Select: `~/unity-packages/com.unity-mcp/package.json`
4. Wait for compilation — you'll see `[UnityMCP] Listening on port 6400` in the Console

## Stopping the server

The server stops automatically when Unity closes or recompiles.
To disable manually: rename `Editor/` to `Editor~` inside the package folder — Unity will ignore it.

## Notes

- Only one Unity project can hold port 6400 at a time
- The Node.js MCP server lives separately at `Office_Souls_2d/unity-mcp/`
- Claude Code's MCP config in `~/.claude/settings.json` points at the Node.js server — no changes needed there
