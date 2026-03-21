// tools/frames.ts
import { runLua, luaEscape } from "../aseprite.js";

export async function listFrames(params: { path: string }) {
  const p = luaEscape(params.path);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local frames = jsonArray()
    for i, f in ipairs(s.frames) do
      frames[i] = {index = i, duration = f.duration}
    end
    ok({frameCount = #s.frames, frames = frames})
  `);
}

export async function createFrame(params: { path: string; copyFrom?: number }) {
  const p = luaEscape(params.path);
  const lua = params.copyFrom !== undefined
    ? `s:newFrame(s.frames[${params.copyFrom}])`
    : `app.command.NewFrame{ui = false, content = "empty"}`;
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    ${lua}
    s:saveAs("${p}")
    ok({frameCount = #s.frames, newFrameIndex = app.frame.frameNumber})
  `);
}

export async function listTags(params: { path: string }) {
  const p = luaEscape(params.path);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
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
  const p = luaEscape(params.path);
  const n = luaEscape(params.name);
  return runLua(`
    local s = app.open("${p}")
    if not s then fail("Could not open: ${p}"); return end
    local t = s:newTag(s.frames[${params.fromFrame}], s.frames[${params.toFrame}])
    t.name = "${n}"
    ${params.color ? `t.color = hexToColor("${luaEscape(params.color)}")` : ""}
    ${params.aniDir ? `t.aniDir = AniDir.${luaEscape(params.aniDir).toUpperCase()}` : ""}
    s:saveAs("${p}")
    ok({name = t.name, fromFrame = t.fromFrame.frameNumber, toFrame = t.toFrame.frameNumber})
  `);
}
