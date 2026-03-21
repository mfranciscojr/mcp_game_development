// tools/drawing.ts
import { runLua, luaEscape } from "../aseprite.js";

// Shared Lua for targeting a specific layer+frame before drawing
function targetLayerFrame(path: string, layer?: string, frame?: number): string {
  const p = luaEscape(path);
  const f = frame ?? 1;
  return `
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local targetLayer = s.layers[1]
    ${layer ? `
    for _, l in ipairs(s.layers) do
      if l.name == "${luaEscape(layer)}" then targetLayer = l; break end
    end
    ` : ""}
    app.layer = targetLayer
    app.frame = s.frames[${f}]
    if not targetLayer:cel(app.frame) then s:newCel(targetLayer, app.frame) end
  `;
}

export async function drawPixel(params: {
  path: string; x: number; y: number; color: string;
  layer?: string; frame?: number;
}) {
  const c = luaEscape(params.color);
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "pencil",
      color = hexToColor("${c}"),
      brush = Brush(1),
      points = {Point(${params.x}, ${params.y})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${luaEscape(params.path)}")
    ok({x = ${params.x}, y = ${params.y}, color = "${c}"})
  `);
}

export async function drawLine(params: {
  path: string; x1: number; y1: number; x2: number; y2: number;
  color: string; thickness?: number; layer?: string; frame?: number;
}) {
  const c = luaEscape(params.color);
  const thickness = params.thickness ?? 1;
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "line",
      color = hexToColor("${c}"),
      brush = Brush(${thickness}),
      points = {Point(${params.x1}, ${params.y1}), Point(${params.x2}, ${params.y2})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${luaEscape(params.path)}")
    ok({from = jsonArray({${params.x1}, ${params.y1}}), to = jsonArray({${params.x2}, ${params.y2}}), color = "${c}"})
  `);
}

export async function drawRect(params: {
  path: string; x: number; y: number; width: number; height: number;
  color: string; filled?: boolean; layer?: string; frame?: number;
}) {
  const c = luaEscape(params.color);
  const filled = params.filled !== false;
  const tool = filled ? "filled_rectangle" : "rectangle";
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "${tool}",
      color = hexToColor("${c}"),
      brush = Brush(1),
      points = {Point(${params.x}, ${params.y}), Point(${params.x + params.width - 1}, ${params.y + params.height - 1})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${luaEscape(params.path)}")
    ok({bounds = {x = ${params.x}, y = ${params.y}, width = ${params.width}, height = ${params.height}}, color = "${c}", filled = ${filled}})
  `);
}

export async function drawCircle(params: {
  path: string; centerX: number; centerY: number; radius: number;
  color: string; filled?: boolean; layer?: string; frame?: number;
}) {
  const c = luaEscape(params.color);
  const filled = params.filled !== false;
  const tool = filled ? "filled_ellipse" : "ellipse";
  const x1 = params.centerX - params.radius;
  const y1 = params.centerY - params.radius;
  const x2 = params.centerX + params.radius;
  const y2 = params.centerY + params.radius;
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "${tool}",
      color = hexToColor("${c}"),
      brush = Brush(1),
      points = {Point(${x1}, ${y1}), Point(${x2}, ${y2})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${luaEscape(params.path)}")
    ok({center = jsonArray({${params.centerX}, ${params.centerY}}), radius = ${params.radius}, color = "${c}", filled = ${filled}})
  `);
}

export async function floodFill(params: {
  path: string; x: number; y: number; color: string;
  layer?: string; frame?: number;
}) {
  const c = luaEscape(params.color);
  return runLua(`
    ${targetLayerFrame(params.path, params.layer, params.frame)}
    app.useTool{
      tool = "paint_bucket",
      color = hexToColor("${c}"),
      points = {Point(${params.x}, ${params.y})},
      layer = targetLayer,
      frame = app.frame
    }
    s:saveAs("${luaEscape(params.path)}")
    ok({x = ${params.x}, y = ${params.y}, color = "${c}"})
  `);
}
