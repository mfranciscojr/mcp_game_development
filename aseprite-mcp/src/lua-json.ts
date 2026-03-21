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
