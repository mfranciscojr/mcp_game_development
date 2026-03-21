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
