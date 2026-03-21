// tools/sprites.ts
import { runLua, luaEscape } from "../aseprite.js";

export async function createSprite(params: {
  width: number; height: number; colorMode?: string; savePath: string;
}) {
  const mode = params.colorMode ?? "rgb";
  const modeMap: Record<string, string> = { rgb: "RGB", grayscale: "GRAYSCALE", indexed: "INDEXED" };
  const luaMode = modeMap[mode] ?? "RGB";
  return runLua(`
    local s = Sprite(${params.width}, ${params.height}, ColorMode.${luaMode})
    s:saveAs("${luaEscape(params.savePath)}")
    ok({path = "${luaEscape(params.savePath)}", width = s.width, height = s.height, colorMode = "${luaEscape(mode)}"})
  `);
}

export async function openSprite(params: { path: string }) {
  return runLua(`
    local s = app.open("${luaEscape(params.path)}")
    if not s then fail("Could not open: ${luaEscape(params.path)}"); return end
    ok({
      path = "${luaEscape(params.path)}",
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
    local s = app.open("${luaEscape(params.path)}")
    if not s then fail("Could not open: ${luaEscape(params.path)}"); return end
    ${params.savePath ? `s:saveCopyAs("${luaEscape(params.savePath)}")` : `s:saveAs("${luaEscape(params.path)}")`}
    ok({path = "${luaEscape(savePath)}"})
  `);
}

export async function getSpriteInfo(params: { path: string }) {
  return runLua(`
    local s = app.open("${luaEscape(params.path)}")
    if not s then fail("Could not open: ${luaEscape(params.path)}"); return end

    local layers = jsonArray()
    for i, l in ipairs(s.layers) do
      layers[i] = {
        name = l.name, type = l.isGroup and "group" or "normal",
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
    local s = app.open("${luaEscape(params.path)}")
    if not s then fail("Could not open: ${luaEscape(params.path)}"); return end
    app.command.SpriteSize{ui = false, width = ${params.width}, height = ${params.height}, method = "${luaEscape(method)}"}
    s:saveAs("${luaEscape(params.path)}")
    ok({path = "${luaEscape(params.path)}", width = s.width, height = s.height})
  `);
}
