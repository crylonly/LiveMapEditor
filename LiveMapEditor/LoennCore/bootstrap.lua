local sources, owner, textureSize, hasMod, translation = lmeSource, lmeOwner, lmeTextureSize, lmeModExists, lmeTranslate
local nativeLoad, safeCall, hook = load, pcall, debug.sethook
local modules, loading = {}, {}
local requireModule
local remaining = 1200
local function tick()
    remaining = remaining - 1
    if remaining <= 0 then error("Lua instruction limit", 0) end
end
local function limit(action)
    hook(tick, "", 1000)
    local ok, value = safeCall(action)
    hook()
    if not ok then error(value, 0) end
    return value
end

local function copy(t)
    local out = {}
    for k, v in pairs(t or {}) do out[k] = v end
    return out
end
local function deep(t, copies)
    if type(t) ~= "table" then return t end
    copies = copies or {}
    if copies[t] then return copies[t] end
    local out = {}
    copies[t] = out
    for k, v in pairs(t) do out[k] = deep(v, copies) end
    return out
end
local function flip(t)
    local out = {}
    for k, v in pairs(t) do out[v] = k end
    return out
end
local function split(text, separator)
    separator = separator or ","
    local out, start = {}, 1
    if separator == "" then return {text} end
    while true do
        local at = text:find(separator, start, true)
        if not at then table.insert(out, text:sub(start)); return out end
        table.insert(out, text:sub(start, at - 1))
        start = at + #separator
    end
end
local function vec(x, y) return {x=x or 0, y=y or 0} end
local function parseHex(color)
    if type(color)~="string" then return false,0,0,0 end
    local digits=color:match("^#?([0-9a-fA-F]+)$")
    if not digits or (#digits~=6 and #digits~=8) then return false,0,0,0 end
    local r,g,b,a=digits:match("^(..)(..)(..)(.*)$")
    return true,tonumber(r,16)/255,tonumber(g,16)/255,tonumber(b,16)/255,
        #a==2 and tonumber(a,16)/255 or nil
end
local xna
local function findColor(name)
    if type(name)~="string" then return false,false end
    if not xna then
        xna={}
        for k,v in pairs(requireModule("consts.xna_colors","Celeste")) do
            if type(k)=="string" then xna[k:lower()]={v,k} end
        end
    end
    local match=xna[name:lower()]
    if match then return match[1],match[2] end
    return false,false
end
local utils = {
    startsWith = function(s,p) return s:sub(1,#p) == p end,
    endsWith = function(s,p) return p == "" or s:sub(-#p) == p end,
    split = split, splitpath = split,
    convertToUnixPath = function(s) return (s:gsub("\\", "/")) end,
    joinpath = function(...) return table.concat({...}, "/") end,
    deepcopy = deep, shallowcopy = copy,
    callIfFunction = function(v, ...) if type(v)=="function" then return v(...) end; return v end,
    clamp = function(v,min,max) return math.max(min, math.min(max,v)) end,
    round = function(v) return math.floor(v + 0.5) end,
    rectangle = function(x,y,w,h) return {x=x,y=y,width=w,height=h} end,
    aabbCheckInline = function(x,y,w,h,a,b,c,d) return x<a+c and x+w>a and y<b+d and y+h>b end,
    concat = function(a,b) local result={}; for _,v in ipairs(type(a)=="table" and a or {}) do result[#result+1]=v end; for _,v in ipairs(type(b)=="table" and b or {}) do result[#result+1]=v end; return result end,
    mod1 = function(i,n) return (i-1)%n+1 end,
    unpackIfTable = function(a,b) if type(a)=="table" then return table.unpack(a) end; return a,b end,
    setSimpleCoordinateSeed = function(x,y) math.randomseed((math.floor(x or 0)*73856093) ~ (math.floor(y or 0)*19349663)) end,
    packColor = function(r,g,b,a) return {r,g,b,a} end,
    parseHexColor=parseHex, getXNAColor=findColor,
    getColor=function(color)
        if type(color)=="table" then return (#color==3 or #color==4) and color or nil end
        if type(color)~="string" then return nil end
        local named=findColor(color)
        if named then return copy(named) end
        local ok,r,g,b,a=parseHex(color)
        return ok and {r,g,b,a} or false
    end,
    titleCase = function(s) return (s:gsub("%a[%w_]*", function(w) return w:sub(1,1):upper() .. w:sub(2) end)) end,
    humanizeVariableName = function(s) return (s:gsub("_", " "):gsub("(%l)(%u)", "%1 %2")) end
}
local function empty() return {} end
local function rectangle(x,y,w,h)
    return {x=w < 0 and x+w or x,y=h < 0 and y+h or y,width=math.abs(w),height=math.abs(h),_type="rectangle"}
end
local function drawableRectangle(mode,x,y,w,h,color)
    local d = {x=x or 0,y=y or 0,width=w or 1,height=h or 1,color=color,mode=mode}
    function d:getRectangle() return utils.rectangle(self.x,self.y,self.width,self.height) end
    function d:getDrawableSprite() return self end
    function d:setColor(value) self.color=value; return self end
    return d
end
local function drawableBounds(d)
    if type(d) ~= "table" then return nil end
    if type(d.getRectangle)=="function" then return d:getRectangle() end
    local l,t,r,b
    for _,v in ipairs(d) do
        local q=drawableBounds(v)
        if q then
            l,t=math.min(l or q.x,q.x),math.min(t or q.y,q.y)
            r,b=math.max(r or q.x+q.width,q.x+q.width),math.max(b or q.y+q.height,q.y+q.height)
        end
    end
    if l then return utils.rectangle(l,t,r-l,b-t) end
end
local function drawableLine(points,color,thickness)
    local d={points=points or {},color=color,thickness=thickness or 1,offsetX=0,offsetY=0}
    function d:setOffset(x,y) self.offsetX,self.offsetY=x,y; return self end
    function d:setMagnitudeOffset() return self end
    function d:getDrawableSprite() return {} end
    function d:getRectangle()
        local l,t,r,b
        for i=1,#self.points-1,2 do
            local x,y=self.points[i],self.points[i+1]
            l,t=math.min(l or x,x),math.min(t or y,y); r,b=math.max(r or x,x),math.max(b or y,y)
        end
        if l then return utils.rectangle(l+self.offsetX,t+self.offsetY,r-l+self.thickness,b-t+self.thickness) end
    end
    return d
end
local recordedPaths
local function recordPath(closed, points, ...)
    if not recordedPaths then return end
    if type(points) ~= "table" then points={points,...} end
    if #points >= 6 and #points <= 128 then
        recordedPaths[#recordedPaths+1]={points=points, closed=closed}
    end
end
local drawingApi = {
    graphics={setColor=function() end, getColor=function() return 1,1,1,1 end,
        polygon=function(_, points, ...) recordPath(true, points, ...) end,
        line=function(points, ...) recordPath(false, points, ...) end,
        rectangle=function() end, circle=function() end},
    math={triangulate=function(points) recordPath(true, points); return {} end}
}
local function inspectDrawables(value, seen)
    if type(value) ~= "table" or seen[value] then return end
    seen[value]=true
    if value.points then recordPath(false, value.points) end
    if value.callback then safeCall(value.callback, table.unpack(value.arguments)) end
    for _, child in ipairs(value) do inspectDrawables(child, seen) end
end
local function sprite(texture, entity)
    entity = entity or {}
    local width,height = textureSize(texture)
    width,height = width or 16,height or 16
    local s = {texture=texture, x=entity.x or 0, y=entity.y or 0, justificationX=entity.jx or entity.justificationX or .5,
        justificationY=entity.jy or entity.justificationY or .5, meta={width=width,height=height,realWidth=width,realHeight=height},
        scaleX=entity.sx or entity.scaleX or 1, scaleY=entity.sy or entity.scaleY or 1, rotation=entity.rotation or 0}
    local function pair(x,y) if type(x)=="table" then return x.x or x[1],x.y or x[2] end; return x,y end
    function s:setPosition(x,y) self.x,self.y=pair(x,y); return self end
    function s:addPosition(x,y) x,y=pair(x,y); self.x,self.y=self.x+x,self.y+y; return self end
    function s:setJustification(x,y) self.justificationX,self.justificationY=pair(x,y); return self end
    function s:setOffset(x,y) self.offsetX,self.offsetY=pair(x,y); return self end
    function s:setAdditionalOffset(x,y) self.renderOffsetX,self.renderOffsetY=pair(x,y); return self end
    function s:getRectangle()
        local dx=self.offsetX or width*self.justificationX+(self.renderOffsetX or 0)
        local dy=self.offsetY or height*self.justificationY+(self.renderOffsetY or 0)
        local sx,sy=self.scaleX or 1,self.scaleY or 1
        local w,h=self.meta.width,self.meta.height
        local c,s=math.cos(self.rotation or 0),math.sin(self.rotation or 0)
        local l,t,r,b
        for _,px in ipairs({-dx,w-dx}) do for _,py in ipairs({-dy,h-dy}) do
            local x,y=self.x+px*sx*c-py*sy*s,self.y+px*sx*s+py*sy*c
            l,t=math.min(l or x,x),math.min(t or y,y); r,b=math.max(r or x,x),math.max(b or y,y)
        end end
        return utils.rectangle(math.floor(l),math.floor(t),math.ceil(r)-math.floor(l),math.ceil(b)-math.floor(t))
    end
    function s:setScale(x,y) x,y=pair(x,y); self.scaleX,self.scaleY=x,y or x; return self end
    function s:setColor() return self end
    function s:setRotation(value) self.rotation=value; return self end
    function s:useRelativeQuad(x,y,w,h) self.quad={x=x,y=y,width=w,height=h}; self.meta.width,self.meta.height=w,h; return self end
    function s:getDrawableSprite() return self end
    return s
end
local compatibility = {
    utils = utils,
    logging = { info=empty, warning=empty, warn=empty, error=empty, debug=empty },
    atlases = { gameplay = {}, gui = {} },
    vector = { new=vec },
    ["structs.drawable_sprite"] = { fromTexture=sprite },
    ["structs.drawable_rectangle"] = { fromRectangle=drawableRectangle },
    ["structs.drawable_line"] = { fromPoints=drawableLine },
    ["structs.drawable_nine_patch"] = { fromTexture=function(texture,options,x,y,w,h)
        local panel=drawableRectangle("fill",x,y,w,h)
        function panel:getDrawableSprite() return {sprite(texture,{x=x,y=y,jx=0,jy=0})} end
        return panel
    end },
    ["structs.drawable_text"] = { fromText=function(text,x,y,w,h) return drawableRectangle("text",x,y,w,h) end },
    ["structs.drawable_function"] = { fromFunction=function(fn, ...) return {callback=fn,arguments={...}} end },
    ["structs.node"] = { new=vec, create=vec },
    ["structs.rectangle"] = { create=rectangle },
    entities = {registeredEntities={}, getDrawableRectangle=drawableBounds,
        getEntityRectangle=function(e) return utils.rectangle(e.x,e.y,e.width or 8,e.height or 8) end},
    ["utils.drawing"] = {callKeepOriginalColor=function(f, ...) return f(...) end},
    triggers = {registeredTriggers={}, getDrawableDisplayText=function(trigger) return trigger._name or "" end,
        triggerColor=function() return {0.2,0.4,0.7,0.3},{0.5,0.7,1,1},{1,1,1,1} end},
    ["helpers.fake_tiles"] = { getTilesOptions=empty, getTilesetOptions=empty,
        getEntitySpriteFunction=function() return empty end,
        getPlacementMaterial=function(fallback) return fallback or "3" end,
        addTileFieldInformation=function(info,key,layer,room,item)
            return function()
                local fields=copy(type(info)=="function" and info(room,item) or info)
                fields[key]={fieldType="string"}
                return fields
            end
        end,
        getFieldInformation=function(key) return function() return {[key or "tiletype"]={fieldType="string"}} end end },
    ["loaded_state"] = {},
    utf8 = copy(utf8),
    ["utils.data"] = { newTable=empty },
    ["viewport_handler"] = {getRoomCoordinates=function(room,x,y)
        -- Only supports explicit coordinate conversion. A Lönn pointer or camera does not exist here.
        if type(x)=="number" and type(y)=="number" then return x-(room.x or 0),y-(room.y or 0) end
    end}
}

local safe = {
    assert=assert,error=error,ipairs=ipairs,next=next,pairs=pairs,select=select,tonumber=tonumber,
    tostring=tostring,type=type,rawequal=rawequal,rawget=rawget,rawset=rawset,
    setmetatable=setmetatable,getmetatable=function(v) if type(v)=="table" then return getmetatable(v) end end,
    unpack=table.unpack, utf8=copy(utf8), math=copy(math), string=copy(string), table=copy(table),
    love=drawingApi
}
safe.math.atan2 = math.atan
safe.table.shallowcopy, safe.table.deepcopy, safe.table.flip = copy, deep, flip
safe.table.unpack = table.unpack
safe.table.keys = function(t) local result = {}; for key in pairs(t) do result[#result+1]=key end; return result end
safe.string.split = split
safe.math.log10 = function(x) return math.log(x, 10) end
safe.pcall = function(f, ...)
    local result = table.pack(safeCall(f, ...))
    if remaining <= 0 then error(result[2], 0) end
    return table.unpack(result, 1, result.n)
end

local function language(mod)
    local function member(key)
        return setmetatable({}, {
            __index=function(_, part)
                if part == "_exists" then return translation(mod, key) ~= nil end
                return member(key == "" and tostring(part) or key .. "." .. tostring(part))
            end,
            __tostring=function() return translation(mod, key) or key end
        })
    end
    return member("")
end
utils.tryrequire = function(name) return safeCall(requireModule, name, owner) end
requireModule = function(name, provider)
    assert(type(name) == "string" and (provider == nil or type(provider) == "string"), "Invalid require")
    if name == "mods" then
        return {
            requireFromPlugin = function(n, mod)
                if mod and not hasMod(mod) then return nil end
                return requireModule(n, mod or provider)
            end,
            findModFiletype = empty, getModNamesFromMetadata = empty,
            getModMetadataFromPath = empty, getEntityModPrefix = function() return "" end,
            getModNames = empty, hasLoadedMod = hasMod,
            findLoadedMod = function(mod) return hasMod(mod) and {Name=mod} or nil end,
            getModSettings = empty
        }
    end
    if name == "language_registry" then return {getLanguage=function() return language(provider or owner) end} end
    if compatibility[name] then return compatibility[name] end
    local code, sourceOwner, label = sources(name, provider or owner)
    if not code then error("Unsupported Loenn module: " .. name, 2) end
    if modules[label] ~= nil then return modules[label] end
    if loading[label] then error("Circular Loenn module: " .. name, 2) end
    loading[label] = true
    local env = copy(safe)
    env._G = env
    env.require = function(n) return requireModule(n, sourceOwner) end
    local chunk, reason = nativeLoad(code, "@" .. label, "t", env)
    if not chunk then
        local normalized = sources(name, provider or owner, true)
        if normalized and normalized ~= code then chunk, reason = nativeLoad(normalized, "@" .. label, "t", env) end
    end
    if not chunk then error(reason, 2) end
    local value = chunk()
    loading[label] = nil
    if value == nil then value = true end
    modules[label] = value
    return value
end

local function value(v, ...)
    if type(v) == "function" then return v(...) end
    return v
end
local function diagnosticValue(errors, label, v, ...)
    local ok, result = safeCall(value, v, ...)
    if not ok then
        if remaining <= 0 then error(result, 0) end
        table.insert(errors, label .. ": " .. tostring(result))
        return nil
    end
    return result
end
local function polygon(handler, data, room, minimum, maximum, line)
    if maximum == -1 then maximum=16 end
    if type(maximum) ~= "number" or maximum < 2 or (minimum or 0) > 16 then return nil end
    if not handler.sprite and not handler.draw and not handler.drawSelected and not line then return nil end
    local points={{x=27,y=29}}
    local example=copy(data)
    example.x,example.y=points[1].x,points[1].y
    example.nodes={}
    local count=math.min(16,maximum,math.max(4,minimum or 0))
    for i=1,count do
        local theta=i*2*math.pi/(count+1)
        local point={x=73+math.floor(46*math.cos(theta)), y=29+math.floor(46*math.sin(theta))}
        example.nodes[i]=point
        points[i+1]=point
    end
    recordedPaths={}
    local ok, sprite= safeCall(value,handler.sprite,room,example)
    if ok then inspectDrawables(sprite,{}) end
    if handler.draw then safeCall(handler.draw,room,example) end
    if handler.drawSelected then safeCall(handler.drawSelected,room,example._type,example,{1,1,1,1}) end
    if example._type == "trigger" and type(line)=="string" and line ~= "line" and line ~= "fan" and line ~= "circle" then
        for name, callback in pairs(handler) do
            if type(name)=="string" and name:match("renderSelected$") and type(callback)=="function" then
                safeCall(callback,room,example,{1,1,1,1})
            end
        end
    end
    local paths=recordedPaths
    recordedPaths=nil
    local function matches(path, first)
        local coords=path.points
        local n=#coords/2
        if not path.closed and (coords[1]~=coords[#coords-1] or coords[2]~=coords[#coords]) then return false end
        if coords[1]==coords[#coords-1] and coords[2]==coords[#coords] then n=n-1 end
        if n ~= #points-first+1 then return false end
        -- Accept rotation/reversal of the same ordered boundary, never a bounding box or a fan.
        for start=0,n-1 do
            for _, direction in ipairs({1,-1}) do
                local same=true
                for i=0,n-1 do
                    local p=points[first+(start+direction*i)%n]
                    if coords[2*i+1]~=p.x or coords[2*i+2]~=p.y then same=false; break end
                end
                if same then return true end
            end
        end
    end
    for _,path in ipairs(paths) do
        if matches(path,1) then return "anchor" end
        if #points >= 4 and matches(path,2) then return "nodes" end
    end
end
local function geometry(handler, errors, data, room)
    local function pair(key)
        local member = handler[key]
        if type(member) ~= "function" then return type(member) == "table" and member or {} end
        local ok, a, b = safeCall(member, room, data)
        if not ok and remaining <= 0 then error(a, 0) end
        if not ok then table.insert(errors,key .. ": " .. tostring(a)); return {} end
        return type(a) == "table" and a or {a,b}
    end
    local visual = diagnosticValue({}, "sprite", handler.sprite, room, data)
    local drawBounds = diagnosticValue({}, "drawable bounds", drawableBounds, visual)
    local texture = diagnosticValue({}, "texture", handler.texture, room, data)
    if type(visual) == "table" and not visual.texture then
        for _, item in ipairs(visual) do if type(item) == "table" and item.texture then visual = item; break end end
    end
    if not handler.sprite and type(texture) == "string" then
        visual = sprite(texture, data)
        local justifyX, justifyY = table.unpack(pair("justification"))
        local offsetX, offsetY = table.unpack(pair("offset"))
        if justifyX and justifyY then visual:setJustification(justifyX, justifyY) end
        if offsetX and offsetY then visual:setAdditionalOffset(offsetX, offsetY) end
        local scaleX,scaleY=table.unpack(pair("scale"))
        if scaleX then visual:setScale(scaleX,scaleY) end
        visual.rotation=diagnosticValue({}, "rotation", handler.rotation, room, data) or 0
        drawBounds = visual:getRectangle()
    end
    if type(visual) == "table" and visual.texture then
        local justifyX,justifyY = visual.justificationX or visual.justifyX or .5,visual.justificationY or visual.justifyY or .5
        local width,height = textureSize(visual.texture)
        local offsetX = visual.offsetX and (visual.offsetX-(width or 16)*justifyX) or visual.renderOffsetX or 0
        local offsetY = visual.offsetY and (visual.offsetY-(height or 16)*justifyY) or visual.renderOffsetY or 0
        if not width then drawBounds=nil end
        visual = {texture=visual.texture, x=(visual.x or 0)-(data.x or 0), y=(visual.y or 0)-(data.y or 0),
            justifyX=justifyX, justifyY=justifyY, quad=visual.quad, sx=visual.scaleX, sy=visual.scaleY, rotation=visual.rotation,
            originX=offsetX,originY=offsetY}
    else visual = nil end
    local function relative(rect, point)
        if type(rect) ~= "table" or type(rect.x) ~= "number" or type(rect.y) ~= "number" then return nil end
        return {x=rect.x-(point.x or 0), y=rect.y-(point.y or 0), width=rect.width, height=rect.height}
    end
    local selection, nodeSelections
    if handler.selection then
        local ok, main, nodes = safeCall(value, handler.selection, room, data)
        if not ok and remaining <= 0 then error(main, 0) end
        if ok then selection, nodeSelections = relative(main, data), nodes end
    end
    selection = selection or relative(diagnosticValue({}, "rectangle", handler.rectangle, room, data), data)
    if not selection and data.width and data.height then selection={x=0,y=0,width=data.width,height=data.height} end
    selection = selection or relative(drawBounds,data)
    local nodeBounds = {}
    for i, node in ipairs(type(data.nodes) == "table" and data.nodes or {}) do
        local rect = type(nodeSelections) == "table" and (nodeSelections[i] or (i == 1 and nodeSelections.x and nodeSelections)) or nil
        rect = rect or diagnosticValue({}, "nodeRectangle", handler.nodeRectangle, room, data, node, i)
        if not rect then
            local sprite = diagnosticValue({}, "nodeSprite", handler.nodeSprite, room, data, node, i)
            if type(sprite) == "table" and not sprite.getRectangle then sprite = sprite[1] end
            if type(sprite) == "table" then rect = diagnosticValue({}, "node sprite bounds", sprite.getRectangle, sprite) end
        end
        nodeBounds[i] = relative(rect, node)
    end
    local limits=pair("nodeLimits")
    local line=diagnosticValue(errors, "nodeLineRenderType", handler.nodeLineRenderType, data)
    return {resize=pair("canResize"), minimum=pair("minimumSize"), maximum=pair("maximumSize"), nodes=limits,
        selection=selection, nodeBounds=nodeBounds,
        sprite=visual, texture=texture,
        line=line, polygon=diagnosticValue(errors,"closed node boundary",polygon,handler,data,room,limits[1],limits[2],line),
        nodeVisibility=diagnosticValue(errors, "nodeVisibility", handler.nodeVisibility, data), category=handler.category}
end
local function definition(handler, context, fallback, room)
    local data, errors, hidden = {}, {}, {}
    local kind = handler.kind or context._type
    for k, v in pairs(context) do data[k] = v end
    data._name = handler.name or fallback
    data._type = kind
    local defaults = diagnosticValue(errors, "defaults", handler.defaultData or handler.defaultValues, data, room) or {}
    if type(defaults) ~= "table" then table.insert(errors, "defaults must return a table"); defaults = {} end
    for k, v in pairs(defaults) do if data[k] == nil then data[k] = v end end
    local validationKey, validationValue, validationText = data._lmeValidationField, data._lmeValidationValue, data._lmeValidationText
    data._lmeValidationField,data._lmeValidationValue,data._lmeValidationText=nil,nil,nil
    local info = diagnosticValue(errors, "fieldInformation", handler.fieldInformation, data, room) or {}
    if type(info) ~= "table" then table.insert(errors, "fieldInformation must return a table"); info = {} end
    local fields, validation = {}, nil
    for name, descriptor in pairs(info) do
        if type(name) == "string" and type(descriptor) == "table" then
            local field = {minimumValue=descriptor.minimumValue, maximumValue=descriptor.maximumValue,
                description=descriptor.description, useAlpha=descriptor.useAlpha, allowEmpty=descriptor.allowEmpty}
            field.options = diagnosticValue(errors, name .. ".options", descriptor.options, data, room)
            field.fieldType = diagnosticValue(errors, name .. ".fieldType", descriptor.fieldType, data, room)
            field.editable = diagnosticValue(errors, name .. ".editable", descriptor.editable, data, room)
            local visible = diagnosticValue(errors, name .. ".visible", descriptor.visible, data, room)
            if visible == false or diagnosticValue(errors, name .. ".hidden", descriptor.hidden, data, room) == true then hidden[#hidden+1]=name end
            field.hasValidator=type(descriptor.validator)=="function"
            field.transformsText=field.fieldType=="string" and type(descriptor.valueTransformer)=="function"
            if validationKey == name and field.hasValidator then
                local result=diagnosticValue(errors,name..".validator",descriptor.validator,validationValue,validationText,data,room)
                validation=result==true and "ok" or type(result)=="string" and result or "Value rejected by Loenn definition"
            end
            field.validator=nil
            fields[name] = field
        end
    end
    local placements = diagnosticValue(errors, "placements", handler.placements, data, room)
    local props = data
    if kind ~= "effect" then
        props = {x=0,y=0}
        local first = type(placements)=="table" and (placements[1] or placements)
        if first and type(first.data)=="table" then for k,v in pairs(first.data) do props[k]=v end end
        for k,v in pairs(data) do props[k]=v end
        if not props.nodes then props.nodes={{x=props.x,y=props.y}} end
    end
    return {
        name = handler.name or fallback, displayName = handler.displayName,
        placements = placements,
        geometry = kind ~= "effect" and diagnosticValue(errors, "preview/geometry", geometry, handler, errors, props, room),
        defaultData = defaults, fieldInformation = fields,
        fieldOrder = diagnosticValue(errors, "fieldOrder", handler.fieldOrder, data, room),
        ignoredFields = utils.concat(diagnosticValue(errors, "ignoredFields", handler.ignoredFields, data, room),hidden),
        foreground = diagnosticValue(errors, "canForeground", handler.canForeground, data, room),
        background = diagnosticValue(errors, "canBackground", handler.canBackground, data, room),
        errors = errors, validation=validation
    }
end

function lmeExtract(module, kind, fallback, wanted, context, room)
    return limit(function()
        local content = requireModule(module, owner)
        if type(content) == "function" then content = content() end
        if content == true or content == false then return {} end
        assert(type(content) == "table", "Plugin returned no definitions")
        local handlers = content[1] and content or {content}
        local result = {}
        context._type = kind
        room.entities=room.entities or {}
        room.triggers=room.triggers or {}
        for _, handler in ipairs(handlers) do
            if type(handler) == "table" and (not wanted or (handler.name or fallback) == wanted) then
                local ok, extracted = safeCall(definition, handler, context, fallback, room)
                if not ok and remaining <= 0 then error(extracted, 0) end
                table.insert(result, ok and extracted or {name=handler.name or fallback,error=tostring(extracted)})
            end
        end
        return result
    end)
end
