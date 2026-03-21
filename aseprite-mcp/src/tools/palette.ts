// tools/palette.ts
import { runLua, luaEscape } from "../aseprite.js";

export async function getPalette(params: { path: string }) {
  const p = luaEscape(params.path);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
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
  const p = luaEscape(params.path);
  const c = luaEscape(params.color);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local pal = s.palettes[1]
    pal:setColor(${params.index}, hexToColor("${c}"))
    s:saveAs("${p}")
    ok({index = ${params.index}, color = "${c}"})
  `);
}

export async function loadPalette(params: { path: string; palettePath: string }) {
  const p = luaEscape(params.path);
  const pp = luaEscape(params.palettePath);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    app.command.LoadPalette{ui = false, filename = "${pp}"}
    s:saveAs("${p}")
    ok({paletteColors = #s.palettes[1]})
  `);
}
