-- ForeverScout – the "About" window (1.0.53): what the addon does, what this account has collected, and whether the
-- Forever Scout app is connected. For the player who got the addon on its own (an addon site) and does not know that
-- the app uploads for them. Opens with "/scout about", and once per character at login when no upload
-- receipt from the app has ever been seen. Never in combat. Nothing is saved except "shown" in the per-character
-- options (never uploaded), and nothing is sent.
local _, ns = ...
ns = ns or {}
local C = ns.core
if type(C) ~= "table" then return end
local say, T = C.say, C.T
local type, tostring, pcall, pairs, ipairs = type, tostring, pcall, pairs, ipairs

local A = { frame = nil }
ns.about = A

A.URL = "guide.wow4ever.se/scout"

-- Posts collected on this account (the same tables /scout counts) and pictures taken.
function A.counts()
  local db = C.db()
  if type(db) ~= "table" then return 0, 0 end
  local finds = 0
  for _, k in ipairs({ "npcs", "trainers", "vendors", "quests", "objects", "loot", "flights", "mobs", "mail", "kills" }) do
    if type(db[k]) == "table" then for _ in pairs(db[k]) do finds = finds + 1 end end
  end
  local shots = 0
  if type(db.shots) == "table" then for _ in pairs(db.shots) do shots = shots + 1 end end
  return finds, shots
end

-- Has the app uploaded for this account? (the receipt file the app writes after each upload; at most 30 days old)
function A.connected()
  local ok, line = pcall(C.session.receipt)
  if ok and type(line) == "string" then return line end
  return nil
end

-- The window's text as lines (also what the offline test reads).
function A.lines()
  local L = T()
  local finds, shots = A.counts()
  local out = {
    L.about_lead,
    "",
    string.format(L.about_counts, finds, shots),
    "",
    L.about_collect,
    L.about_shot,
    L.about_compete,
    "",
  }
  local receipt = A.connected()
  if receipt then
    out[#out + 1] = L.about_app_on
    out[#out + 1] = receipt
  else
    out[#out + 1] = L.about_app_off
    out[#out + 1] = L.about_app_manual
  end
  return out, receipt ~= nil
end

local function build()
  local f = CreateFrame("Frame", "ForeverScoutAbout", UIParent, BackdropTemplateMixin and "BackdropTemplate" or nil)
  if not (f and f.CreateFontString and f.SetSize and f.CreateTexture) then return nil end
  f:SetSize(520, 330)
  f:SetPoint("CENTER", UIParent, "CENTER", 0, 60)
  f:SetFrameStrata("DIALOG")
  f:SetClampedToScreen(true)
  f:SetMovable(true)
  f:EnableMouse(true)
  f:RegisterForDrag("LeftButton")
  f:SetScript("OnDragStart", f.StartMoving)
  f:SetScript("OnDragStop", f.StopMovingOrSizing)
  local bg = f:CreateTexture(nil, "BACKGROUND")
  bg:SetAllPoints()
  bg:SetColorTexture(0.05, 0.04, 0.03, 0.94)
  local edge = f:CreateTexture(nil, "BORDER")
  edge:SetPoint("TOPLEFT"); edge:SetPoint("TOPRIGHT"); edge:SetHeight(28)
  edge:SetColorTexture(0.35, 0.25, 0.08, 0.95)
  local icon = f:CreateTexture(nil, "ARTWORK")
  icon:SetSize(20, 20)
  icon:SetPoint("TOPLEFT", 8, -4)
  icon:SetTexture("Interface\\AddOns\\ForeverScout\\ForeverScout")
  local title = f:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  title:SetPoint("TOPLEFT", 34, -8)
  f.title = title
  local close = CreateFrame("Button", nil, f, "UIPanelCloseButton")
  if close and close.SetPoint then close:SetPoint("TOPRIGHT", 2, 2) end
  local text = f:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
  text:SetPoint("TOPLEFT", 14, -40)
  text:SetPoint("TOPRIGHT", -14, -40)
  text:SetJustifyH("LEFT")
  text:SetJustifyV("TOP")
  if text.SetWordWrap then text:SetWordWrap(true) end
  if text.SetSpacing then text:SetSpacing(3) end
  f.text = text
  local label = f:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
  label:SetPoint("BOTTOMLEFT", 14, 44)
  f.label = label
  -- The address in a box of its own: the game cannot open a browser, but the text can be marked and copied.
  local box = CreateFrame("EditBox", nil, f, "InputBoxTemplate")
  if box and box.SetAutoFocus then
    box:SetAutoFocus(false)
    box:SetSize(250, 20)
    box:SetPoint("BOTTOMLEFT", 20, 18)
    box:SetScript("OnEscapePressed", function(self) self:ClearFocus() end)
    box:SetScript("OnEditFocusGained", function(self) self:HighlightText() end)
    box:SetScript("OnTextChanged", function(self) if self:GetText() ~= A.URL then self:SetText(A.URL); self:HighlightText() end end)
    f.box = box
  end
  local foot = f:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
  foot:SetPoint("BOTTOMRIGHT", -14, 22)
  f.foot = foot
  if type(UISpecialFrames) == "table" then UISpecialFrames[#UISpecialFrames + 1] = "ForeverScoutAbout" end
  return f
end

-- Opens the window. Returns true when it is shown; any failure falls back to the same lines in the chat – unless
-- quiet (the login intro: a window that cannot be drawn is then simply not shown).
function A.show(quiet)
  local lines = A.lines()
  local shown = false
  pcall(function()
    if type(CreateFrame) ~= "function" or type(UIParent) ~= "table" then return end
    A.frame = A.frame or build()
    local f = A.frame
    if not f then return end
    local L = T()
    f.title:SetText("Forever Scout " .. tostring(C.version or ""))
    f.text:SetText(table.concat(lines, "\n"))
    f.label:SetText(L.about_url)
    if f.box then f.box:SetText(A.URL); f.box:SetCursorPosition(0) end
    f.foot:SetText(L.about_foot)
    f:Show()
    shown = true
  end)
  if not shown and not quiet then
    for _, l in ipairs(lines) do if l ~= "" then say(l) end end
    say(T().about_url .. " " .. A.URL)
  end
  return shown
end

-- At login: once per character, and only while the app has never uploaded for this account. Not in combat (then it
-- waits for the next login). Returns true when the window was opened.
function A.intro()
  local opt = C.opt and C.opt()
  if type(opt) ~= "table" or opt.about then return false end
  if A.connected() then return false end
  if C.fighting() then return false end
  opt.about = 1
  return A.show(true)
end
