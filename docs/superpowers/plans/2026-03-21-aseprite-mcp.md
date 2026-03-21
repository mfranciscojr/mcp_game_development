# Aseprite MCP Server Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a TypeScript MCP server that lets Claude Code create, inspect, and manipulate pixel art in Aseprite via CLI batch mode.

**Architecture:** Each tool call generates a Lua script, spawns `aseprite -b --script <file>`, and parses JSON from stdout. The server uses `@modelcontextprotocol/sdk` with stdio transport. A shared Lua preamble (JSON serializer + hexToColor helper) is prepended to every script.

**Tech Stack:** TypeScript, Node.js, @modelcontextprotocol/sdk, Aseprite Lua scripting API

**Spec:** `docs/superpowers/specs/2026-03-21-aseprite-mcp-design.md`

**Note on testing:** Aseprite must be installed for integration testing. Each task includes manual verification commands. The server can be tested via `npx @modelcontextprotocol/inspector` or by building and curling.

---

### Task 1: Project scaffolding (package.json, tsconfig.json)

**Files:**
- Create: `aseprite-mcp/package.json`
- Create: `aseprite-mcp/tsconfig.json`
- Create: `aseprite-mcp/.gitignore`

- [ ] **Step 1: Create package.json**

```json
{
  "name": "aseprite-mcp",
  "version": "1.0.0",
  "description": "MCP server for Aseprite pixel art editor",
  "main": "dist/index.js",
  "type": "module",
  "scripts": {
    "build": "tsc",
    "start": "node dist/index.js"
  },
  "dependencies": {
    "@modelcontextprotocol/sdk": "^1.12.1",
    "zod": "^3.24.0"
  },
  "devDependencies": {
    "@types/node": "^22.0.0",
    "typescript": "^5.7.0"
  }
}
```

- [ ] **Step 2: Create tsconfig.json**

```json
{
  "compilerOptions": {
    "target": "ES2022",
    "module": "Node16",
    "moduleResolution": "Node16",
    "outDir": "./dist",
    "rootDir": "./src",
    "strict": true,
    "esModuleInterop": true,
    "skipLibCheck": true,
    "declaration": true
  },
  "include": ["src/**/*"]
}
```

- [ ] **Step 3: Create .gitignore**

```
node_modules/
dist/
```

- [ ] **Step 4: Install dependencies**

```bash
cd aseprite-mcp && npm install
```

- [ ] **Step 5: Create src/ and src/tools/ directories**

```bash
mkdir -p aseprite-mcp/src/tools
```

- [ ] **Step 6: Commit**

```bash
git add aseprite-mcp/package.json aseprite-mcp/tsconfig.json aseprite-mcp/.gitignore aseprite-mcp/package-lock.json
git commit -m "Scaffold aseprite-mcp project with package.json and tsconfig"
```

---

### Task 2: Lua preamble (lua-json.ts)

**Files:**
- Create: `aseprite-mcp/src/lua-json.ts`

- [ ] **Step 1: Create lua-json.ts**

This exports the Lua code string that gets prepended to every generated script. Includes the JSON serializer, `jsonArray` helper, and `hexToColor` helper.

```typescript
// lua-json.ts
// Lua preamble prepended to every generated script.
// Includes JSON serializer, array marker, and hex color parser.

export const LUA_PREAMBLE = `
local function jsonEncode(v)
  if v == nil then return "null" end
  local t = type(v)
  if t == "boolean" then return v and "true" or "false" end
  if t == "number" then return tostring(v) end
  if t == "string" then
    return '"' .. v:gsub('\\\\','\\\\\\\\'):gsub('"','\\\\"'):gsub('\\n','\\\\n'):gsub('\\r','\\\\r'):gsub('\\t','\\\\t') .. '"'
  end
  if t == "table" then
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

local function jsonArray(t) return setmetatable(t or {}, {__is_array=true}) end

local function hexToColor(hex)
  hex = hex:gsub("^#", "")
  local r = tonumber(hex:sub(1, 2), 16) or 0
  local g = tonumber(hex:sub(3, 4), 16) or 0
  local b = tonumber(hex:sub(5, 6), 16) or 0
  local a = 255
  if #hex >= 8 then a = tonumber(hex:sub(7, 8), 16) or 255 end
  return Color{ r = r, g = g, b = b, a = a }
end

local function ok(data) print(jsonEncode({success = true, data = data})) end
local function fail(msg) print(jsonEncode({success = false, error = msg})) end
`;
```

**Note:** The `ok()` and `fail()` helpers standardize the response envelope so every tool script just calls `ok(result)` or `fail("message")`.

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/lua-json.ts
git commit -m "Add Lua preamble with JSON serializer, hexToColor, and response helpers"
```

---

### Task 3: Aseprite execution engine (aseprite.ts)

**Files:**
- Create: `aseprite-mcp/src/aseprite.ts`

- [ ] **Step 1: Create aseprite.ts**

```typescript
// aseprite.ts
// Binary discovery + Lua script execution engine.

import { execFile } from "node:child_process";
import { writeFile, unlink } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { randomBytes } from "node:crypto";
import { existsSync } from "node:fs";
import { LUA_PREAMBLE } from "./lua-json.js";

const TIMEOUT = parseInt(process.env.ASEPRITE_TIMEOUT ?? "10000", 10);

let cachedPath: string | null = null;

function findAseprite(): string {
  if (cachedPath) return cachedPath;

  // 1. Env var
  const envPath = process.env.ASEPRITE_PATH;
  if (envPath && existsSync(envPath)) {
    cachedPath = envPath;
    return cachedPath;
  }

  // 2. Platform-specific paths
  const candidates: string[] = [];
  const platform = process.platform;

  if (platform === "darwin") {
    candidates.push("/Applications/Aseprite.app/Contents/MacOS/aseprite");
  } else if (platform === "linux") {
    candidates.push(
      join(process.env.HOME ?? "~", ".steam/steam/steamapps/common/Aseprite/aseprite"),
      "/usr/bin/aseprite",
      "/usr/local/bin/aseprite"
    );
  } else if (platform === "win32") {
    candidates.push(
      "C:\\Program Files\\Aseprite\\aseprite.exe",
      "C:\\Program Files (x86)\\Aseprite\\aseprite.exe",
      join(process.env.ProgramFiles ?? "C:\\Program Files", "Aseprite\\aseprite.exe")
    );
  }

  for (const p of candidates) {
    if (existsSync(p)) {
      cachedPath = p;
      return cachedPath;
    }
  }

  throw new Error(
    "Aseprite not found. Set ASEPRITE_PATH env var or install Aseprite to a standard location.\n" +
    "Download: https://www.aseprite.org/"
  );
}

export interface AsepriteResult {
  success: boolean;
  data: unknown;
  error: string | null;
}

/** Escape a string for safe interpolation into a Lua double-quoted string literal. */
export function luaEscape(s: string): string {
  return s.replace(/\\/g, "\\\\").replace(/"/g, '\\"').replace(/\n/g, "\\n").replace(/\r/g, "\\r");
}

export async function runLua(luaBody: string): Promise<AsepriteResult> {
  const aseprite = findAseprite();
  const scriptPath = join(tmpdir(), `mcp-${randomBytes(8).toString("hex")}.lua`);
  const fullScript = LUA_PREAMBLE + "\n" + luaBody;

  await writeFile(scriptPath, fullScript, "utf-8");

  try {
    const stdout = await new Promise<string>((resolve, reject) => {
      execFile(
        aseprite,
        ["-b", "--script", scriptPath],
        { timeout: TIMEOUT, maxBuffer: 10 * 1024 * 1024 },
        (err, stdout, stderr) => {
          if (err) {
            if ((err as NodeJS.ErrnoException).killed) {
              reject(new Error(`Aseprite did not respond within ${TIMEOUT / 1000} seconds`));
            } else {
              reject(new Error(stderr || err.message));
            }
          } else {
            resolve(stdout);
          }
        }
      );
    });

    // Parse JSON from stdout — Aseprite may print warnings before our JSON
    const jsonMatch = stdout.match(/\{[\s\S]*\}$/);
    if (!jsonMatch) {
      throw new Error(`No JSON in Aseprite output: ${stdout.slice(0, 500)}`);
    }

    return JSON.parse(jsonMatch[0]) as AsepriteResult;
  } finally {
    await unlink(scriptPath).catch(() => {});
  }
}
```

- [ ] **Step 2: Verify build compiles**

```bash
cd aseprite-mcp && npx tsc --noEmit
```

- [ ] **Step 3: Commit**

```bash
git add aseprite-mcp/src/aseprite.ts
git commit -m "Add Aseprite execution engine with binary discovery and Lua runner"
```

---

### Task 4: Sprite tools (tools/sprites.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/sprites.ts`

- [ ] **Step 1: Create sprites.ts**

```typescript
// tools/sprites.ts
import { runLua } from "../aseprite.js";

export async function createSprite(params: {
  width: number; height: number; colorMode?: string; savePath: string;
}) {
  const mode = params.colorMode ?? "rgb";
  const modeMap: Record<string, string> = { rgb: "RGB", grayscale: "GRAYSCALE", indexed: "INDEXED" };
  const luaMode = modeMap[mode] ?? "RGB";
  return runLua(`
    local s = Sprite(${params.width}, ${params.height}, ColorMode.${luaMode})
    s:saveAs("${params.savePath}")
    ok({path = "${params.savePath}", width = s.width, height = s.height, colorMode = "${mode}"})
  `);
}

export async function openSprite(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    ok({
      path = "${params.path}",
      width = s.width, height = s.height,
      frames = #s.frames, layers = #s.layers,
      colorMode = tostring(s.colorMode),
      paletteSize = #s.palettes[1]
    })
  `);
}

export async function saveSprite(params: { path: string; savePath?: string }) {
  const savePath = params.savePath ?? params.path;
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    ${params.savePath ? `s:saveCopyAs("${params.savePath}")` : `s:saveAs("${params.path}")`}
    ok({path = "${savePath}"})
  `);
}

export async function getSpriteInfo(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end

    local layers = jsonArray()
    for i, l in ipairs(s.layers) do
      layers[i] = {
        name = l.name, type = l.type or "normal",
        visible = l.isVisible, opacity = l.opacity,
        blendMode = tostring(l.blendMode)
      }
    end

    local tags = jsonArray()
    for i, t in ipairs(s.tags) do
      tags[i] = {name = t.name, from = t.fromFrame.frameNumber, to = t.toFrame.frameNumber}
    end

    local slices = jsonArray()
    for i, sl in ipairs(s.slices) do
      local b = sl.bounds
      slices[i] = {name = sl.name, bounds = {x = b.x, y = b.y, width = b.width, height = b.height}}
    end

    ok({
      width = s.width, height = s.height, frames = #s.frames,
      layers = layers, tags = tags, slices = slices,
      colorMode = tostring(s.colorMode), paletteSize = #s.palettes[1]
    })
  `);
}

export async function resizeSprite(params: {
  path: string; width: number; height: number; method?: string;
}) {
  const method = params.method ?? "nearest";
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    app.command.SpriteSize{ui = false, width = ${params.width}, height = ${params.height}, method = "${method}"}
    s:saveAs("${params.path}")
    ok({path = "${params.path}", width = s.width, height = s.height})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/sprites.ts
git commit -m "Add sprite tools: create, open, save, info, resize"
```

---

### Task 5: Layer tools (tools/layers.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/layers.ts`

- [ ] **Step 1: Create layers.ts**

```typescript
// tools/layers.ts
import { runLua } from "../aseprite.js";

// Shared Lua helper to find a layer by name (injected into scripts that need it)
const FIND_LAYER = `
local function findLayer(layers, name)
  for _, l in ipairs(layers) do
    if l.name == name then return l end
    if l.layers then
      local found = findLayer(l.layers, name)
      if found then return found end
    end
  end
  return nil
end
`;

export async function listLayers(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end

    local function serializeLayers(layers)
      local result = jsonArray()
      for i, l in ipairs(layers) do
        local entry = {
          name = l.name, type = l.type or "normal",
          visible = l.isVisible, opacity = l.opacity,
          blendMode = tostring(l.blendMode)
        }
        if l.layers then entry.children = serializeLayers(l.layers) end
        result[i] = entry
      end
      return result
    end

    ok({layers = serializeLayers(s.layers)})
  `);
}

export async function createLayer(params: {
  path: string; name: string; opacity?: number; blendMode?: string;
}) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local l = s:newLayer()
    l.name = "${params.name}"
    ${params.opacity !== undefined ? `l.opacity = ${params.opacity}` : ""}
    ${params.blendMode ? `l.blendMode = BlendMode.${params.blendMode.toUpperCase()}` : ""}
    s:saveAs("${params.path}")
    ok({name = l.name, opacity = l.opacity, blendMode = tostring(l.blendMode)})
  `);
}

export async function deleteLayer(params: { path: string; name: string }) {
  return runLua(`
    ${FIND_LAYER}
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local l = findLayer(s.layers, "${params.name}")
    if not l then fail("Layer not found: ${params.name}"); return end
    s:deleteLayer(l)
    s:saveAs("${params.path}")
    ok({deleted = "${params.name}"})
  `);
}

export async function setLayerProperties(params: {
  path: string; name: string; newName?: string; visible?: boolean;
  opacity?: number; blendMode?: string;
}) {
  return runLua(`
    ${FIND_LAYER}
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local l = findLayer(s.layers, "${params.name}")
    if not l then fail("Layer not found: ${params.name}"); return end
    ${params.newName ? `l.name = "${params.newName}"` : ""}
    ${params.visible !== undefined ? `l.isVisible = ${params.visible}` : ""}
    ${params.opacity !== undefined ? `l.opacity = ${params.opacity}` : ""}
    ${params.blendMode ? `l.blendMode = BlendMode.${params.blendMode.toUpperCase()}` : ""}
    s:saveAs("${params.path}")
    ok({name = l.name, visible = l.isVisible, opacity = l.opacity, blendMode = tostring(l.blendMode)})
  `);
}

export async function flattenLayers(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    s:flatten()
    s:saveAs("${params.path}")
    ok({path = "${params.path}", layerCount = #s.layers})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/layers.ts
git commit -m "Add layer tools: list, create, delete, set properties, flatten"
```

---

### Task 6: Frame & tag tools (tools/frames.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/frames.ts`

- [ ] **Step 1: Create frames.ts**

```typescript
// tools/frames.ts
import { runLua } from "../aseprite.js";

export async function listFrames(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local frames = jsonArray()
    for i, f in ipairs(s.frames) do
      frames[i] = {index = i, duration = f.duration}
    end
    ok({frameCount = #s.frames, frames = frames})
  `);
}

export async function createFrame(params: { path: string; copyFrom?: number }) {
  const lua = params.copyFrom !== undefined
    ? `s:newFrame(s.frames[${params.copyFrom}])`
    : `app.command.NewFrame{ui = false, content = "empty"}`;
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    ${lua}
    s:saveAs("${params.path}")
    ok({frameCount = #s.frames, newFrameIndex = app.frame.frameNumber})
  `);
}

export async function listTags(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local tags = jsonArray()
    for i, t in ipairs(s.tags) do
      tags[i] = {
        name = t.name,
        fromFrame = t.fromFrame.frameNumber,
        toFrame = t.toFrame.frameNumber,
        color = string.format("#%02X%02X%02X", t.color.red, t.color.green, t.color.blue),
        aniDir = tostring(t.aniDir)
      }
    end
    ok({tags = tags})
  `);
}

export async function createTag(params: {
  path: string; name: string; fromFrame: number; toFrame: number;
  color?: string; aniDir?: string;
}) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local t = s:newTag(s.frames[${params.fromFrame}], s.frames[${params.toFrame}])
    t.name = "${params.name}"
    ${params.color ? `t.color = hexToColor("${params.color}")` : ""}
    ${params.aniDir ? `t.aniDir = AniDir.${params.aniDir.toUpperCase()}` : ""}
    s:saveAs("${params.path}")
    ok({name = t.name, fromFrame = t.fromFrame.frameNumber, toFrame = t.toFrame.frameNumber})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/frames.ts
git commit -m "Add frame and tag tools: list frames, create frame, list tags, create tag"
```

---

### Task 7: Drawing tools (tools/drawing.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/drawing.ts`

- [ ] **Step 1: Create drawing.ts**

```typescript
// tools/drawing.ts
import { runLua } from "../aseprite.js";

// Shared Lua for targeting a specific layer+frame before drawing
function targetLayerFrame(path: string, layer?: string, frame?: number): string {
  return `
    local s = app.open("${path}")
    if not s then fail("Could not open: ${path}"); return end
    local targetLayer = app.layer
    ${layer ? `
    for _, l in ipairs(s.layers) do
      if l.name == "${layer}" then targetLayer = l; break end
    end
    ` : ""}
    app.layer = targetLayer
    app.frame = s.frames[${frame ?? 1}]
    if not targetLayer:cel(app.frame) then s:newCel(targetLayer, app.frame) end
  `;
}

export async function drawPixel(params: {
  path: string; x: number; y: number; color: string;
  layer?: string; frame?: number;
}) {
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "pencil",
      color = hexToColor("${params.color}"),
      brush = Brush(1),
      points = {Point(${params.x}, ${params.y})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${params.path}")
    ok({x = ${params.x}, y = ${params.y}, color = "${params.color}"})
  `);
}

export async function drawLine(params: {
  path: string; x1: number; y1: number; x2: number; y2: number;
  color: string; thickness?: number; layer?: string; frame?: number;
}) {
  const thickness = params.thickness ?? 1;
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "line",
      color = hexToColor("${params.color}"),
      brush = Brush(${thickness}),
      points = {Point(${params.x1}, ${params.y1}), Point(${params.x2}, ${params.y2})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${params.path}")
    ok({from = jsonArray({${params.x1}, ${params.y1}}), to = jsonArray({${params.x2}, ${params.y2}}), color = "${params.color}"})
  `);
}

export async function drawRect(params: {
  path: string; x: number; y: number; width: number; height: number;
  color: string; filled?: boolean; layer?: string; frame?: number;
}) {
  const filled = params.filled !== false;
  const tool = filled ? "filled_rectangle" : "rectangle";
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "${tool}",
      color = hexToColor("${params.color}"),
      brush = Brush(1),
      points = {Point(${params.x}, ${params.y}), Point(${params.x + params.width - 1}, ${params.y + params.height - 1})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${params.path}")
    ok({bounds = {x = ${params.x}, y = ${params.y}, width = ${params.width}, height = ${params.height}}, color = "${params.color}", filled = ${filled}})
  `);
}

export async function drawCircle(params: {
  path: string; centerX: number; centerY: number; radius: number;
  color: string; filled?: boolean; layer?: string; frame?: number;
}) {
  const filled = params.filled !== false;
  const tool = filled ? "filled_ellipse" : "ellipse";
  // Aseprite ellipse tool takes top-left and bottom-right corners
  const x1 = params.centerX - params.radius;
  const y1 = params.centerY - params.radius;
  const x2 = params.centerX + params.radius;
  const y2 = params.centerY + params.radius;
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "${tool}",
      color = hexToColor("${params.color}"),
      brush = Brush(1),
      points = {Point(${x1}, ${y1}), Point(${x2}, ${y2})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${params.path}")
    ok({center = jsonArray({${params.centerX}, ${params.centerY}}), radius = ${params.radius}, color = "${params.color}", filled = ${filled}})
  `);
}

export async function floodFill(params: {
  path: string; x: number; y: number; color: string;
  layer?: string; frame?: number;
}) {
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "paint_bucket",
      color = hexToColor("${params.color}"),
      points = {Point(${params.x}, ${params.y})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${params.path}")
    ok({x = ${params.x}, y = ${params.y}, color = "${params.color}"})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/drawing.ts
git commit -m "Add drawing tools: pixel, line, rect, circle, flood fill"
```

---

### Task 8: Palette tools (tools/palette.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/palette.ts`

- [ ] **Step 1: Create palette.ts**

```typescript
// tools/palette.ts
import { runLua } from "../aseprite.js";

export async function getPalette(params: { path: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local pal = s.palettes[1]
    local colors = jsonArray()
    for i = 0, #pal - 1 do
      local c = pal:getColor(i)
      colors[#colors + 1] = {
        index = i,
        r = c.red, g = c.green, b = c.blue, a = c.alpha,
        hex = string.format("#%02X%02X%02X%02X", c.red, c.green, c.blue, c.alpha)
      }
    end
    ok({colors = colors, count = #pal})
  `);
}

export async function setPaletteColor(params: { path: string; index: number; color: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local pal = s.palettes[1]
    pal:setColor(${params.index}, hexToColor("${params.color}"))
    s:saveAs("${params.path}")
    ok({index = ${params.index}, color = "${params.color}"})
  `);
}

export async function loadPalette(params: { path: string; palettePath: string }) {
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    app.command.LoadPalette{ui = false, filename = "${params.palettePath}"}
    s:saveAs("${params.path}")
    ok({paletteColors = #s.palettes[1]})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/palette.ts
git commit -m "Add palette tools: get, set color, load"
```

---

### Task 9: Export tools (tools/export.ts)

**Files:**
- Create: `aseprite-mcp/src/tools/export.ts`

- [ ] **Step 1: Create export.ts**

```typescript
// tools/export.ts
import { runLua } from "../aseprite.js";

export async function exportPng(params: {
  path: string; outputPath: string; frame?: number;
  layer?: string; scale?: number;
}) {
  const scale = params.scale ?? 1;
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    ${params.layer ? `
    for _, l in ipairs(s.layers) do
      l.isVisible = (l.name == "${params.layer}")
    end
    ` : ""}
    ${params.frame ? `app.frame = s.frames[${params.frame}]` : ""}
    ${scale !== 1 ? `app.command.SpriteSize{ui = false, scale = ${scale}}` : ""}
    s:saveCopyAs("${params.outputPath}")
    ok({outputPath = "${params.outputPath}", width = s.width, height = s.height})
  `);
}

export async function exportSpritesheet(params: {
  path: string; outputImage: string; outputData?: string;
  layout?: string; tag?: string;
}) {
  const layoutMap: Record<string, string> = {
    horizontal: "SpriteSheetType.HORIZONTAL",
    vertical: "SpriteSheetType.VERTICAL",
    rows: "SpriteSheetType.ROWS",
    packed: "SpriteSheetType.PACKED",
  };
  const luaType = layoutMap[params.layout ?? "packed"] ?? "SpriteSheetType.PACKED";
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    app.command.ExportSpriteSheet{
      ui = false,
      type = ${luaType},
      textureFilename = "${params.outputImage}",
      ${params.outputData ? `dataFilename = "${params.outputData}",` : ""}
      dataFormat = SpriteSheetDataFormat.JSON_ARRAY,
      ${params.tag ? `tag = "${params.tag}",` : ""}
    }
    ok({
      imagePath = "${params.outputImage}",
      ${params.outputData ? `dataPath = "${params.outputData}",` : "dataPath = nil,"}
      frameCount = #s.frames,
      sheetWidth = s.width,
      sheetHeight = s.height
    })
  `);
}

export async function exportGif(params: {
  path: string; outputPath: string; scale?: number;
}) {
  const scale = params.scale ?? 1;
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    ${scale !== 1 ? `app.command.SpriteSize{ui = false, scale = ${scale}}` : ""}
    s:saveCopyAs("${params.outputPath}")
    ok({outputPath = "${params.outputPath}", frames = #s.frames, width = s.width, height = s.height})
  `);
}

export async function exportSlices(params: {
  path: string; outputDir: string; format?: string;
}) {
  const fmt = params.format ?? "png";
  return runLua(`
    local s = app.open("${params.path}")
    if not s then fail("Could not open: ${params.path}"); return end
    local results = jsonArray()
    for _, sl in ipairs(s.slices) do
      local b = sl.bounds
      local tmp = Sprite(b.width, b.height)
      tmp.cels[1].image:drawSprite(s, 1, Point(-b.x, -b.y))
      local outPath = "${params.outputDir}" .. "/" .. sl.name .. ".${fmt}"
      tmp:saveCopyAs(outPath)
      tmp:close()
      results[#results + 1] = {
        name = sl.name, path = outPath,
        bounds = {x = b.x, y = b.y, width = b.width, height = b.height}
      }
    end
    ok({slices = results})
  `);
}
```

- [ ] **Step 2: Commit**

```bash
git add aseprite-mcp/src/tools/export.ts
git commit -m "Add export tools: png, spritesheet, gif, slices"
```

---

### Task 10: MCP server entry point (index.ts)

**Files:**
- Create: `aseprite-mcp/src/index.ts`

- [ ] **Step 1: Create index.ts**

This is the largest file — it registers all 26 tools with JSON schemas and routes calls to handlers.

```typescript
#!/usr/bin/env node
// index.ts — MCP server entry point

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import * as sprites from "./tools/sprites.js";
import * as layers from "./tools/layers.js";
import * as frames from "./tools/frames.js";
import * as drawing from "./tools/drawing.js";
import * as palette from "./tools/palette.js";
import * as exportTools from "./tools/export.js";

const server = new McpServer({
  name: "aseprite-mcp",
  version: "1.0.0",
});

// Helper: convert AsepriteResult to MCP tool response
function toResponse(result: { success: boolean; data: unknown; error: string | null }) {
  if (result.success) {
    return { content: [{ type: "text" as const, text: JSON.stringify(result.data, null, 2) }] };
  }
  return { content: [{ type: "text" as const, text: `Error: ${result.error}` }], isError: true };
}

// ── Sprites ──────────────────────────────────────────────────────

server.tool("create_sprite",
  "Create a new Aseprite sprite",
  { width: z.number(), height: z.number(), colorMode: z.enum(["rgb", "grayscale", "indexed"]).optional(), savePath: z.string() },
  async (params) => toResponse(await sprites.createSprite(params))
);

server.tool("open_sprite",
  "Open an Aseprite file and return its metadata",
  { path: z.string() },
  async (params) => toResponse(await sprites.openSprite(params))
);

server.tool("save_sprite",
  "Save an Aseprite sprite (optionally as a copy to a new path)",
  { path: z.string(), savePath: z.string().optional() },
  async (params) => toResponse(await sprites.saveSprite(params))
);

server.tool("get_sprite_info",
  "Get detailed info about a sprite: layers, tags, slices, palette",
  { path: z.string() },
  async (params) => toResponse(await sprites.getSpriteInfo(params))
);

server.tool("resize_sprite",
  "Resize a sprite",
  { path: z.string(), width: z.number(), height: z.number(), method: z.enum(["nearest", "bilinear"]).optional() },
  async (params) => toResponse(await sprites.resizeSprite(params))
);

// ── Layers ───────────────────────────────────────────────────────

server.tool("list_layers",
  "List all layers in a sprite with hierarchy",
  { path: z.string() },
  async (params) => toResponse(await layers.listLayers(params))
);

server.tool("create_layer",
  "Create a new layer",
  { path: z.string(), name: z.string(), opacity: z.number().optional(), blendMode: z.string().optional() },
  async (params) => toResponse(await layers.createLayer(params))
);

server.tool("delete_layer",
  "Delete a layer by name",
  { path: z.string(), name: z.string() },
  async (params) => toResponse(await layers.deleteLayer(params))
);

server.tool("set_layer_properties",
  "Update layer properties (name, visibility, opacity, blend mode)",
  { path: z.string(), name: z.string(), newName: z.string().optional(), visible: z.boolean().optional(), opacity: z.number().optional(), blendMode: z.string().optional() },
  async (params) => toResponse(await layers.setLayerProperties(params))
);

server.tool("flatten_layers",
  "Flatten all layers into one",
  { path: z.string() },
  async (params) => toResponse(await layers.flattenLayers(params))
);

// ── Frames & Tags ────────────────────────────────────────────────

server.tool("list_frames",
  "List all frames with durations",
  { path: z.string() },
  async (params) => toResponse(await frames.listFrames(params))
);

server.tool("create_frame",
  "Create a new frame (empty or copied from existing)",
  { path: z.string(), copyFrom: z.number().optional() },
  async (params) => toResponse(await frames.createFrame(params))
);

server.tool("list_tags",
  "List animation tags",
  { path: z.string() },
  async (params) => toResponse(await frames.listTags(params))
);

server.tool("create_tag",
  "Create an animation tag over a frame range",
  { path: z.string(), name: z.string(), fromFrame: z.number(), toFrame: z.number(), color: z.string().optional(), aniDir: z.enum(["forward", "reverse", "pingpong"]).optional() },
  async (params) => toResponse(await frames.createTag(params))
);

// ── Drawing ──────────────────────────────────────────────────────

server.tool("draw_pixel",
  "Draw a pixel at a coordinate",
  { path: z.string(), x: z.number(), y: z.number(), color: z.string(), layer: z.string().optional(), frame: z.number().optional() },
  async (params) => toResponse(await drawing.drawPixel(params))
);

server.tool("draw_line",
  "Draw a line between two points",
  { path: z.string(), x1: z.number(), y1: z.number(), x2: z.number(), y2: z.number(), color: z.string(), thickness: z.number().optional(), layer: z.string().optional(), frame: z.number().optional() },
  async (params) => toResponse(await drawing.drawLine(params))
);

server.tool("draw_rect",
  "Draw a rectangle (filled or outline)",
  { path: z.string(), x: z.number(), y: z.number(), width: z.number(), height: z.number(), color: z.string(), filled: z.boolean().optional(), layer: z.string().optional(), frame: z.number().optional() },
  async (params) => toResponse(await drawing.drawRect(params))
);

server.tool("draw_circle",
  "Draw a circle/ellipse (filled or outline)",
  { path: z.string(), centerX: z.number(), centerY: z.number(), radius: z.number(), color: z.string(), filled: z.boolean().optional(), layer: z.string().optional(), frame: z.number().optional() },
  async (params) => toResponse(await drawing.drawCircle(params))
);

server.tool("flood_fill",
  "Flood fill at a coordinate",
  { path: z.string(), x: z.number(), y: z.number(), color: z.string(), layer: z.string().optional(), frame: z.number().optional() },
  async (params) => toResponse(await drawing.floodFill(params))
);

// ── Palette ──────────────────────────────────────────────────────

server.tool("get_palette",
  "Get all colors in the sprite palette",
  { path: z.string() },
  async (params) => toResponse(await palette.getPalette(params))
);

server.tool("set_palette_color",
  "Set a color at a specific palette index",
  { path: z.string(), index: z.number(), color: z.string() },
  async (params) => toResponse(await palette.setPaletteColor(params))
);

server.tool("load_palette",
  "Load a palette from file (.gpl, .pal, .aseprite)",
  { path: z.string(), palettePath: z.string() },
  async (params) => toResponse(await palette.loadPalette(params))
);

// ── Export ────────────────────────────────────────────────────────

server.tool("export_png",
  "Export sprite as PNG (optionally a specific frame/layer, with scale)",
  { path: z.string(), outputPath: z.string(), frame: z.number().optional(), layer: z.string().optional(), scale: z.number().optional() },
  async (params) => toResponse(await exportTools.exportPng(params))
);

server.tool("export_spritesheet",
  "Export sprite sheet with JSON metadata",
  { path: z.string(), outputImage: z.string(), outputData: z.string().optional(), layout: z.enum(["horizontal", "vertical", "rows", "packed"]).optional(), tag: z.string().optional() },
  async (params) => toResponse(await exportTools.exportSpritesheet(params))
);

server.tool("export_gif",
  "Export animated GIF",
  { path: z.string(), outputPath: z.string(), scale: z.number().optional() },
  async (params) => toResponse(await exportTools.exportGif(params))
);

server.tool("export_slices",
  "Export each slice as a separate image file",
  { path: z.string(), outputDir: z.string(), format: z.enum(["png", "gif"]).optional() },
  async (params) => toResponse(await exportTools.exportSlices(params))
);

// ── Start ────────────────────────────────────────────────────────

async function main() {
  const transport = new StdioServerTransport();
  await server.connect(transport);
}

main().catch((err) => {
  console.error("Fatal:", err);
  process.exit(1);
});
```

**Note:** The `@modelcontextprotocol/sdk` v1.12+ uses `zod` for schema validation (bundled with the SDK, no extra dependency needed).

- [ ] **Step 2: Build and verify**

```bash
cd aseprite-mcp && npm run build
```

Expected: compiles to `dist/` with no errors.

- [ ] **Step 3: Commit**

```bash
git add aseprite-mcp/src/index.ts
git commit -m "Add MCP server entry point with all 26 tools registered"
```

---

### Task 11: Update documentation

**Files:**
- Modify: `README.md`
- Modify: `CLAUDE.md`

- [ ] **Step 1: Update README.md**

Add an "Aseprite MCP" section after the existing Unity MCP content, covering:
- What it is (TypeScript MCP server for Aseprite via CLI batch mode)
- 26 tools in 6 categories (sprites, layers, frames/tags, drawing, palette, export)
- Installation: `cd aseprite-mcp && npm install && npm run build`
- Configuration: Claude Code settings.json snippet with ASEPRITE_PATH
- Requirements: Aseprite installed, Node.js

- [ ] **Step 2: Update CLAUDE.md**

Add an "Aseprite MCP Server" section covering:
- Architecture: TypeScript → Lua script → `aseprite -b --script` → JSON stdout
- Project structure at `aseprite-mcp/`
- Key files: `aseprite.ts` (executor), `lua-json.ts` (preamble), `tools/*.ts` (handlers), `index.ts` (MCP registration)
- Build command: `cd aseprite-mcp && npm run build`
- All string params interpolated into Lua must be sanitized (no user-controlled `"` injection)

- [ ] **Step 3: Commit**

```bash
git add README.md CLAUDE.md
git commit -m "Update documentation with Aseprite MCP server"
```

---

### Task 12: Build, verify, and push

- [ ] **Step 1: Full build**

```bash
cd aseprite-mcp && npm run build
```

- [ ] **Step 2: Smoke test (requires Aseprite)**

```bash
cd aseprite-mcp && echo '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | node dist/index.js
```

Should list all 26 tools.

- [ ] **Step 3: Push**

```bash
git push
```
