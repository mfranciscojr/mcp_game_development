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
            if ((err as any).killed) {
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
    const jsonMatch = stdout.trimEnd().match(/\{[\s\S]*\}$/);
    if (!jsonMatch) {
      throw new Error(`No JSON in Aseprite output: ${stdout.slice(0, 500)}`);
    }

    return JSON.parse(jsonMatch[0]) as AsepriteResult;
  } finally {
    await unlink(scriptPath).catch(() => {});
  }
}
