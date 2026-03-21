// tools/layers.ts
import { runLua, luaEscape } from "../aseprite.js";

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
  const p = luaEscape(params.path);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end

    local function serializeLayers(layers)
      local result = jsonArray()
      for i, l in ipairs(layers) do
        local entry = {
          name = l.name, type = l.isGroup and "group" or "normal",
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
  const p = luaEscape(params.path);
  const n = luaEscape(params.name);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local l = s:newLayer()
    l.name = "${n}"
    ${params.opacity !== undefined ? `l.opacity = ${params.opacity}` : ""}
    ${params.blendMode ? `l.blendMode = BlendMode.${luaEscape(params.blendMode).toUpperCase()}` : ""}
    s:saveAs("${p}")
    ok({name = l.name, opacity = l.opacity, blendMode = tostring(l.blendMode)})
  `);
}

export async function deleteLayer(params: { path: string; name: string }) {
  const p = luaEscape(params.path);
  const n = luaEscape(params.name);
  return runLua(`
    ${FIND_LAYER}
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local l = findLayer(s.layers, "${n}")
    if not l then fail("Layer not found: ${n}"); return end
    s:deleteLayer(l)
    s:saveAs("${p}")
    ok({deleted = "${n}"})
  `);
}

export async function setLayerProperties(params: {
  path: string; name: string; newName?: string; visible?: boolean;
  opacity?: number; blendMode?: string;
}) {
  const p = luaEscape(params.path);
  const n = luaEscape(params.name);
  return runLua(`
    ${FIND_LAYER}
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local l = findLayer(s.layers, "${n}")
    if not l then fail("Layer not found: ${n}"); return end
    ${params.newName ? `l.name = "${luaEscape(params.newName)}"` : ""}
    ${params.visible !== undefined ? `l.isVisible = ${params.visible}` : ""}
    ${params.opacity !== undefined ? `l.opacity = ${params.opacity}` : ""}
    ${params.blendMode ? `l.blendMode = BlendMode.${luaEscape(params.blendMode).toUpperCase()}` : ""}
    s:saveAs("${p}")
    ok({name = l.name, visible = l.isVisible, opacity = l.opacity, blendMode = tostring(l.blendMode)})
  `);
}

export async function flattenLayers(params: { path: string }) {
  const p = luaEscape(params.path);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    s:flatten()
    s:saveAs("${p}")
    ok({path = "${p}", layerCount = #s.layers})
  `);
}
