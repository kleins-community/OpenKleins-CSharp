-- OpenKleins 运行时配置导出脚本，生成供服务端使用的 JSON 快照



local cc = rawget(_G, "config_data_center")
if type(cc) ~= "table" then
    local ok, module = pcall(require, "logic/common/config_data_center")
    if ok and type(module) == "table" then
        cc = module
    end
end

if type(cc) ~= "table" or type(cc.getConfigData) ~= "function" then
    return "config_data_center not ready"
end

local channel = "bingkolo"

local names = {
    "dataconfig_role_config",
    "dataconfig_stage_chapter",
    "dataconfig_stage_minor",
    "dataconfig_itembase",
    "dataconfig_system_unlock",
    "dataconfig_module_unlock_config",
    "dataconfig_new_hand_task",
    "dataconfig_task_base",
    "dataconfig_day_signed",
    "dataconfig_recruit_pools",
    "dataconfig_recruit_pool_role",
    "dataconfig_recruit_ui_config",
    "dataconfig_activity_time",
    "dataconfig_active_box",
    "dataconfig_activity",
    "dataconfig_system_mail",
    "dataconfig_home_banner",
    "dataconfig_limited_time"
}
local function escape(value)
    local text = tostring(value)
    text = text:gsub("\\", "\\\\")
    text = text:gsub('"', '\\"')
    text = text:gsub("\n", "\\n")
    text = text:gsub("\r", "\\r")
    text = text:gsub("\t", "\\t")
    return '"' .. text .. '"'
end

local function encode(value, depth, seen)
    local kind = type(value)
    if value == nil then
        return "null"
    end

    if kind == "boolean" then
        return value and "true" or "false"
    end

    if kind == "number" then
        if value ~= value or value == math.huge or value == -math.huge then
            return "null"
        end

        if value == math.floor(value) and math.abs(value) < 1e15 then
            return string.format("%d", value)
        end

        return string.format("%.17g", value)
    end

    if kind == "string" then
        return escape(value)
    end

    if kind ~= "table" and kind ~= "userdata" then
        return "null"
    end

    if depth > 12 or seen[value] then
        return "null"
    end

    seen[value] = true
    local parts = {}
    local isArray = false
    local mt = getmetatable(value)

    if mt and type(mt.__len) == "function" then
        local ok, count = pcall(mt.__len, value)
        if ok and type(count) == "number" and count > 0 then
            isArray = true
            for i = 1, count do
                parts[#parts + 1] = encode(value[i], depth + 1, seen)
            end
        end
    end

    if not isArray then
        if mt and type(mt.__iter) == "function" then
            local ok, iterator, state, initial = pcall(mt.__iter, value)
            if ok and type(iterator) == "function" then
                for key, fieldValue in iterator, state, initial do
                    parts[#parts + 1] = escape(key) .. ":" .. encode(fieldValue, depth + 1, seen)
                end
            end
        elseif kind == "table" then
            local count = #value
            if count > 0 then
                for i = 1, count do
                    parts[#parts + 1] = encode(value[i], depth + 1, seen)
                end
                isArray = true
            else
                for key, fieldValue in pairs(value) do
                    parts[#parts + 1] = escape(key) .. ":" .. encode(fieldValue, depth + 1, seen)
                end
            end
        end
    end

    seen[value] = nil
    if isArray then
        return "[" .. table.concat(parts, ",") .. "]"
    end

    return "{" .. table.concat(parts, ",") .. "}"
end

local tables = {}
for _, name in ipairs(names) do
    local ok, config = pcall(cc.getConfigData, name)
    if ok and config ~= nil then
        local rows = {}
        if type(config) == "table" then
            for key, row in pairs(config) do
                rows[#rows + 1] = escape(key) .. ":" .. encode(row, 0, {})
            end
        else
            rows[1] = '"1":' .. encode(config, 0, {})
        end

        if #rows > 0 then
            tables[#tables + 1] = '{"name":' .. escape(name) .. ',"rows":{' .. table.concat(rows, ",") .. '}}'
        end
    end
end

if #tables == 0 then
    return "no config tables"
end

return '{"channel":' .. escape(channel) .. ',"clientVersion":"1.5.0","tables":[' .. table.concat(tables, ",") .. "]}"

