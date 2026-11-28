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

local function logEntry(text)
  if not db.debugLog then return nil end
  YapOMaticDebug = YapOMaticDebug or {}
  YapOMaticDebug.log = YapOMaticDebug.log or {}
  local log = YapOMaticDebug.log
  local e = { at = time and time() or 0, heard = text, mode = db.mode }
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
-- Confirm box: shows the text, Enter sends (a hardware event, so any channel works).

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

local pending -- { chatType, dest, label, parts = {...}, shown = the part in the box, entry = debug log entry or nil }
local fixing  -- /yom fix has the box: { entry = the dictation's debug log entry or nil }

local function showNext()
  if #pending.parts == 0 then pending = nil; confirm:Hide(); return end
  local part = table.remove(pending.parts, 1)
  local more = #pending.parts > 0 and (" (" .. #pending.parts .. " more after this)") or ""
  confirmLabel:SetText("To " .. pending.label .. more .. " - Enter sends, Esc discards")
  pending.shown = part
  box:SetText(part)
  confirm:Show()
  box:SetFocus()
  box:HighlightText(0, 0)
end

local function showConfirm(chatType, dest, label, parts, entry)
  fixing = nil
  pending = { chatType = chatType, dest = dest, label = label, parts = parts, entry = entry }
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
  fixing = { entry = entry }
  confirmLabel:SetText("What did you actually say? Enter saves it (nothing is sent), Esc cancels")
  box:SetText(last.fix or last.heard)
  confirm:Show()
  box:SetFocus()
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
  if pending and text ~= "" then
    sendChat(text, pending.chatType, pending.dest)
    logSent(pending.entry, text)
    if text ~= pending.shown then learn(pending.shown, text) end
  end
  self:ClearFocus()
  if pending then showNext() else confirm:Hide() end
end)
box:SetScript("OnEscapePressed", function(self)
  if pending and pending.entry and not pending.entry.sent then pending.entry.result = "discarded" end
  pending, fixing = nil, nil
  self:ClearFocus()
  confirm:Hide()
end)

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
  if r.kind == "empty" then if e then e.result = "empty" end return end
  if r.kind == "cancel" then stop("Dictation discarded."); return end
  if r.kind == "error" then stop(r.message); return end

  if db.fixNames and ns.KnownNames then
    local names, from = ns.KnownNames()
    if e then e.known = logKnown(from) end
    if r.whisperWords then
      local heard = r.target:match("^WHISPER:(.+)$")
      local name, rest, ties = ns.PickWhisper(r.whisperWords, names, db.nicknames)
      if e then
        e.whisperWord = r.whisperWords[1]
        e.candidates = ns.WhisperCandidates(r.whisperWords, names, from)
        if ties then e.ties = table.concat(ties, " / ") end
      end
      if ties then
        stop("\"" .. heard .. "\" could be " .. table.concat(ties, " or ", 1, math.min(#ties, 3)) .. ". Not sent.")
        return
      end
      if rest == "" then stop("Nothing to send after the name."); return end
      if name ~= heard and db.debug then say("whisper " .. heard .. " -> " .. name) end
      if e and name ~= heard then e.name = heard .. " -> " .. name end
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
  local text = table.concat(buffer, " ")
  wipe(buffer)
  local before = lastLogEntry()
  local ok, err = pcall(process, text)
  if not ok then say("|cffff5555error: " .. tostring(err) .. "|r") end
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
  "/yom names - list the player names dictation can match",
  "/yom openkey [auto | off]   (the key the app presses to open chat: Ctrl+Alt+Shift+F7)",
  "/yom fix [text]   (say what you actually said in the last dictation; the misheard words can be learned)",
  "/yom learn   (save the corrections just offered); /yom learn ask | twice | auto   (how they're saved)",
  "/yom unlearn   (take back the last learned correction)",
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
    db.mode = rest; say("mode " .. rest)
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
-- YapOMaticReply (SavedVariablesPerCharacter): { name, bn } of the last whisperer, so "Reply" still
-- works after a /reload. Only a reload restores it: after a login the Battle.net id may be someone else.
local function heard(name, bn)
  lastWhisperFrom, lastWhisperBN = name, bn
  YapOMaticReply = { name = name, bn = bn }
end
events:SetScript("OnEvent", function(_, event, arg1, arg2, ...)
  if event == "ADDON_LOADED" and arg1 == addonName then
    initDB()
  elseif event == "CHAT_MSG_WHISPER" then
    heard(arg2, nil)
  elseif event == "CHAT_MSG_BN_WHISPER" then
    local bnID = select(11, ...) -- the 13th event argument: the sender's Battle.net account id
    if bnID then heard(arg2, bnID) end
  elseif event == "PLAYER_ENTERING_WORLD" then
    local isInitialLogin, isReloadingUi = arg1, arg2
    if isInitialLogin then
      YapOMaticReply = nil
    elseif isReloadingUi and not lastWhisperFrom and type(YapOMaticReply) == "table" then
      lastWhisperFrom, lastWhisperBN = YapOMaticReply.name, YapOMaticReply.bn
    end
  end
end)
