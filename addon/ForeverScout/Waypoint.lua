-- ForeverScout – /way (1.0.47). Sajten skriver "/way <zon> <x> <y> <namn>" vid allt som har en plats; kommandot kommer
-- från tillägget TomTom och gör ingenting utan det (ägaren 2026-11-23). Finns TomTom – eller något annat tillägg som
-- redan äger /way – rör vi det inte. Annars sätter vi spelets egen kartmarkering när klienten tillåter den, och annars
-- en egen nål på världskartan. "/scoutway" fungerar alltid, och "/way clear" tar bort markeringen.
-- Inget sparas och inget skickas: det här läser bara det spelaren själv skriver.
local _, ns = ...
ns = ns or {}
local C = ns.core
if type(C) ~= "table" then return end
local say, T = C.say, C.T
local type, tonumber, tostring, pcall, pairs = type, tonumber, tostring, pcall, pairs

local W = { names = nil, pin = nil, map = nil, x = nil, y = nil }
ns.way = W

local function lower(s) return (tostring(s or ""):lower():gsub("^%s+", ""):gsub("%s+$", ""):gsub("%s+", " ")) end

-- "<zon> <x> <y> <namn>": zonen är allt före det första talparet, namnet allt efter. Decimalkomma godtas.
function W.parse(msg)
  local s = tostring(msg or ""):gsub("^%s+", ""):gsub("%s+$", "")
  local zone, xs, ys, name = s:match("^(.-)%s*(%d+[%.,]?%d*)[%s,;]+(%d+[%.,]?%d*)%s*(.*)$")
  if not xs then return nil end
  local x, y = tonumber((xs:gsub(",", "."))), tonumber((ys:gsub(",", ".")))
  if not x or not y or x < 0 or x > 100 or y < 0 or y > 100 then return nil end
  zone = zone:gsub("%s+$", "")
  return zone, x, y, name
end

-- Zonernas namn → kartans id, ur spelets egen kartlista (en gång per inloggning).
local function names()
  if W.names then return W.names end
  local t = {}
  if C_Map and C_Map.GetMapChildrenInfo then
    for _, root in pairs({ 946, 947 }) do
      local ok, list = pcall(C_Map.GetMapChildrenInfo, root, nil, true)
      if ok and type(list) == "table" then
        for _, m in pairs(list) do
          if type(m) == "table" and m.name and m.mapID then
            local k = lower(m.name)
            -- en riktig zon (mapType 3) går före en karta med samma namn (instans, kontinent)
            if not t[k] or m.mapType == 3 then t[k] = { id = m.mapID, name = m.name, zone = m.mapType == 3 } end
          end
        end
      end
    end
  end
  W.names = t
  return t
end

function W.mapFor(zone)
  if zone == nil or zone == "" then
    local ok, id = pcall(function() return C_Map.GetBestMapForUnit("player") end)
    if not ok or not id then return nil end
    local ok2, info = pcall(C_Map.GetMapInfo, id)
    return id, (ok2 and type(info) == "table" and info.name) or ""
  end
  local t, k = names(), lower(zone)
  if t[k] then return t[k].id, t[k].name end
  local hit, n = nil, 0     -- annars: en entydig början ("hillsbrad" → Hillsbrad Foothills)
  for name, m in pairs(t) do
    if name:sub(1, #k) == k then hit = m; n = n + 1 end
  end
  if n == 1 then return hit.id, hit.name end
  return nil
end

-- Egen nål på världskartan: syns bara när kartan visar rätt zon.
local function ownPin(map, x, y)
  local frame = _G.WorldMapFrame
  if type(frame) ~= "table" or type(CreateFrame) ~= "function" then return false end
  local canvas = (type(frame.GetCanvas) == "function" and frame:GetCanvas()) or (frame.ScrollContainer and frame.ScrollContainer.Child)
  if type(canvas) ~= "table" then return false end
  local ok = pcall(function()
    if not W.pin then
      local f = CreateFrame("Frame", nil, canvas)
      local tex = f:CreateTexture(nil, "OVERLAY")
      tex:SetTexture("Interface\TargetingFrame\UI-RaidTargetingIcon_1")
      tex:SetAllPoints(f)
      f:SetFrameLevel(5000)
      local since = 1
      f:SetScript("OnUpdate", function(_, elapsed)
        since = since + (tonumber(elapsed) or 0)
        if since < 0.2 then return end
        since = 0
        local shown = W.map and frame.GetMapID and frame:GetMapID() == W.map
        if shown then tex:Show() else tex:Hide() end
      end)
      W.pin = { f = f, tex = tex }
    end
    local w, h = canvas:GetWidth(), canvas:GetHeight()
    local size = w * 0.03
    W.pin.f:SetSize(size, size)
    W.pin.f:ClearAllPoints()
    W.pin.f:SetPoint("CENTER", canvas, "TOPLEFT", w * x / 100, -h * y / 100)
    W.pin.f:Show()
  end)
  return ok
end

function W.clear()
  W.map, W.x, W.y = nil, nil, nil
  pcall(function() if C_Map.ClearUserWaypoint then C_Map.ClearUserWaypoint() end end)
  if W.pin then pcall(function() W.pin.f:Hide() end) end
end

-- Returnerar "native" | "pin" | nil (ogiltigt) och säger i chatten vad som hände.
function W.set(msg)
  local L = T()
  local word = lower(msg)
  if word == "clear" or word == "reset" or word == "off" then W.clear(); say(L.way_cleared); return "clear" end
  local zone, x, y, name = W.parse(msg)
  if not zone then say(L.way_usage); return nil end
  local map, mapName = W.mapFor(zone)
  if not map then say(string.format(L.way_zone, zone)); return nil end
  local label = (name and name ~= "") and (" - " .. name) or ""
  local native = false
  pcall(function()
    if C_Map.CanSetUserWaypointOnMap and C_Map.SetUserWaypoint and UiMapPoint and C_Map.CanSetUserWaypointOnMap(map) then
      C_Map.SetUserWaypoint(UiMapPoint.CreateFromCoordinates(map, x / 100, y / 100))
      if C_SuperTrack and C_SuperTrack.SetSuperTrackedUserWaypoint then C_SuperTrack.SetSuperTrackedUserWaypoint(true) end
      native = true
    end
  end)
  if native then
    if W.pin then pcall(function() W.pin.f:Hide() end) end
    W.map, W.x, W.y = nil, nil, nil
    say(string.format(L.way_set, mapName, x, y, label))
    return "native"
  end
  W.map, W.x, W.y = map, x, y
  if ownPin(map, x, y) then
    say(string.format(L.way_pin, mapName, x, y, label))
    return "pin"
  end
  W.map = nil
  say(L.way_none)
  return nil
end

-- /way tas bara om ingen annan har det. Avgörs vid inloggningen, när alla tillägg är laddade.
function W.taken()
  if _G.TomTom or _G.SLASH_TOMTOM_WAY1 then return true end
  for k, v in pairs(_G) do
    if type(k) == "string" and k:sub(1, 6) == "SLASH_" and type(v) == "string" and v:lower() == "/way" and k:sub(1, 20) ~= "SLASH_FOREVERSCOUTWA" then
      return true
    end
  end
  return false
end

function W.register()
  if not SlashCmdList then return end
  SlashCmdList.FOREVERSCOUTWAY = function(msg) pcall(W.set, msg) end
  SLASH_FOREVERSCOUTWAY1 = "/scoutway"
  if not W.taken() then SLASH_FOREVERSCOUTWAY2 = "/way" end
end

if type(CreateFrame) == "function" then
  local ok, f = pcall(CreateFrame, "Frame")
  if ok and type(f) == "table" and type(f.RegisterEvent) == "function" then
    pcall(function()
      f:RegisterEvent("PLAYER_LOGIN")
      f:SetScript("OnEvent", function() pcall(W.register) end)
    end)
  end
end
