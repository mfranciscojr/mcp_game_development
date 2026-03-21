# Aseprite MCP Server — Design Spec

**Date**: 2026-03-21
**Status**: Draft
**Scope**: TypeScript MCP server for Aseprite via CLI batch mode, 26 tools

## Context

This is the second MCP tool in the `mcp_game_development` repo, alongside the Unity MCP package. It enables Claude Code to create, inspect, and manipulate pixel art assets in Aseprite — covering sprite management, layers, animation, drawing, palettes, and export.

## Architecture

**TypeScript MCP server** at `aseprite-mcp/` using `@modelcontextprotocol/sdk` with stdio transport.

**Execution model:** For each tool call:
1. Server generates a temporary Lua script tailored to the operation
2. Spawns `aseprite -b --script /tmp/mcp-xxxx.lua`
3. Lua script performs the work and `print()`s a JSON result to stdout
4. Server parses JSON and returns it as the MCP tool result
5. Temp script is cleaned up

**Aseprite binary discovery:** Checks `ASEPRITE_PATH` env var first, then scans:
- macOS: `/Applications/Aseprite.app/Contents/MacOS/aseprite`
- Linux: `~/.steam/steam/steamapps/common/Aseprite/aseprite`, `/usr/bin/aseprite`
- Windows: `C:\Program Files\Aseprite\aseprite.exe`, Steam path

Returns clear error with install guidance if not found.

**Lua ↔ TypeScript contract:**
- Every Lua script includes an inline JSON serializer (~30 lines) since Aseprite's Lua has no built-in `json.encode`
- Scripts always `print()` a JSON object: `{"success":true,"data":...}` or `{"success":false,"error":"message"}`
- TypeScript parses stdout as JSON; non-zero exit code or parse failure becomes a tool error

**Timeout:** 10 seconds per execution. Configurable via `ASEPRITE_TIMEOUT` env var.

**Error handling:**
- Non-zero exit code → tool error with stderr content
- Timeout → "Aseprite did not respond within N seconds"
- JSON parse failure → tool error with raw stdout for debugging
- Binary not found → error with install instructions

## Project Structure

```
aseprite-mcp/
  package.json
  tsconfig.json
  src/
    index.ts            # MCP server entry, tool registration, stdio transport
    aseprite.ts         # Binary discovery + Lua script execution engine
    lua-json.ts         # Exports the inline Lua JSON serializer string
    tools/
      sprites.ts        # create, open, save, info, resize
      layers.ts         # list, create, delete, set properties, flatten
      frames.ts         # list frames, create frame, list tags, create tag
      drawing.ts        # pixel, line, rect, circle, flood fill
      palette.ts        # get, set color, load
      export.ts         # png, spritesheet, gif, slices
```

## Tools (26 total)

### Sprites (5 tools)

**`create_sprite`**
- Params: `width` (int), `height` (int), `colorMode` (optional: "rgb"|"grayscale"|"indexed", default "rgb"), `savePath` (string)
- Lua: `local s = Sprite(w, h, ColorMode.RGB); s:saveAs(path)`
- Returns: `{path, width, height, colorMode}`

**`open_sprite`**
- Params: `path` (string)
- Lua: `local s = app.open(path)` then reads properties
- Returns: `{path, width, height, frames, layers, colorMode, paletteSize}`

**`save_sprite`**
- Params: `path` (string), `savePath` (optional, saves copy if provided)
- Lua: Opens file, calls `saveAs` or `saveCopyAs`
- Returns: `{path}`

**`get_sprite_info`**
- Params: `path` (string)
- Lua: Opens file, reads all metadata
- Returns: `{width, height, frames, layers: [{name, type, visible, opacity, blendMode}], tags: [{name, from, to}], slices: [{name, bounds}], colorMode, paletteSize}`

**`resize_sprite`**
- Params: `path` (string), `width` (int), `height` (int), `method` (optional: "nearest"|"bilinear", default "nearest")
- Lua: Opens, uses `app.command.SpriteSize{ui=false, width=w, height=h, method=method}` where method is passed as a string directly ("nearest" or "bilinear"), saves
- Returns: `{path, width, height}`

### Layers (5 tools)

**`list_layers`**
- Params: `path` (string)
- Lua: Opens, iterates `s.layers` recursively
- Returns: `{layers: [{name, type, visible, opacity, blendMode, children?}]}`

**`create_layer`**
- Params: `path` (string), `name` (string), `opacity` (optional int 0-255), `blendMode` (optional string)
- Lua: `s:newLayer()`, set properties, save
- Returns: `{name, opacity, blendMode}`

**`delete_layer`**
- Params: `path` (string), `name` (string)
- Lua: Find layer by name, `s:deleteLayer(layer)`, save
- Returns: `{deleted: name}`

**`set_layer_properties`**
- Params: `path` (string), `name` (string), `newName` (optional), `visible` (optional bool), `opacity` (optional int), `blendMode` (optional string)
- Lua: Find layer, set properties, save
- Returns: `{name, visible, opacity, blendMode}`

**`flatten_layers`**
- Params: `path` (string)
- Lua: `s:flatten()`, save
- Returns: `{path, layerCount: 1}`

### Frames & Tags (4 tools)

**`list_frames`**
- Params: `path` (string)
- Lua: Opens, iterates `s.frames`
- Returns: `{frameCount, frames: [{index, duration}]}`

**`create_frame`**
- Params: `path` (string), `copyFrom` (optional int — frame number to duplicate; if omitted, creates an empty frame at end via `app.command.NewFrame{ui=false, content="empty"}`)
- Lua: If `copyFrom` provided, `s:newFrame(s.frames[copyFrom])` (copies that frame and inserts after it). If omitted, `app.command.NewFrame{ui=false, content="empty"}` appends an empty frame.
- Returns: `{frameCount, newFrameIndex}`

**`list_tags`**
- Params: `path` (string)
- Lua: Iterates `s.tags`
- Returns: `{tags: [{name, fromFrame, toFrame, color, aniDir}]}`

**`create_tag`**
- Params: `path` (string), `name` (string), `fromFrame` (int), `toFrame` (int), `color` (optional hex string), `aniDir` (optional: "forward"|"reverse"|"pingpong")
- Lua: `s:newTag(from, to)`, set properties, save
- Returns: `{name, fromFrame, toFrame}`

### Drawing (5 tools)

All drawing tools operate on a specified layer and frame. Colors are hex strings (e.g. `"#FF0000"` or `"#FF000080"` for alpha). The generated Lua includes a shared `hexToColor` helper that parses hex to `Color{r=..., g=..., b=..., a=...}`.

**Layer/frame targeting:** Each drawing script must: open the sprite, find the layer by name (default: `app.layer`), set `app.frame` to the target frame (default: frame 1), then ensure a cel exists for that layer+frame (create one if missing via `s:newCel(layer, frame)`). For `app.useTool` calls, pass `layer=layer, frame=frame` to target the correct cel. `app.useTool` automatically handles image resizing, so it is preferred over `image:drawPixel` for most operations.

**`draw_pixel`**
- Params: `path` (string), `x` (int), `y` (int), `color` (hex), `layer` (optional string), `frame` (optional int)
- Lua: Targets layer+frame, uses `app.useTool{tool="pencil", points={Point(x,y)}, color=hexToColor(color), brush=Brush(1), layer=layer, frame=frame}`. This is preferred over `image:drawPixel` because it handles cel creation/resizing automatically and creates proper undo information.
- Returns: `{x, y, color}`

**`draw_line`**
- Params: `path` (string), `x1`, `y1`, `x2`, `y2` (int), `color` (hex), `thickness` (optional int, default 1), `layer` (optional), `frame` (optional)
- Lua: Uses `app.useTool{tool="line", points={Point(x1,y1), Point(x2,y2)}, color=hexToColor(color), brush=Brush(thickness), layer=layer, frame=frame}`
- Returns: `{from: [x1,y1], to: [x2,y2], color}`

**`draw_rect`**
- Params: `path`, `x`, `y`, `width`, `height` (int), `color` (hex), `filled` (optional bool, default true), `layer` (optional), `frame` (optional)
- Lua: Uses `app.useTool{tool="filled_rectangle"/"rectangle", ...}`
- Returns: `{bounds: {x,y,width,height}, color, filled}`

**`draw_circle`**
- Params: `path`, `centerX`, `centerY`, `radius` (int), `color` (hex), `filled` (optional bool, default true), `layer` (optional), `frame` (optional)
- Lua: Uses `app.useTool{tool="filled_ellipse"/"ellipse", ...}`
- Returns: `{center: [cx,cy], radius, color, filled}`

**`flood_fill`**
- Params: `path`, `x`, `y` (int), `color` (hex), `layer` (optional), `frame` (optional)
- Lua: Uses `app.useTool{tool="paint_bucket", points={Point(x,y)}, color=hexToColor(color), layer=layer, frame=frame}`
- Returns: `{x, y, color}`

### Palette (3 tools)

**`get_palette`**
- Params: `path` (string)
- Lua: Iterates `s.palettes[1]`
- Returns: `{colors: [{index, r, g, b, a, hex}], count}`

**`set_palette_color`**
- Params: `path` (string), `index` (int), `color` (hex)
- Lua: `pal:setColor(index, Color{r,g,b,a})`, save
- Returns: `{index, color}`

**`load_palette`**
- Params: `path` (string), `palettePath` (string)
- Lua: `app.command.LoadPalette{ui=false, filename=palettePath}`, save
- Returns: `{paletteColors}`

### Export (4 tools)

**`export_png`**
- Params: `path` (string), `outputPath` (string), `frame` (optional int), `layer` (optional string), `scale` (optional float, default 1)
- Lua: Opens sprite. If `layer` specified, hides all other layers. If `frame` specified, sets `app.frame = s.frames[frame]`. If `scale` != 1, uses `app.command.SpriteSize{ui=false, scale=scale}`. Calls `s:saveCopyAs(outputPath)`. No permanent modifications (all changes discarded since batch mode doesn't auto-save the source).
- Returns: `{outputPath, width, height}`

**`export_spritesheet`**
- Params: `path` (string), `outputImage` (string), `outputData` (optional string for JSON), `layout` (optional: "horizontal"|"vertical"|"rows"|"packed", default "packed"), `tag` (optional string to filter frames)
- Lua: Opens sprite, calls `app.command.ExportSpriteSheet{ui=false, type=layoutEnum, textureFilename=outputImage, dataFilename=outputData, dataFormat=SpriteSheetDataFormat.JSON_ARRAY, tag=tag}` where layout maps to: "horizontal"→SpriteSheetType.HORIZONTAL, "vertical"→SpriteSheetType.VERTICAL, "rows"→SpriteSheetType.ROWS, "packed"→SpriteSheetType.PACKED.
- Returns: `{imagePath, dataPath, frameCount, sheetWidth, sheetHeight}`

**`export_gif`**
- Params: `path` (string), `outputPath` (string), `scale` (optional float, default 1)
- Lua: Opens sprite. If `scale` != 1, uses `app.command.SpriteSize{ui=false, scale=scale}`. Calls `s:saveCopyAs(outputPath)` where outputPath ends in .gif. Changes are discarded (batch mode).
- Returns: `{outputPath, frames, width, height}`

**`export_slices`**
- Params: `path` (string), `outputDir` (string), `format` (optional: "png"|"gif", default "png")
- Lua: Opens sprite, iterates `s.slices`. For each slice: gets `slice.bounds` (Rectangle), creates a temp `Sprite(bounds.width, bounds.height)`, gets the temp sprite's active cel image, uses `tempImage:drawSprite(s, frameNum, Point(-bounds.x, -bounds.y))` to copy the region, calls `tempSprite:saveCopyAs(outputDir/sliceName.format)`, closes temp sprite. This avoids modifying the source sprite.
- Returns: `{slices: [{name, path, bounds}]}`

## Lua JSON Serializer

Since Aseprite's Lua has no JSON library, every generated script includes this inline serializer:

```lua
local function jsonEncode(v)
  if v == nil then return "null" end
  local t = type(v)
  if t == "boolean" then return v and "true" or "false" end
  if t == "number" then return tostring(v) end
  if t == "string" then
    return '"' .. v:gsub('\\','\\\\'):gsub('"','\\"'):gsub('\n','\\n'):gsub('\r','\\r'):gsub('\t','\\t') .. '"'
  end
  if t == "table" then
    -- array check: has sequential integer keys starting at 1, or is explicitly empty
    -- Convention: use setmetatable(t, {__is_array=true}) to mark empty arrays
    local isArray = false
    local mt = getmetatable(v)
    if mt and mt.__is_array then
      isArray = true
    elseif #v > 0 then
      isArray = true
    end
    if isArray then
      local parts = {}
      for i = 1, #v do parts[i] = jsonEncode(v[i]) end
      return "[" .. table.concat(parts, ",") .. "]"
    else
      local parts = {}
      for k, val in pairs(v) do
        parts[#parts+1] = jsonEncode(tostring(k)) .. ":" .. jsonEncode(val)
      end
      return "{" .. table.concat(parts, ",") .. "}"
    end
  end
  return '"' .. tostring(v) .. '"'
end

-- Helper: mark a table as a JSON array (needed for empty arrays)
local function jsonArray(t) return setmetatable(t or {}, {__is_array=true}) end
```

**Known limitation:** Do not construct mixed tables (both integer and string keys). String-keyed entries will be silently dropped when serialized as an array. All tool scripts must use pure arrays or pure objects.

This is stored in `src/lua-json.ts` and prepended to every generated script.

## Lua Shared Helpers

In addition to the JSON serializer, every generated script includes:

**`hexToColor(hex)`** — Parses hex color strings (`"#RRGGBB"` or `"#RRGGBBAA"`) into Aseprite `Color{r=..., g=..., b=..., a=...}` objects. Used by all drawing tools and `set_palette_color`.

**`ui=false` convention** — All `app.command` calls must include `ui=false` to suppress dialogs in batch mode. Without this, commands may hang waiting for user input. This applies to: `SpriteSize`, `LoadPalette`, `ExportSpriteSheet`, `NewFrame`, and any future command usage.

Both helpers are stored alongside the JSON serializer in `src/lua-json.ts`.

## Configuration

**Claude Code settings (`~/.claude/settings.json`):**
```json
{
  "mcpServers": {
    "aseprite": {
      "command": "node",
      "args": ["<repo>/aseprite-mcp/dist/index.js"],
      "env": {
        "ASEPRITE_PATH": "/Applications/Aseprite.app/Contents/MacOS/aseprite"
      }
    }
  }
}
```

`ASEPRITE_PATH` is optional if auto-detection succeeds.

**Build:**
```bash
cd aseprite-mcp && npm install && npm run build
```

**Dependencies:**
- `@modelcontextprotocol/sdk` — runtime
- `typescript`, `@types/node` — dev only

## File Inventory

### New files

```
aseprite-mcp/
  package.json
  tsconfig.json
  src/
    index.ts
    aseprite.ts
    lua-json.ts
    tools/sprites.ts
    tools/layers.ts
    tools/frames.ts
    tools/drawing.ts
    tools/palette.ts
    tools/export.ts
```

### Modified files

- `README.md` — add Aseprite MCP section
- `CLAUDE.md` — add Aseprite MCP guidance
