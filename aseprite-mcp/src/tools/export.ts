// tools/export.ts
import { runLua, luaEscape } from "../aseprite.js";

export async function exportPng(params: {
  path: string; outputPath: string; frame?: number;
  layer?: string; scale?: number;
}) {
  const p = luaEscape(params.path);
  const out = luaEscape(params.outputPath);
  const scale = params.scale ?? 1;
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    ${params.layer ? `
    for _, l in ipairs(s.layers) do
      l.isVisible = (l.name == "${luaEscape(params.layer)}")
    end
    ` : ""}
    ${params.frame ? `app.frame = s.frames[${params.frame}]` : ""}
    ${scale !== 1 ? `app.command.SpriteSize{ui = false, scale = ${scale}}` : ""}
    s:saveCopyAs("${out}")
    ok({outputPath = "${out}", width = s.width, height = s.height})
  `);
}

export async function exportSpritesheet(params: {
  path: string; outputImage: string; outputData?: string;
  layout?: string; tag?: string;
}) {
  const p = luaEscape(params.path);
  const img = luaEscape(params.outputImage);
  const dataFile = params.outputData ? luaEscape(params.outputData) : "/tmp/mcp-sheet-tmp.json";
  const layoutMap: Record<string, string> = {
    horizontal: "SpriteSheetType.HORIZONTAL",
    vertical: "SpriteSheetType.VERTICAL",
    rows: "SpriteSheetType.ROWS",
    packed: "SpriteSheetType.PACKED",
  };
  const luaType = layoutMap[params.layout ?? "packed"] ?? "SpriteSheetType.PACKED";
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    app.command.ExportSpriteSheet{
      ui = false,
      type = ${luaType},
      textureFilename = "${img}",
      dataFilename = "${dataFile}",
      dataFormat = SpriteSheetDataFormat.JSON_ARRAY${params.tag ? `,
      tag = "${luaEscape(params.tag)}"` : ""}
    }
    ok({
      imagePath = "${img}",
      dataPath = ${params.outputData ? `"${dataFile}"` : "nil"},
      frameCount = #s.frames,
      sheetWidth = s.width,
      sheetHeight = s.height
    })
  `);
}

export async function exportGif(params: {
  path: string; outputPath: string; scale?: number;
}) {
  const p = luaEscape(params.path);
  const out = luaEscape(params.outputPath);
  const scale = params.scale ?? 1;
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    ${scale !== 1 ? `app.command.SpriteSize{ui = false, scale = ${scale}}` : ""}
    s:saveCopyAs("${out}")
    ok({outputPath = "${out}", frames = #s.frames, width = s.width, height = s.height})
  `);
}

export async function exportSlices(params: {
  path: string; outputDir: string; format?: string;
}) {
  const p = luaEscape(params.path);
  const dir = luaEscape(params.outputDir);
  const fmt = luaEscape(params.format ?? "png");
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local results = jsonArray()
    for _, sl in ipairs(s.slices) do
      local b = sl.bounds
      local tmp = Sprite(b.width, b.height)
      tmp.cels[1].image:drawSprite(s, 1, Point(-b.x, -b.y))
      local outPath = "${dir}" .. "/" .. sl.name .. ".${fmt}"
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
