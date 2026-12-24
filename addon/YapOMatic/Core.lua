-- Yap-o-Matic: the app types "/yap <text>" (or "/yap+ <part>" for long text) and presses
-- Enter; that Enter is the hardware event that lets us send to restricted channels.
local addonName, ns = ...

local db
local buffer, bufferTime = {}, 0
-- Who /r would answer: a character name, or a Battle.net friend (bnID set) whose name is a
-- protected |K..|k string chat can show but nothing else can read.
local lastWhisperFrom, lastWhisperBN

local rawSend = (C_ChatInfo and C_ChatInfo.SendChatMessage) or SendChatMessage

local function say(text)
  DEFAULT_CHAT_FRAME:AddMessage("|cff66ccffYap-o-Matic:|r " .. text)
end
ns.Say = say

-- WoW hides Lua errors by default and some calls return a "restricted" flag instead
-- of failing, so report both instead of failing silently. The flag may be a secret
-- value on modern clients, where even comparing it can error; hence the pcall.
local function report(what, ok, result)
  if not ok then
    say("|cffff5555" .. what .. " failed: " .. tostring(result) .. "|r")
  elseif pcall(function() return result == true end) and result == true then
    say("|cffff5555WoW blocked the " .. what .. ".|r")
  end
end

local function sendChat(text, chatType, dest)
  if db.debug then say("-> " .. chatType .. (dest and (" " .. tostring(dest)) or "") .. ": " .. text) end
  if chatType == "BN_WHISPER" then report("message", pcall(BNSendWhisper, dest, text)); return end
  report("message", pcall(rawSend, text, chatType, nil, dest))
end


local function copy(v)
  if type(v) ~= "table" then return v end
  local t = {}
  for k, x in pairs(v) do t[k] = copy(x) end
  return t
end

-- Fill in settings added since the user's saved copy; never overwrite their edits.
local function initDB()
  YapOMaticDB = YapOMaticDB or {}
  -- Before 0.25 a checkbox lowercased the first letter; it's now one of the case choices.
  if YapOMaticDB.lowerFirst ~= nil then
    if YapOMaticDB.case == nil and YapOMaticDB.lowerFirst then YapOMaticDB.case = "first" end
    YapOMaticDB.lowerFirst = nil
  end
  local grown = (YapOMaticDB.listsVersion or 0) < ns.Defaults.listsVersion
  for k, v in pairs(ns.Defaults) do
    if YapOMaticDB[k] == nil then YapOMaticDB[k] = copy(v) end
  end
  db = YapOMaticDB
  -- Slang and corrections were copied whole at install, so default entries added since are
  -- appended here, once: an entry the user deletes afterwards stays deleted.
  if grown then
    local have = {}
    for _, s in ipairs(db.slang) do have[s:lower()] = true end
    for _, s in ipairs(ns.Defaults.slang) do if not have[s:lower()] then db.slang[#db.slang + 1] = s end end
    have = {}
    for _, c in ipairs(db.corrections) do have[c[1]:lower()] = true end
    for _, c in ipairs(ns.Defaults.corrections) do
      if not have[c[1]:lower()] then db.corrections[#db.corrections + 1] = copy(c) end
    end
    db.listsVersion = ns.Defaults.listsVersion
  end
end

-- For Options.lua.
function ns.GetDB() return db end
-- Whether a dictation from the app has ever arrived (saved): until then the settings page says the addon
-- needs the free app (docs/adr/0002, rule 5).
function ns.HeardFromApp() return db ~= nil and db.heardFromApp == true end
function ns.ResetDB() YapOMaticDB = nil; initDB() end

-- "Trade" -> channel number, matching joined channels by name prefix ("Trade - City").
local function channelIndex(name)
  local list = { GetChannelList() }
  for i = 1, #list, 3 do
    local id, cname = list[i], list[i + 1]
    if type(cname) == "string" and cname:lower():find(name:lower(), 1, true) == 1 then return id, cname end
  end
  local id = GetChannelName(name)
  if id and id > 0 then return id, name end
end

-- Target string -> chatType, destination, label, targetToRemember  (or nil, error)
local function resolve(target)
  local kind, arg = target:match("^([%u_]+):?(.*)$")
  if not kind then return nil, "Unknown target '" .. target .. "'." end
  if kind == "CHANNEL" then
    local id, name = channelIndex(arg)
    if not id then return nil, "You're not in a channel called " .. arg .. "." end
    return "CHANNEL", id, name, target
  elseif kind == "REPLY" then
    if not lastWhisperFrom then return nil, "Nobody has whispered you since you logged in." end
    -- A Battle.net id lasts only this session, so "no channel word" later replies again.
    if lastWhisperBN then return "BN_WHISPER", lastWhisperBN, lastWhisperFrom, "REPLY" end
    return "WHISPER", lastWhisperFrom, lastWhisperFrom, "WHISPER:" .. lastWhisperFrom
  elseif kind == "WHISPER" then
    return "WHISPER", arg, arg, target
  elseif not ns.IsSendChat(kind) then
    -- A channel's name without CHANNEL: in front ("myalts" as the Custom fallback): send there if you're in it.
    if not target:find(":", 1, true) then
      local id, name = channelIndex(target)
      if id then return "CHANNEL", id, name, "CHANNEL:" .. name end
    end
    return nil, "There's no chat called " .. target .. ", and you're not in a channel by that name. "
      .. "Use GUILD, PARTY, RAID, SAY, WHISPER ... or CHANNEL: and a channel's name."
  end
  -- The server drops these without a word when you're not in one, so say so here.
  if (kind == "GUILD" or kind == "OFFICER") and IsInGuild and not IsInGuild() then
    return nil, "You're not in a guild."
  elseif kind == "PARTY" and IsInGroup and not IsInGroup() then
    return nil, "You're not in a party."
  elseif (kind == "RAID" or kind == "RAID_WARNING") and IsInRaid and not IsInRaid() then
    return nil, "You're not in a raid."
  end
  return kind, nil, _G["CHAT_MSG_" .. kind] or kind:lower(), target
end

---------------------------------------------------------------------------------------------
-- Debug log (/yom debug log): what each dictation became, for the app's debug recordings. The app matches
-- entries to its recordings by text and time and uses sent edits and /yom fix as the right answer.
-- YapOMaticDebug (account-wide SavedVariables): { log = { entry, ... } }, oldest first, the last 500.

local DEBUG_LOG_MAX = 500
-- /yom debug test (this session only): each whisper is logged as meant for the player's target ("meant"),
-- with every name it was matched against ("names", "namesFrom"), so the app can label the recording
-- with its recipient and the dev tools can run the name matching on it again.
local whisperTest = false

local function logEntry(text)
  if not db.debugLog then return nil end
  YapOMaticDebug = YapOMaticDebug or {}
  YapOMaticDebug.log = YapOMaticDebug.log or {}
  local log = YapOMaticDebug.log
  local e = { at = time and time() or 0, heard = text, mode = db.mode }
  if ns.TargetName then
    local ok, name = pcall(ns.TargetName)
    if ok then e.targetName = name end
  end
  log[#log + 1] = e
  while #log > DEBUG_LOG_MAX do table.remove(log, 1) end
  return e
end

local function lastLogEntry()
  local log = YapOMaticDebug and YapOMaticDebug.log
  return log and log[#log]
end

-- The message is the last restWords words before any "send it": keep the words around it, so the app
-- can rebuild the whole sentence from an edited message.
local function logSplit(e, r)
  if not e then return end
  local w = ns.Words(e.heard)
  local stop = #w - (r.sendWords or 0)
  local start = stop - (r.restWords or 0)
  e.prefix = table.concat(w, " ", 1, math.max(start, 0))
  e.suffix = table.concat(w, " ", stop + 1, #w)
end

-- "friend 12, group 4, guild 230": how many names each source gave, for the debug log.
local function logKnown(from)
  local n, keys = {}, {}
  for name, src in pairs(from) do
    if name:sub(1, 1) ~= "!" then -- "!source" keys hold a source's error, not a name
      if not n[src] then n[src] = 0; keys[#keys + 1] = src end
      n[src] = n[src] + 1
    end
  end
  table.sort(keys)
  local out = {}
  for _, k in ipairs(keys) do out[#out + 1] = k .. " " .. n[k] end
  return table.concat(out, ", ")
end

local function logSent(e, text)
  if e then e.sent = e.sent and (e.sent .. " " .. text) or text; e.result = "sent" end
end

---------------------------------------------------------------------------------------------
-- Learned corrections: a /yom fix, or an edit in the confirm box, shows what was heard and what
-- was meant. The stretches that differ (ns.DiffPairs) become corrections, as db.learn says.
-- An item is a { heard, written } pair for db.corrections, or a word for db.slang.

local last           -- the last dictation: { heard = "...", fix = what /yom fix said it was }
local offered = {}   -- "ask": items waiting for /yom learn
local lastLearned    -- for /yom unlearn

local function describe(item)
  if type(item) == "string" then return "always write \"" .. item .. "\"" end
  return "\"" .. item[1] .. "\" = \"" .. item[2] .. "\""
end

-- Where an item is in its list (same heard side, or the same word in any case), if anywhere.
local function listed(item)
  local list = type(item) == "string" and db.slang or db.corrections
  for i, x in ipairs(list) do
    local same
    if type(item) == "string" then same = x:lower() == item:lower() else same = x[1]:lower() == item[1]:lower() end
    if same then return i, x, list end
  end
  return nil, nil, list
end

local function known(item)
  local _, x = listed(item)
  if not x then return false end
  if type(item) == "string" then return x == item end
  return x[2] == item[2]
end

local function keep(item)
  local i, _, list = listed(item)
  if i then table.remove(list, i) end -- an older answer for the same words would win otherwise
  list[#list + 1] = item
  lastLearned = item
  say("Learned: " .. describe(item) .. ". /yom unlearn takes it back.")
end

local function learn(heard, meant)
  local found, slang = ns.DiffPairs(heard, meant)
  for _, s in ipairs(slang) do found[#found + 1] = s end
  offered = {}
  for _, item in ipairs(found) do
    if not known(item) then
      if db.learn == "auto" then
        keep(item)
      elseif db.learn == "twice" then
        db.seenPairs = db.seenPairs or {}
        local k = describe(item)
        if db.seenPairs[k] then db.seenPairs[k] = nil; keep(item) else db.seenPairs[k] = true end
      else
        offered[#offered + 1] = item
        say("Fix this every time? " .. describe(item) .. " - /yom learn saves it.")
      end
    end
  end
end

---------------------------------------------------------------------------------------------
-- Confirm box: shows the text, Enter sends (a hardware event, so any channel works). Two looks
-- (db.boxStyle): "modern", a rounded dark card with the goblin, the chat as a coloured chip and key
-- hints; and "classic", the tooltip-style box of 0.35 and before. One frame and one edit box either way.

local confirm = CreateFrame("Frame", "YapOMaticConfirm", UIParent, "BackdropTemplate")
confirm:SetSize(560, 64)
confirm:SetPoint("BOTTOM", UIParent, "BOTTOM", 0, 220)
confirm:SetBackdrop({
  bgFile = "Interface\\Tooltips\\UI-Tooltip-Background",
  edgeFile = "Interface\\Tooltips\\UI-Tooltip-Border",
  edgeSize = 14, insets = { left = 3, right = 3, top = 3, bottom = 3 },
})
confirm:SetBackdropColor(0, 0, 0, 0.85)
confirm:SetFrameStrata("DIALOG")
confirm:Hide()

local confirmLabel = confirm:CreateFontString(nil, "OVERLAY", "GameFontNormal")
confirmLabel:SetPoint("TOPLEFT", 12, -10)

local box = CreateFrame("EditBox", nil, confirm, "InputBoxTemplate")
box:SetPoint("BOTTOMLEFT", 16, 10)
box:SetPoint("BOTTOMRIGHT", -12, 10)
box:SetHeight(22)
box:SetAutoFocus(false)
box:SetMaxLetters(255)
-- For OpenChat.lua: what you were typing in chat waits while this box is up.
ns.ConfirmBox = box
function ns.ConfirmShown() return confirm:IsShown() and true or false end
confirm:HookScript("OnHide", function() if ns.ConfirmHidden then ns.ConfirmHidden() end end)

-- WoW has no rounded rectangles: a tinted one is four quarters of a white disc (Round.tga) for the
-- corners and three bars between them. Returns a function that recolours it.
local ROUND, WHITE = "Interface\\AddOns\\YapOMatic\\Round", "Interface\\Buttons\\WHITE8x8"
local function rounded(f, radius, r, g, b, a, layer, sub)
  local parts = {}
  local function piece(file)
    local t = f:CreateTexture(nil, layer or "BACKGROUND", nil, sub or 0)
    t:SetTexture(file)
    parts[#parts + 1] = t
    return t
  end
  for _, c in ipairs({ { "TOPLEFT", 0, 0.5, 0, 0.5 }, { "TOPRIGHT", 0.5, 1, 0, 0.5 },
                       { "BOTTOMLEFT", 0, 0.5, 0.5, 1 }, { "BOTTOMRIGHT", 0.5, 1, 0.5, 1 } }) do
    local t = piece(ROUND)
    t:SetTexCoord(c[2], c[3], c[4], c[5])
    t:SetSize(radius, radius)
    t:SetPoint(c[1])
  end
  local mid = piece(WHITE)
  mid:SetPoint("TOPLEFT", radius, 0); mid:SetPoint("BOTTOMRIGHT", -radius, 0)
  local left = piece(WHITE)
  left:SetPoint("TOPLEFT", 0, -radius); left:SetPoint("BOTTOMRIGHT", f, "BOTTOMLEFT", radius, radius)
  local right = piece(WHITE)
  right:SetPoint("TOPLEFT", f, "TOPRIGHT", -radius, -radius); right:SetPoint("BOTTOMRIGHT", 0, radius)
  local function colour(r2, g2, b2, a2) for _, t in ipairs(parts) do t:SetVertexColor(r2, g2, b2, a2) end end
  colour(r, g, b, a)
  return colour
end

local function width(fs) return tonumber(fs:GetStringWidth()) or 0 end

-- Noto Sans (Fonts\\, SIL Open Font License, see Fonts\\OFL.txt): the modern box's text, and the app draws its
-- status label in it too, so the two read as one. WoW only finds a file added since it started after a restart,
-- so until then the game's own font stands in.
local FONT = "Interface\\AddOns\\YapOMatic\\Fonts\\NotoSans-Regular.ttf"
local function useFont(fs, size)
  if not fs:SetFont(FONT, size, "") then fs:SetFont(STANDARD_TEXT_FONT, size, "") end
end

-- The modern card's parts, on a frame of their own so one Hide covers them. As tall as the app's status label
-- (36), so the box covers the label exactly where it opens: the goblin, the chat it goes to, the text, and
-- under the text which keys do what.
local CARD_W, CARD_H = 520, 36 -- the app's status label is drawn at this height too (Overlay.cs)
local card = CreateFrame("Frame", nil, confirm)
card:SetAllPoints()
card:Hide()
rounded(card, CARD_H / 2, 0.07, 0.08, 0.09, 0.94)

local logo = card:CreateTexture(nil, "ARTWORK")
logo:SetTexture("Interface\\AddOns\\YapOMatic\\Icon")
logo:SetSize(30, 30)
logo:SetPoint("LEFT", 4, 0)


-- /yom fix's question, where the chat chip would be.
local title = card:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
title:SetPoint("LEFT", logo, "RIGHT", 6, 0)

-- The chat it goes to, as a chip in that chat's colour.
local chip = CreateFrame("Frame", nil, card)
chip:SetHeight(16)
chip:SetPoint("LEFT", logo, "RIGHT", 6, 0)
local chipBack = rounded(chip, 8, 0.2, 0.2, 0.2, 1, "ARTWORK")
local chipText = chip:CreateFontString(nil, "OVERLAY", "GameFontNormalSmall")
chipText:SetPoint("CENTER")

-- The text, light on a field a shade lighter than the card, with a thin edge. Light text stays readable
-- even if a texture doesn't show (a file added since WoW started isn't found until it restarts).
-- After the chip or question (setHead places its left end), to the card's right end.
local field = CreateFrame("Frame", nil, card)
field:SetHeight(24) -- in the middle of the card's height
rounded(field, 6, 0.27, 0.29, 0.32, 1, "BORDER", 0)
local fieldFace = CreateFrame("Frame", nil, field)
fieldFace:SetPoint("TOPLEFT", 1, -1)
fieldFace:SetPoint("BOTTOMRIGHT", -1, 1)
rounded(fieldFace, 5, 0.14, 0.15, 0.17, 1, "BORDER", 1)

-- Where the box goes (db.place): set in game with /yom move, as a point of the screen and offsets from it
-- as fractions of its size. The app reads it from the saved settings (written at /reload or logout) and
-- shows its status label in the same place. Not set: at the top in the middle, where the app's label
-- starts too (48 units down).
local function place()
  confirm:ClearAllPoints()
  local a = db and db.place
  local w, h = tonumber(UIParent:GetWidth()), tonumber(UIParent:GetHeight())
  if a and a.point and w and h then
    confirm:SetPoint(a.point, UIParent, a.point, (a.x or 0) * w, (a.y or 0) * h)
  else
    confirm:SetPoint("TOP", UIParent, "TOP", 0, -48)
  end
end
confirm:SetClampedToScreen(true)

-- The modern box's width: CARD_W, or what /yom move's grip made it (db.boxWidth).
local MIN_W, MAX_W = 300, 1000
local function boxWidth()
  local w = db and tonumber(db.boxWidth)
  return w and math.max(MIN_W, math.min(MAX_W, w)) or CARD_W
end

local function setStyle(style)
  local modern = style ~= "classic"
  place()
  card:SetShown(modern)
  confirmLabel:SetShown(not modern)
  -- InputBoxTemplate's frame art, which the light field replaces.
  for _, region in ipairs({ box.Left, box.Middle, box.Right }) do
    if type(region) == "table" then region:SetShown(not modern) end
  end
  -- The card under the text: its light field must not cover what's typed.
  local level = confirm:GetFrameLevel()
  if type(level) == "number" then card:SetFrameLevel(level + 1); box:SetFrameLevel(level + 4) end
  box:ClearAllPoints()
  if modern then
    confirm:SetBackdrop(nil)
    confirm:SetSize(boxWidth(), CARD_H)
    box:SetPoint("TOPLEFT", field, "TOPLEFT", 0, 0)
    box:SetPoint("BOTTOMRIGHT", field, "BOTTOMRIGHT", 0, 0)
    useFont(box, 12)
    useFont(title, 12)
    useFont(chipText, 10)
    box:SetTextColor(0.94, 0.94, 0.92)
    box:SetTextInsets(6, 6, 0, 0)
  else
    confirm:SetBackdrop({
      bgFile = "Interface\\Tooltips\\UI-Tooltip-Background",
      edgeFile = "Interface\\Tooltips\\UI-Tooltip-Border",
      edgeSize = 14, insets = { left = 3, right = 3, top = 3, bottom = 3 },
    })
    confirm:SetBackdropColor(0, 0, 0, 0.85)
    confirm:SetSize(560, 64)
    box:SetPoint("BOTTOMLEFT", 16, 10)
    box:SetPoint("BOTTOMRIGHT", -12, 10)
    box:SetHeight(22)
    box:SetFontObject(ChatFontNormal)
    box:SetTextColor(1, 1, 1)
    box:SetTextInsets(0, 0, 0, 0)
  end
  return modern
end

-- The modern card: the chat chip (with how many parts follow) or /yom fix's question, and the text field after
-- it. Which keys do what is in the options and the docs, not on the box: the talk key or Enter sends, twice or
-- Esc drops.
local function setHead(titleText, chatType, dest, label, moreText, enterWhat, escWhat)
  title:SetText(titleText or "")
  title:SetShown(label == nil)
  chip:SetShown(label ~= nil)
  if label then
    local whisper = chatType == "WHISPER" or chatType == "BN_WHISPER"
    chipText:SetText((whisper and ("Whisper " .. label) or label) .. (moreText and ("  +" .. moreText) or ""))
    local info = ChatTypeInfo and (ChatTypeInfo[chatType == "CHANNEL" and ("CHANNEL" .. tostring(dest)) or chatType] or ChatTypeInfo[chatType])
    local r, g, b = 1, 1, 1
    if info then r, g, b = info.r or 1, info.g or 1, info.b or 1 end
    chipText:SetTextColor(r, g, b)
    chipBack(r * 0.25, g * 0.25, b * 0.25, 1)
    chip:SetWidth(width(chipText) + 14)
  end
  field:ClearAllPoints()
  field:SetPoint("LEFT", label and chip or title, "RIGHT", 6, 0)
  field:SetPoint("RIGHT", card, "RIGHT", -12, 0)
end

-- The message in the box: { chatType, dest, label, parts = {...}, shown = the part in the box, entry = debug log
-- entry or nil, choices = whom a whisper may be for, until one is picked }.
local pending
local queued = {} -- messages that came while one waited, shown after it in turn
-- For OpenChat.lua: a message waits in the box, so your Enter hands it the keyboard.
function ns.ConfirmWaiting() return pending ~= nil end
local fixing      -- /yom fix has the box: { entry = the dictation's debug log entry or nil }

local moving -- /yom move is placing the box (below)

-- Under the card while a message waits: which keys do what now. The box doesn't take the keyboard, so you keep
-- playing; Enter (or a click) hands it over to change the text. Part of the box: it moves with it.
local hint = confirm:CreateFontString(nil, "OVERLAY", "GameFontDisableSmall")
hint:SetPoint("TOPRIGHT", confirm, "BOTTOMRIGHT", -12, -2)
hint:Hide()
local KEYS_WAITING = "Enter edits  ·  talk key sends  ·  twice drops"

local function updateHint()
  if moving then hint:SetText(KEYS_WAITING); hint:Show(); return end
  if not pending or fixing then hint:Hide(); return end
  local text
  if box:HasFocus() == true then text = "Enter sends  ·  Esc drops"
  elseif pending.choices then text = "Say a number  ·  \"cancel\" drops"
  else text = KEYS_WAITING end
  local more = #pending.parts + #queued
  if more > 0 then text = text .. "  ·  " .. more .. " more after this" end
  hint:SetText(text)
  hint:Show()
end
function ns.HelpLine() return hint:GetText() end -- for the tests
box:HookScript("OnEditFocusGained", function() updateHint() end)
box:HookScript("OnEditFocusLost", function() updateHint() end)

-- Whom a whisper is for, when the name was unsure or several were as close: a numbered list under the box.
-- Say a number (the next dictation is read as one), click a name, or send as it is for the first. Compact,
-- with no title of its own: the box's head asks "who?" and the help line under it says what to do.
local MAX_ROWS = ns.MAX_CHOICES or 5 -- as many names as Parse.lua offers
local ROW_H = 16
local PICK_PAD = 5
local picks = CreateFrame("Frame", nil, confirm, "BackdropTemplate")
picks:SetFrameStrata("DIALOG")
picks:SetClampedToScreen(true)
picks:Hide()
-- The Modern theme's card, as the confirm box's: the same dark rounded face.
local picksCard = CreateFrame("Frame", nil, picks)
picksCard:SetAllPoints()
rounded(picksCard, 8, 0.07, 0.08, 0.09, 0.94)
-- A child frame draws over its parent's own textures and text, so the rows sit on frames above the card.
local picksLevel = tonumber(picks:GetFrameLevel()) or 0
picksCard:SetFrameLevel(picksLevel + 1)
local choose -- set below
local rows = {}
for i = 1, MAX_ROWS do
  local row = CreateFrame("Button", nil, picks)
  row:SetFrameLevel(picksLevel + 2)
  row:SetHeight(ROW_H)
  row:SetPoint("TOPLEFT", PICK_PAD, -PICK_PAD - (i - 1) * ROW_H)
  row:SetPoint("RIGHT", picks, "RIGHT", -PICK_PAD, 0)
  row.number = row:CreateFontString(nil, "OVERLAY", "GameFontNormal")
  row.number:SetPoint("LEFT", 4, 0)
  row.number:SetWidth(12)
  row.label = row:CreateFontString(nil, "OVERLAY", "GameFontHighlight")
  row.label:SetPoint("LEFT", row.number, "RIGHT", 5, 0)
  row.label:SetPoint("RIGHT", row, "RIGHT", -4, 0)
  row.label:SetJustifyH("LEFT")
  row.label:SetWordWrap(false)
  row:SetScript("OnClick", function() if choose then choose(i) end end)
  rows[i] = row
end

-- Each theme's look (db.boxStyle): Modern, the confirm box's card, font and a soft highlight; Classic, a
-- tooltip with the game's fonts and the quest-log highlight.
local function stylePicks(modern)
  picksCard:SetShown(modern)
  if modern then
    picks:SetBackdrop(nil)
  else
    picks:SetBackdrop({
      bgFile = "Interface\\Tooltips\\UI-Tooltip-Background",
      edgeFile = "Interface\\Tooltips\\UI-Tooltip-Border",
      edgeSize = 12, insets = { left = 3, right = 3, top = 3, bottom = 3 },
    })
    picks:SetBackdropColor(0, 0, 0, 0.85)
  end
  for _, row in ipairs(rows) do
    if modern then
      useFont(row.number, 12); useFont(row.label, 12)
      row.number:SetTextColor(0.55, 0.85, 0.45) -- the goblin's green
      row.label:SetTextColor(0.94, 0.94, 0.92)
      row:SetHighlightTexture("Interface\\Buttons\\WHITE8x8", "ADD")
      local hl = row:GetHighlightTexture()
      if hl and hl.SetVertexColor then hl:SetVertexColor(1, 1, 1, 0.08) end
    else
      row.number:SetFontObject(GameFontNormal); row.label:SetFontObject(GameFontHighlight)
      row.number:SetTextColor(1, 0.82, 0)
      row.label:SetTextColor(1, 1, 1)
      row:SetHighlightTexture("Interface\\QuestFrame\\UI-QuestTitleHighlight", "ADD")
      local hl = row:GetHighlightTexture()
      if hl and hl.SetVertexColor then hl:SetVertexColor(1, 1, 1, 1) end
    end
  end
end

-- The list's width while /yom move's grip on it is being dragged, before Save keeps it (db.pickWidth).
local PICK_MIN_W = 100
local picksWidth
local fitWidth -- as wide as the longest name, set as the list opens

-- Where the list goes: where /yom move put it (db.pickPlace, fractions of the screen like db.place), else
-- under the box, or above it when the box sits too low for the list to fit under it. As wide as its
-- longest name, unless its own width was set (db.pickWidth).
local function placePicks()
  picks:ClearAllPoints()
  local own = picksWidth or (db and tonumber(db.pickWidth))
  local a = db and db.pickPlace
  local w, h = tonumber(UIParent:GetWidth()), tonumber(UIParent:GetHeight())
  if a and a.point and w and h then
    picks:SetPoint(a.point, UIParent, a.point, (a.x or 0) * w, (a.y or 0) * h)
    picks:SetWidth(own or fitWidth or PICK_MIN_W)
    return
  end
  local bottom, need = tonumber(confirm:GetBottom()), (tonumber(picks:GetHeight()) or 0) + 20
  local above = bottom and bottom < need
  local y = above and 4 or -16
  local edge, boxEdge = above and "BOTTOM" or "TOP", above and "TOP" or "BOTTOM"
  picks:SetPoint(edge .. "LEFT", confirm, boxEdge .. "LEFT", 0, y)
  picks:SetWidth(own or fitWidth or PICK_MIN_W)
end

local function showPicks(choices)
  picks:SetShown(choices ~= nil)
  if not choices then return end
  stylePicks(db.boxStyle ~= "classic")
  local widest = 0
  for i, row in ipairs(rows) do
    local c = choices[i]
    row:SetShown(c ~= nil)
    if c then
      row.number:SetText(tostring(i)); row.label:SetText(c.name)
      widest = math.max(widest, tonumber(row.label:GetStringWidth()) or 0)
    end
  end
  -- The padding, the number and its gap, the name, and a little room after it.
  fitWidth = math.max(PICK_MIN_W, math.min(MAX_W, math.ceil(2 * PICK_PAD + 4 + 12 + 5 + widest + 12)))
  picks:SetHeight(2 * PICK_PAD + math.min(#choices, MAX_ROWS) * ROW_H)
  placePicks()
end

local function drawHead()
  local more = #pending.parts + #queued
  local label = pending.choices and "who?" or pending.label
  if setStyle(db.boxStyle) then
    -- How many follow is on the help line under it.
    setHead(nil, pending.chatType, pending.dest, label, nil, "send", "drop")
  else
    local after = more > 0 and (" (" .. more .. " more after this)") or ""
    confirmLabel:SetText((pending.choices and "Whisper who?" or ("To " .. label)) .. after)
  end
  updateHint()
end

local function shift(t) if #t > 0 then return table.remove(t, 1) end end

local function showNext()
  if pending and #pending.parts == 0 then pending = nil end
  if not pending then pending = shift(queued) end
  -- Queued in auto mode: its first part goes at once, as it would have without the wait (this runs on the key
  -- press, click or dictation that answered the box before it, so every channel can be sent to).
  while pending and pending.auto do
    local first = table.remove(pending.parts, 1)
    sendChat(first, pending.chatType, pending.dest)
    logSent(pending.entry, first)
    pending.auto = nil
    if #pending.parts == 0 then pending = shift(queued) end
  end
  if not pending then showPicks(nil); hint:Hide(); confirm:Hide(); return end
  pending.shown = table.remove(pending.parts, 1)
  drawHead()
  box:SetText(pending.shown)
  -- Waits without the keyboard, even after you changed the part before: you carry on playing.
  if box:HasFocus() then box:ClearFocus() end
  confirm:Show()
  showPicks(pending.choices)
  updateHint()
  box:HighlightText(0, 0)
end

local endMoveForDictation -- set below, once the move mode exists

-- choices: whom a whisper may be for ({ name, text }), when the name was unsure: the box asks.
-- auto: queued in auto mode, so it's sent by itself when its turn comes.
local function showConfirm(chatType, dest, label, parts, entry, choices, auto)
  if endMoveForDictation then endMoveForDictation() end
  local item = { chatType = chatType, dest = dest, label = label, parts = parts, entry = entry, choices = choices, auto = auto }
  if pending then
    -- One is waiting: this one follows it.
    queued[#queued + 1] = item
    drawHead()
    return
  end
  fixing = nil
  pending = item
  showNext()
end

-- What the last dictation really was: the right answer for the app's recording (with the debug
-- log on), and a lesson for the corrections.
local function noteFix(text, entry)
  last.fix = text
  if entry then entry.fix = text end
  say((entry and "Noted for the app: \"" or "Noted: \"") .. text .. "\"")
  learn(last.heard, text)
end

local function showFix(entry)
  if pending then say("Send or discard the message in the box first."); return end
  fixing = { entry = entry }
  if setStyle(db.boxStyle) then
    setHead("What did you say?", nil, nil, nil, nil, "save", "cancel")
  else
    confirmLabel:SetText("What did you actually say? Enter saves it (nothing is sent), Esc cancels")
  end
  box:SetText(last.fix or last.heard)
  confirm:Show()
  box:SetFocus()
end

-- The text in the box goes to chat; the next part or message shows, if any.
local function sendShown()
  local text = box:GetText()
  if pending and text ~= "" then
    sendChat(text, pending.chatType, pending.dest)
    logSent(pending.entry, text)
    if text ~= pending.shown then learn(pending.shown, text) end
  end
  box:ClearFocus()
  showNext()
end

-- The message in the box is thrown away, all its parts; the next message shows, if any.
local function dropShown()
  if pending and pending.entry and not pending.entry.sent then pending.entry.result = "discarded" end
  pending = nil
  box:ClearFocus()
  showNext()
end

-- Choice i of whom a whisper is for: it goes to them. Text you changed in the box stays as you wrote it.
function choose(i)
  local c = pending and pending.choices and pending.choices[i]
  if not c then return false end
  local chatType, dest, label = resolve("WHISPER:" .. c.name)
  if not chatType then say(dest); return false end
  if box:GetText() == pending.shown then
    pending.parts = ns.Split(c.text, 255)
    pending.shown = table.remove(pending.parts, 1)
    box:SetText(pending.shown)
  end
  pending.chatType, pending.dest, pending.label, pending.choices = chatType, dest, label, nil
  if pending.entry then pending.entry.picked = i .. ": " .. c.name; pending.entry.target = "WHISPER:" .. c.name end
  sendShown()
  return true
end

box:SetScript("OnEnterPressed", function(self)
  local text = self:GetText()
  if fixing then
    if text ~= "" then noteFix(text, fixing.entry) end
    fixing = nil
    self:ClearFocus()
    confirm:Hide()
    return
  end
  -- Still asking whom a whisper is for: sending as it is picks the first.
  if pending and pending.choices then choose(1); return end
  sendShown()
end)
box:SetScript("OnEscapePressed", function(self)
  if fixing then
    fixing = nil
    self:ClearFocus()
    confirm:Hide()
    return
  end
  dropShown()
end)

---------------------------------------------------------------------------------------------
-- /yom move: drag the box where it should open; the app's status label goes there too, once the saved
-- settings are written (a /reload, offered on Save). Its help line moves with it. The list of names for an
-- unsure whisper shows too, with sample names: it follows the box until it's dragged somewhere of its own.

local doneButton = CreateFrame("Button", nil, confirm, "UIPanelButtonTemplate")
doneButton:SetSize(80, 22)
doneButton:SetText("Save")
-- Above the box: under it are the help line and the list.
doneButton:SetPoint("BOTTOMRIGHT", confirm, "TOPRIGHT", 0, 4)
doneButton:Hide()
local cancelButton = CreateFrame("Button", nil, confirm, "UIPanelButtonTemplate")
cancelButton:SetSize(80, 22)
cancelButton:SetText("Cancel")
cancelButton:SetPoint("RIGHT", doneButton, "LEFT", -6, 0)
cancelButton:Hide()

confirm:SetMovable(true)
confirm:SetResizable(true)
if confirm.SetResizeBounds then confirm:SetResizeBounds(MIN_W, CARD_H, MAX_W, CARD_H)
elseif confirm.SetMinResize then confirm:SetMinResize(MIN_W, CARD_H); confirm:SetMaxResize(MAX_W, CARD_H) end
confirm:RegisterForDrag("LeftButton")

-- While placing (modern look): WoW's own resize grabber, as on chat windows, at the bottom-right corner. The
-- height is fixed (the resize bounds), so it sets the width.
local grip = CreateFrame("Button", nil, confirm)
grip:SetSize(16, 16)
grip:SetPoint("BOTTOMRIGHT", confirm, "BOTTOMRIGHT", 4, -4)
local level = tonumber(confirm:GetFrameLevel())
if level then grip:SetFrameLevel(level + 6) end -- over the card and the text
grip:SetNormalTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Up")
grip:SetHighlightTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Highlight")
grip:SetPushedTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Down")
grip:Hide()
grip:SetScript("OnMouseDown", function() confirm:StartSizing("BOTTOMRIGHT") end)
grip:SetScript("OnMouseUp", function()
  confirm:StopMovingOrSizing()
  confirm:SetUserPlaced(false)
end)
grip:SetScript("OnEnter", function(self)
  if GameTooltip then GameTooltip:SetOwner(self, "ANCHOR_TOP"); GameTooltip:SetText("Drag to change the width"); GameTooltip:Show() end
end)
grip:SetScript("OnLeave", function() if GameTooltip then GameTooltip:Hide() end end)
confirm:SetScript("OnDragStart", function(self) if moving then self:StartMoving() end end)
confirm:SetScript("OnDragStop", function(self)
  self:StopMovingOrSizing()
  self:SetUserPlaced(false) -- the place is ours to keep (db.place), not WoW's layout file's
end)

-- The list, dragged on its own while placing; its rows let the drag through meanwhile.
local picksMoved
picks:SetMovable(true)
picks:RegisterForDrag("LeftButton")
picks:SetScript("OnDragStart", function(self) if moving then self:StartMoving() end end)
picks:SetScript("OnDragStop", function(self)
  self:StopMovingOrSizing()
  self:SetUserPlaced(false)
  picksMoved = true
end)
-- Its own width: the same grabber at its bottom-right corner, shown while placing in either theme. Until
-- the list is dragged somewhere of its own it stays on the box's left edge, only wider or narrower.
picks:SetResizable(true)
if picks.SetResizeBounds then picks:SetResizeBounds(PICK_MIN_W, 40, MAX_W, 400)
elseif picks.SetMinResize then picks:SetMinResize(PICK_MIN_W, 40); picks:SetMaxResize(MAX_W, 400) end
local picksGrip = CreateFrame("Button", nil, picks)
picksGrip:SetSize(16, 16)
picksGrip:SetPoint("BOTTOMRIGHT", picks, "BOTTOMRIGHT", 0, 0)
picksGrip:SetFrameLevel(picksLevel + 6)
picksGrip:SetNormalTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Up")
picksGrip:SetHighlightTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Highlight")
picksGrip:SetPushedTexture("Interface\\ChatFrame\\UI-ChatIM-SizeGrabber-Down")
picksGrip:Hide()
picksGrip:SetScript("OnMouseDown", function() picks:StartSizing("RIGHT") end)
picksGrip:SetScript("OnMouseUp", function()
  picks:StopMovingOrSizing()
  picks:SetUserPlaced(false)
  local width = tonumber(picks:GetWidth())
  if width then picksWidth = math.floor(width + 0.5) end
  if not picksMoved then placePicks() end -- back on the box's edge, at the new width
end)
picksGrip:SetScript("OnEnter", function(self)
  if GameTooltip then GameTooltip:SetOwner(self, "ANCHOR_TOP"); GameTooltip:SetText("Drag to change the width"); GameTooltip:Show() end
end)
picksGrip:SetScript("OnLeave", function() if GameTooltip then GameTooltip:Hide() end end)
-- As many as the list ever shows, so it's placed at its tallest. Made up names.
local SAMPLE_CHOICES = { { name = "Rodney Mctony" }, { name = "Rodney Mctonee" }, { name = "Rodnee Mctoney" },
  { name = "Rodrick Mctony" }, { name = "Ronny Mctonee" } }
local function rowsTakeMouse(on)
  picks:EnableMouse(not on)
  for _, row in ipairs(rows) do row:EnableMouse(on) end
end

if StaticPopupDialogs then
  StaticPopupDialogs.YAPOMATIC_RELOAD_PLACE = {
    text = "Yap-o-Matic: Reload to apply the new position.",
    button1 = "Reload now", button2 = "Later",
    OnAccept = function() ReloadUI() end,
    timeout = 0, whileDead = true, hideOnEscape = true, preferredIndex = 3,
  }
  -- The app reads the mode from the saved settings (its label and the talk key answering the box), and WoW
  -- writes them only at a reload or logout.
  StaticPopupDialogs.YAPOMATIC_RELOAD_MODE = {
    text = "Yap-o-Matic: Reload to apply.",
    button1 = "Reload now", button2 = "Later",
    OnAccept = function() ReloadUI() end,
    timeout = 0, whileDead = true, hideOnEscape = true, preferredIndex = 3,
  }
end

-- After the mode changed: offer the reload that lets the app see it.
function ns.ModeChanged()
  if StaticPopup_Show then StaticPopup_Show("YAPOMATIC_RELOAD_MODE") end
end

-- The app reads the mode only from the saved settings, which WoW writes at a reload or logout, so it knows
-- the mode this session loaded with (set at ADDON_LOADED). Changed since without a reload, the app's talk key
-- gets it wrong (in auto mode it answers a box that isn't there, so it takes two presses): each dictation then
-- says so in chat, at most once a minute (no popup: the change itself already offered one).
local loadedConfirm
local remindedAt
local function noteLoadedMode() loadedConfirm = db and db.mode == "confirm" end
local function remindReload()
  local confirmNow = db and db.mode == "confirm"
  if loadedConfirm == nil or confirmNow == loadedConfirm then return end
  local now = GetTime()
  if remindedAt and now - remindedAt < 60 then return end
  remindedAt = now
  say("/reload to apply " .. (confirmNow and "confirm" or "auto") .. " mode.")
end

local function endMove(save)
  if not moving then return end
  moving = nil
  confirm:EnableMouse(false)
  box:EnableMouse(true)
  doneButton:Hide(); cancelButton:Hide(); grip:Hide(); picksGrip:Hide()
  rowsTakeMouse(true)
  local w, h = tonumber(UIParent:GetWidth()), tonumber(UIParent:GetHeight())
  if save then
    local width = tonumber(confirm:GetWidth())
    if width and db.boxStyle ~= "classic" then db.boxWidth = math.floor(width + 0.5) end
    local left, top = tonumber(confirm:GetLeft()), tonumber(confirm:GetTop())
    if w and h and left and top then
      db.place = { point = "TOPLEFT", x = left / w, y = (top - h) / h }
      if StaticPopup_Show then StaticPopup_Show("YAPOMATIC_RELOAD_PLACE") end
    end
    -- The list's own place, once dragged; the app doesn't use it, so no reload for that.
    local pl, pt = tonumber(picks:GetLeft()), tonumber(picks:GetTop())
    if picksMoved and w and h and pl and pt then db.pickPlace = { point = "TOPLEFT", x = pl / w, y = (pt - h) / h } end
    if picksWidth then db.pickWidth = picksWidth end
  end
  picksMoved, picksWidth = nil, nil
  box:SetText("")
  showPicks(nil)
  hint:Hide()
  confirm:Hide()
end

local function startMove()
  if pending or fixing then say("Send or discard the message in the box first."); return end
  moving = true
  if setStyle(db.boxStyle) then
    setHead(nil, "SAY", nil, CHAT_MSG_SAY or "Say", nil, "send", "drop")
  else
    confirmLabel:SetText("Move HUD: drag the boxes where they should open, then click Save")
  end
  box:SetText("Drag the HUD where it should open (the corner sets the width), then click Save")
  box:ClearFocus()
  box:EnableMouse(false) -- so a drag that starts on the text moves the box
  confirm:EnableMouse(true)
  doneButton:Show(); cancelButton:Show()
  grip:SetShown(db.boxStyle ~= "classic")
  confirm:Show()
  updateHint()
  picksMoved, picksWidth = nil, nil
  showPicks(SAMPLE_CHOICES)
  rowsTakeMouse(false)
  picksGrip:Show()
end

doneButton:SetScript("OnClick", function() endMove(true) end)
endMoveForDictation = function() endMove(false) end
cancelButton:SetScript("OnClick", function() endMove(false) end)
ns.MoveBox = startMove

-- The app's send and drop keys (the talk key once, or twice; OpenChat.lua catches them wherever the keyboard
-- is): what Enter and Esc in the box do. A key press, so every channel can be sent to. When the box closes, the
-- keyboard goes back to the text box that had it, so you carry on typing there. No box: nothing happens.
function ns.ConfirmKey(send)
  if moving or not confirm:IsShown() then return false end
  -- Asking whom a whisper is for: a talk-key press mustn't send it to the first name out of habit. The app
  -- counts the press as answering the box, so the next one starts listening for the number.
  if send and pending and pending.choices then
    say("Press your talk key again and say a number from the list, or \"cancel\".")
    return true
  end
  local had = GetCurrentKeyBoardFocus and GetCurrentKeyBoardFocus()
  local run = box:GetScript(send and "OnEnterPressed" or "OnEscapePressed")
  if run then run(box) end
  if had and had ~= box and not confirm:IsShown() and had.SetFocus and (not had.IsVisible or had:IsVisible()) then
    had:SetFocus()
  end
  return true
end

---------------------------------------------------------------------------------------------

local function process(text)
  last = { heard = text }
  local e = logEntry(text)
  local function stop(msg) -- said in chat, nothing sent
    if e then e.result = msg end
    say(msg)
  end
  local r = ns.Parse(text, db)
  if db.debug then
    say("heard \"" .. text .. "\" -> " .. r.kind .. (r.target and (" " .. r.target) or "") ..
(r.text and (": " .. r.text) or ""))
    if r.fuzzy then say("fuzzy: " .. r.fuzzy) end
  end
  -- The box is asking whom a whisper is for: this dictation is most likely the answer.
  if pending and pending.choices then
    local n = ns.PickNumber(text)
    if n == "drop" then
      if e then e.result = "dropped the whisper that asked who it's for" end
      dropShown()
      return
    elseif n then
      if not pending.choices[n] then stop("There's no " .. n .. " in the list."); return end
      if e then e.result = "picked " .. n .. " for the whisper in the box" end
      choose(n)
      return
    end
    -- A few words and no channel word: a number misheard, which mustn't go to chat ("Too.").
    if not r.target and r.kind ~= "empty" and #ns.Words(text) <= 3 then
      stop("Didn't catch a number: say one from the list, or \"cancel\".")
      return
    end
  end

  if r.kind == "empty" then if e then e.result = "empty" end return end
  if r.kind == "cancel" then stop("Dictation discarded."); return end
  if r.kind == "error" then stop(r.message); return end

  if db.fixNames and ns.KnownNames then
    local names, from = ns.KnownNames()
    if e then e.known = logKnown(from) end
    if r.whisperWords then
      local heard = r.target:match("^WHISPER:(.+)$")
      local name, rest, ties, unsure, choices = ns.PickWhisper(r.whisperWords, names, db.nicknames)
      if e then
        e.whisperWord = r.whisperWords[1]
        e.candidates = ns.WhisperCandidates(r.whisperWords, names, from)
        if ties then e.ties = table.concat(ties, " / ") end
        if whisperTest then
          e.meant = e.targetName
          e.names, e.namesFrom = {}, {}
          for i, n in ipairs(names) do e.names[i], e.namesFrom[i] = n, from[n] end
        end
      end
      -- Several names as close, or not sure who it's for: the box asks, with the closest few to pick from.
      if ties or (unsure and db.askUnsureNames and choices) then
        local offered = {}
        for _, c in ipairs(choices or {}) do
          if c.rest ~= "" then
            local t = ns.FixNames(ns.Cleanup(c.rest, db), names)
            offered[#offered + 1] = { name = c.name, text = ns.ApplyCase(t, db) }
          end
        end
        if #(choices or {}) == 0 then
          -- Only known players are offered: a name nobody has seen would just get "no player named" back.
          stop("Nobody you know sounds like \"" .. (name or heard) .. "\". Not sent.")
          return
        end
        if #offered == 0 then stop("Nothing to send after the name."); return end
        local chatType, dest, label = resolve("WHISPER:" .. offered[1].name)
        if not chatType then stop(dest); return end
        if e then
          e.unsure = unsure or nil
          e.target, e.shown = "WHISPER:" .. offered[1].name, offered[1].text
          e.channel = r.fuzzy and ("misheard: " .. r.fuzzy) or "said"
          e.result = "asked who it's for"
          local listed = {}
          for i, c in ipairs(offered) do listed[i] = c.name end
          e.offered = table.concat(listed, " / ")
        end
        if db.debug then say("whisper " .. heard .. ": asking who it's for") end
        showConfirm(chatType, dest, label, ns.Split(offered[1].text, 255), e, offered)
        return
      end
      if rest == "" then stop("Nothing to send after the name."); return end
      if name ~= heard and db.debug then say("whisper " .. heard .. " -> " .. name .. (unsure and " (unsure)" or "")) end
      if e and name ~= heard then e.name = heard .. " -> " .. name end
      if e and unsure then e.unsure = true end
      r.target, r.text = "WHISPER:" .. name, ns.Cleanup(rest, db)
      r.restWords = #ns.Words(rest)
    end
    local changes
    r.text, changes = ns.FixNames(r.text, names)
    if db.debug and #changes > 0 then say("names: " .. table.concat(changes, ", ")) end
    if e and #changes > 0 then e.fixes = table.concat(changes, ", ") end
  end
  r.text = ns.ApplyCase(r.text, db)

  -- "none" never gets here without a target: Parse already said a channel word is needed.
  local target = r.target or (db.default ~= "last" and db.default ~= "none" and db.default) or db.last or "SAY"
  local chatType, dest, label, remember = resolve(target)
  if not chatType then stop(dest); return end
  db.last = remember
  if e then
    e.target, e.shown = remember, r.text
    -- How the channel was decided: said, misheard and matched, or no channel word (fallback).
    e.channel = r.fuzzy and ("misheard: " .. r.fuzzy) or (r.target and "said" or ("fallback: " .. db.default))
    logSplit(e, r)
  end

  local parts = ns.Split(r.text, 255)
  if db.mode == "confirm" and not r.force then
    if e then e.result = "waiting in the confirm box" end
    showConfirm(chatType, dest, label, parts, e)
    return
  end
  -- A message waiting already: this one queues behind it, so they keep their order, and is sent by itself
  -- once its turn comes (showNext).
  if pending then
    if e then e.result = "queued behind the message in the box" end
    showConfirm(chatType, dest, label, parts, e, nil, true)
    return
  end

  -- One message per dictation, on every channel: the app's Enter is injected, so the further
  -- parts wait in the confirm box for an Enter the player presses.
  local first = table.remove(parts, 1)
  sendChat(first, chatType, dest)
  logSent(e, first)
  if #parts > 0 then showConfirm(chatType, dest, label, parts, e) end
end

-- WoW normally closes the chat box after Enter, but on some setups (seen with a controller) it
-- stays open, so the next button presses go into chat. Close it if it's still open and empty.
-- shortcut: cause not confirmed, so this looks every way it can: the chat box WoW calls active
-- (under either name the client may have for that), else whatever chat box holds the keyboard.
local function openChatBox()
  local eb = (ChatEdit_GetActiveWindow and ChatEdit_GetActiveWindow())
    or (ChatFrameUtil and ChatFrameUtil.GetActiveWindow and ChatFrameUtil.GetActiveWindow())
  if eb then return eb end
  local f = GetCurrentKeyBoardFocus and GetCurrentKeyBoardFocus()
  -- Chat boxes carry their channel as an attribute; the confirm box is ours and stays.
  if f and f ~= box and f.GetAttribute and f:GetAttribute("chatType") then return f end
end
ns.OpenChatBox = openChatBox

-- e: this dictation's debug log entry, if the debug log is on; what happened is noted there.
local function closeChat(e)
  local eb = openChatBox()
  if not eb then return end
  if eb:GetText() ~= "" then
    if e then e.chatBox = "left open: there's text in it" end
    return
  end
  if ChatEdit_OnEscapePressed then ChatEdit_OnEscapePressed(eb)
  elseif ChatFrameUtil and ChatFrameUtil.DeactivateChat then ChatFrameUtil.DeactivateChat(eb)
  elseif ChatEdit_DeactivateChat then ChatEdit_DeactivateChat(eb) end
  -- Whatever that did or didn't do, the keyboard must not stay in the box.
  if eb.HasFocus and eb:HasFocus() and eb.ClearFocus then eb:ClearFocus() end
  if e then e.chatBox = "still open after the dictation; closed it" end
end

-- Debug log: where the keyboard is half a second after a dictation, which is how the controller
-- problem was pinned down. One line.
local function frameName(f)
  if not f then return "nothing" end
  local name = (f.GetDebugName and f:GetDebugName()) or (f.GetName and f:GetName())
  return type(name) == "string" and name ~= "" and name or "an unnamed frame"
end

local function describeFocus()
  local cvar = function(name)
    local v = GetCVar and GetCVar(name)
    return v == nil and "?" or tostring(v)
  end
  local loaded = (C_AddOns and C_AddOns.IsAddOnLoaded) or IsAddOnLoaded
  local pads = {}
  for _, addon in ipairs({ "ConsolePort", "ConsolePort_Keyboard", "ConsolePortKeyboard", "DynamicCam", "Immersion" }) do
    if loaded and loaded(addon) then pads[#pads + 1] = addon end
  end
  local active = (ChatEdit_GetActiveWindow and ChatEdit_GetActiveWindow())
    or (ChatFrameUtil and ChatFrameUtil.GetActiveWindow and ChatFrameUtil.GetActiveWindow())
  return "keyboard is in " .. frameName(GetCurrentKeyBoardFocus and GetCurrentKeyBoardFocus()) ..
    "; active chat box: " .. (active and frameName(active) or "none") ..
    "; chat style " .. cvar("chatStyle") .. "; gamepad " .. cvar("GamePadEnable") ..
    "; controller addons: " .. (#pads > 0 and table.concat(pads, ", ") or "none found")
end
ns.DescribeFocus = describeFocus

-- A "/yap+" left over from an interrupted dictation shouldn't join the next one.
local function takeBuffer(msg)
  if GetTime() - bufferTime > 5 then wipe(buffer) end
  buffer[#buffer + 1] = msg
  bufferTime = GetTime()
end

SLASH_YAPOMATIC1 = "/yap"
SlashCmdList.YAPOMATIC = function(msg)
  -- Typed on its own by a player (nothing dictated, no "/yap+" waiting): the settings, like /yom.
  if msg:match("^%s*$") and (#buffer == 0 or GetTime() - bufferTime > 5) then
    return SlashCmdList.YAPOMATICCONFIG("")
  end
  takeBuffer(msg)
  if db then db.heardFromApp = true end
  local text = table.concat(buffer, " ")
  wipe(buffer)
  local before = lastLogEntry()
  local ok, err = pcall(process, text)
  if not ok then say("|cffff5555error: " .. tostring(err) .. "|r") end
  remindReload()
  local e = lastLogEntry()
  if e == before then e = nil end -- the debug log is off, or this dictation made no entry
  -- On the next frame, and once more in case it's reopened or only then shows as open.
  C_Timer.After(0, function() closeChat(e) end)
  C_Timer.After(0.2, function() closeChat(e) end)
  if e then
    C_Timer.After(0.5, function()
      local ok, line = pcall(describeFocus)
      e.focus = ok and line or ("couldn't look at the keyboard focus: " .. tostring(line))
    end)
  end
  -- What you were typing when the dictation came in goes back into chat (OpenChat.lua).
  if ns.YapDone then ns.YapDone() end
end

SLASH_YAPOMATICAPPEND1 = "/yap+"
SlashCmdList.YAPOMATICAPPEND = function(msg)
  takeBuffer(msg)
  if ns.YapPart then ns.YapPart() end
end

---------------------------------------------------------------------------------------------
-- /yom: settings. The settings page is Options.lua, the list window (/yom lists) Lists.lua.

local HELP = {
  "/yom - open the settings panel (Options > AddOns > Yap-o-Matic). /yapomatic is the same command, and so is /yap on its own.",
  "/yom show - print settings",
  "/yom lists - edit the lists: channel words, corrections, slang, names ...",
  "/yom mode auto | confirm",
  "/yom default none | last | <target>   channel fallback; none = start with a channel word",
  "/yom word <TARGET> <spoken words>   e.g. /yom word GUILD gee",
  "/yom unword <spoken words>",
  "/yom period on | off   (strip final period)",
  "/yom debug on | off   (show in chat what each dictation was understood as)",
  "/yom debug log on | off   (save what each dictation became, for the app's debug recordings)",
  "/yom debug test on | off   (until /reload: log each whisper as meant for your target, to test name matching)",
  "/yom names - list the player names dictation can match",
  "/yom openkey [auto | off]   (the key the app presses to open chat: Ctrl+Alt+Shift+F7)",
  "/yom fix [text]   (say what you actually said in the last dictation; the misheard words can be learned)",
  "/yom learn   (save the corrections just offered); /yom learn ask | twice | auto   (how they're saved)",
  "/yom unlearn   (take back the last learned correction)",
  "/yom move   (drag the confirm box where it should open, the app's status label goes there too, and the list of names for unsure whispers); /yom move reset",
  "/yom reset - restore all defaults",
}

local function sortedKeys(t)
  local keys = {}
  for k in pairs(t) do keys[#keys + 1] = k end
  table.sort(keys)
  return keys
end

local function show()
  say("mode " .. db.mode .. ", channel fallback " .. db.default .. ", strip period " .. (db.stripPeriod and "on" or "off"))
  local parts = {}
  for _, k in ipairs(sortedKeys(db.channelWords)) do parts[#parts + 1] = k .. "=" .. db.channelWords[k] end
  say("channel words: " .. table.concat(parts, ", "))
  for _, line in ipairs(HELP) do say(line) end
end

SLASH_YAPOMATICCONFIG1 = "/yom"
SLASH_YAPOMATICCONFIG2 = "/yapomatic"
SlashCmdList.YAPOMATICCONFIG = function(msg)
  local cmd, rest = msg:match("^%s*(%S*)%s*(.-)%s*$")
  cmd = cmd:lower()
  if cmd == "" and ns.OpenOptions then
    ns.OpenOptions()
  elseif cmd == "" or cmd == "show" or cmd == "config" then
    show()
  elseif cmd == "mode" and (rest == "auto" or rest == "confirm") then
    local was = db.mode
    db.mode = rest; say("mode " .. rest)
    if was ~= rest then ns.ModeChanged() end
  elseif cmd == "default" and rest ~= "" then
    local v = rest:lower()
    db.default = (v == "last" or v == "none") and v or ns.NormTarget(rest)
    say("channel fallback " .. db.default)
  elseif cmd == "word" and rest:match("^%S+%s+%S") then
    local target, spoken = rest:match("^(%S+)%s+(.+)$")
    target = ns.NormTarget(target)
    db.channelWords[spoken:lower()] = target; say("\"" .. spoken:lower() .. "\" -> " .. target)
  elseif cmd == "unword" and rest ~= "" then
    db.channelWords[rest:lower()] = nil; say("removed \"" .. rest:lower() .. "\"")
  elseif cmd == "period" and (rest == "on" or rest == "off") then
    db.stripPeriod = rest == "on"; say("strip period " .. rest)
  elseif cmd == "debug" and (rest == "on" or rest == "off") then
    db.debug = rest == "on"; say("debug " .. rest)
  elseif cmd == "debug" and (rest == "log on" or rest == "log off") then
    db.debugLog = rest == "log on"
    say(rest:gsub("^log", "debug log") .. (db.debugLog and " - saved at /reload or logout; /yom fix corrects the last dictation" or ""))
  elseif cmd == "debug" and (rest == "test on" or rest == "test off") then
    whisperTest = rest == "test on"
    if whisperTest then
      db.debugLog = true
      say("whisper test on until /reload: each whisper is logged as meant for your target. Target a player, " ..
        "dictate a whisper to them and drop it (confirm mode: /yom mode confirm). /reload at the end saves the log.")
    else
      say("whisper test off")
    end
  elseif cmd == "fix" then
    -- The debug log's entry gets the fix too when it's this dictation's. After a /reload the log
    -- still has the last dictation, which nothing in memory does.
    local e = db.debugLog and lastLogEntry() or nil
    if e and not last then last = { heard = e.heard, fix = e.fix } end
    if e and e.heard ~= last.heard then e = nil end
    if not last then say("Nothing to fix yet.")
    elseif pending then say("Send or discard the message in the box first.")
    elseif rest ~= "" then noteFix(rest, e)
    else showFix(e) end
  elseif cmd == "learn" and (rest == "ask" or rest == "twice" or rest == "auto") then
    db.learn = rest; say("learn " .. rest)
  elseif cmd == "learn" then
    if #offered == 0 then say("Nothing to learn. Corrections come from /yom fix or an edit in the confirm box (learn " .. db.learn .. ").") end
    for _, item in ipairs(offered) do keep(item) end
    offered = {}
  elseif cmd == "unlearn" then
    local i, x, list = nil, nil, nil
    if lastLearned then i, x, list = listed(lastLearned) end
    if not lastLearned or x ~= lastLearned then say("Nothing to take back.")
    else table.remove(list, i); say("Forgot: " .. describe(lastLearned)); lastLearned = nil end
  elseif cmd == "openkey" and ns.OpenKeyCommand then
    ns.OpenKeyCommand(rest)
  elseif cmd == "lists" and ns.OpenLists then
    ns.OpenLists()
  elseif cmd == "names" then
    local list, from = ns.KnownNames()
    say(#list .. " known names" .. (#list > 40 and " (first 40)" or "") .. ":")
    for i = 1, math.min(#list, 40) do say("  " .. list[i] .. "  (" .. from[list[i]] .. ")") end
    for k, v in pairs(from) do if k:sub(1, 1) == "!" then say("|cffff5555" .. k:sub(2) .. " failed: " .. v .. "|r") end end
    -- A name already known from a likelier source (an inviter now in the group) is listed under that one.
    say("Interaction events since login or /reload:")
    for _, e in ipairs(ns.InteractionEvents or {}) do
      say("  " .. e.event .. ": " .. (not e.registered and "|cffff5555not on this client|r"
        or e.count .. " seen" .. (e.last and (", last " .. e.last) or "")))
    end
  elseif cmd == "move" and rest == "reset" then
    db.place, db.boxWidth, db.pickPlace, db.pickWidth = nil, nil, nil, nil
    say("The box opens at the top in the middle again, at its usual width, with the list of names under it. /reload to move the app's status label back too.")
  elseif cmd == "move" then
    startMove()
  elseif cmd == "reset" then
    ns.ResetDB(); say("settings reset to defaults")
  else
    for _, line in ipairs(HELP) do say(line) end
  end
end

---------------------------------------------------------------------------------------------

local events = CreateFrame("Frame")
events:RegisterEvent("ADDON_LOADED")
events:RegisterEvent("CHAT_MSG_WHISPER")
events:RegisterEvent("CHAT_MSG_BN_WHISPER")
events:RegisterEvent("PLAYER_ENTERING_WORLD")
events:RegisterEvent("UI_SCALE_CHANGED")
events:RegisterEvent("DISPLAY_SIZE_CHANGED")
-- YapOMaticReply (SavedVariablesPerCharacter): { name, bn } of the last whisperer, so "Reply" still
-- works after a /reload. Only a reload restores it: after a login the Battle.net id may be someone else.
local function heard(name, bn)
  lastWhisperFrom, lastWhisperBN = name, bn
  YapOMaticReply = { name = name, bn = bn }
end
-- How many of WoW's UI units tall the screen is (db.uiHeight): the app sizes its status label by it, so the
-- label is exactly the confirm box's height in pixels whatever the client, UI Scale or window size.
local function noteUiHeight()
  local h = tonumber(UIParent:GetHeight())
  if db and h and h > 0 then db.uiHeight = math.floor(h * 100 + 0.5) / 100 end
  if db then db.fontPath = nil end -- noted by a build that drew in the game's font instead
end

events:SetScript("OnEvent", function(_, event, arg1, arg2, ...)
  if event == "UI_SCALE_CHANGED" or event == "DISPLAY_SIZE_CHANGED" then
    noteUiHeight()
  elseif event == "ADDON_LOADED" and arg1 == addonName then
    initDB()
    noteLoadedMode()
    noteUiHeight()
  elseif event == "CHAT_MSG_WHISPER" then
    heard(arg2, nil)
  elseif event == "CHAT_MSG_BN_WHISPER" then
    local bnID = select(11, ...) -- the 13th event argument: the sender's Battle.net account id
    if bnID then heard(arg2, bnID) end
  elseif event == "PLAYER_ENTERING_WORLD" then
    noteUiHeight() -- the scale is settled by now
    local isInitialLogin, isReloadingUi = arg1, arg2
    if isInitialLogin then
      YapOMaticReply = nil
    elseif isReloadingUi and not lastWhisperFrom and type(YapOMaticReply) == "table" then
      lastWhisperFrom, lastWhisperBN = YapOMaticReply.name, YapOMaticReply.bn
    end
  end
end)
