-- The open-chat key: what the app presses instead of its first Enter, so a dictation works with the chat
-- box already open. A bare Enter toggles chat: in an open box it sends what you were typing (and the
-- dictation is lost), in an empty one it closes the box. This key opens chat only when it's closed. In an
-- open box it sets what you were typing aside and empties the box for the app's "/yap" line; once /yap has
-- handled the dictation, chat opens again with your text, on the channel it was on.
local addonName, ns = ...

-- Ctrl+Alt+Shift+F7: three modifiers make a clash with the player's own keys unlikely, and it isn't
-- Fennec's (Ctrl+Alt+Shift+F11) or TypeWhisper's (Ctrl+Shift+F8 to F11). Not F22, as 0.31.3 had it:
-- Forever takes the binding, but its key bindings never see an F13-F24 key the app sends (a chat box
-- does), so chat never opened (seen with a key logger, 2026-11-24). The app checks the key against its
-- Discord key and keeps to Enter if they're the same.
ns.OpenKey = "ALT-CTRL-SHIFT-F7"
-- The app presses these for the talk key while the confirm box waits: once to send it, twice to drop it
-- (ns.ConfirmKey). Caught by the box itself, by a key binding when no text box has the keyboard, by the chat
-- boxes, and by any other text box that has the keyboard while the confirm box is up. Harmless anywhere
-- else: they type nothing, and with no box there's nothing to send.
ns.SendKey = "ALT-CTRL-SHIFT-F8"
ns.DropKey = "ALT-CTRL-SHIFT-F9"
local BUTTON = "YapOMaticOpenChat"
local ACTION = "CLICK " .. BUTTON .. ":LeftButton"
local ASIDE_WAIT = 3 -- seconds: text set aside comes back this long after the app's last line, /yap or not

local bound      -- the key bound now, or nil
local notes = {} -- what binding said, for /yom openkey
local aside      -- what you were typing: { text, chatType, tellTarget, channelTarget, box, due }
local typed = {} -- each chat box's text as of its last change, to see what a paste inserted
local hooked, hookedCount = {}, 0
local other = {} -- text boxes that aren't chat's: only the send and drop keys there
-- Modifiers as the chat box saw them: the app presses and releases the whole chord at once, so by the
-- time the box handles F7 the live state can already read as released (TypeWhisper found the same).
local mods = { ctrl = false, alt = false, shift = false }
local MODS = { LCTRL = "ctrl", RCTRL = "ctrl", LALT = "alt", RALT = "alt", LSHIFT = "shift", RSHIFT = "shift" }

local opening = false -- the addon itself is opening chat (for the app's line, or your text coming back), not you

local function db() return ns.GetDB() end
local function trace(text) if db() and db().debug then ns.Say("open-chat key: " .. text) end end
local function quote(text) return "\"" .. text .. "\"" end

-- "ALT-CTRL-SHIFT-F7" -> "Ctrl+Alt+Shift+F7", as players read keys.
local function readable(key)
  if not key then return "none" end
  return (key:gsub("ALT%-CTRL%-SHIFT%-", "Ctrl+Alt+Shift+"))
end

-- key (as a box's OnKeyDown has it, "F7") with the chord's modifiers down: chord "ALT-CTRL-SHIFT-F7".
local function pressed(chord, key)
  if not chord or key ~= chord:match("([^%-]+)$") then return false end
  local function down(name, live) return mods[name] or (live ~= nil and live() and true) or false end
  return down("ctrl", IsControlKeyDown) and down("alt", IsAltKeyDown) and down("shift", IsShiftKeyDown)
end

local function isChord(key) return pressed(bound, key) end

---------------------------------------------------------------------------------------------
-- Setting text aside and putting it back.

local function touch()
  aside.due = GetTime() + ASIDE_WAIT
  C_Timer.After(ASIDE_WAIT, function()
    if aside and GetTime() >= aside.due - 0.05 then ns.RestoreAside() end
  end)
end

-- eb's text goes aside (with its channel) and eb is emptied for the app's line. A second lot while the
-- first still waits (the confirm box was showing) joins it.
local function setAside(eb, text)
  if not text or not text:find("%S") then return false end
  if aside then
    aside.text = aside.text .. " " .. text
  else
    aside = { text = text, box = eb, chatType = eb:GetAttribute("chatType"),
      tellTarget = eb:GetAttribute("tellTarget"), channelTarget = eb:GetAttribute("channelTarget") }
  end
  typed[eb] = ""
  eb:SetText("")
  touch()
  trace("set aside " .. quote(text))
  return true
end

local function activate(eb)
  local f = ChatEdit_ActivateChat or (ChatFrameUtil and ChatFrameUtil.ActivateChat)
  if f then f(eb); return eb end
  local open = ChatFrame_OpenChat or (ChatFrameUtil and ChatFrameUtil.OpenChat)
  if open then open("", eb.chatFrame) end
  return ns.OpenChatBox() or eb
end

local function updateHeader(eb)
  if eb.UpdateHeader then eb:UpdateHeader() elseif ChatEdit_UpdateHeader then ChatEdit_UpdateHeader(eb) end
end

local function putBack(a)
  local open = ns.OpenChatBox()
  if open and (open:GetText() or ""):find("%S") then
    -- You've started typing something else since: don't overwrite either.
    ns.Say("What you were typing before the dictation: " .. a.text)
    return
  end
  local eb = open or a.box
  -- A whisper window closed since: the main chat box, on the same channel.
  if eb.chatFrame and eb.chatFrame.IsShown and not eb.chatFrame:IsShown() and ChatFrame1EditBox then eb = ChatFrame1EditBox end
  if not open then
    opening = true
    local ok, got = pcall(activate, eb)
    opening = false
    if not ok then error(got, 0) end
    eb = got
  end
  eb:SetAttribute("chatType", a.chatType)
  eb:SetAttribute("tellTarget", a.tellTarget)
  eb:SetAttribute("channelTarget", a.channelTarget)
  updateHeader(eb)
  typed[eb] = a.text
  eb:SetText(a.text)
  if eb.SetCursorPosition then eb:SetCursorPosition(#a.text) end
  trace("put back " .. quote(a.text))
end

-- Chat opens again with the text set aside, even with a message waiting in the confirm box: that box doesn't
-- take the keyboard, so you carry on typing.
function ns.RestoreAside()
  if not aside or (ns.ConfirmBox and ns.ConfirmBox:HasFocus() == true) then return end
  local a = aside
  aside = nil
  local ok, err = pcall(putBack, a)
  if not ok then ns.Say("|cffff5555couldn't reopen chat (" .. tostring(err) .. "). What you were typing:|r " .. a.text) end
end

---------------------------------------------------------------------------------------------
-- Another addon's text box with the keyboard: a whisper window of its own (EnhanceQoL's, for one). The
-- app's line would be pasted there and sent as it is, "/yap Say, hi" whispered to whoever the window is
-- for. Key bindings don't fire in it, so the box itself hands the keyboard to chat, keeping its text, and
-- gets it back once /yap is done (unless chat came back with your own text, or you've clicked elsewhere).

local lent, lentDue -- that box, and when it gets the keyboard back if no /yap comes

local function giveBack()
  local eb = lent
  if not eb or (ns.ConfirmBox and ns.ConfirmBox:HasFocus() == true) then return end
  lent = nil
  if ns.OpenChatBox() or (GetCurrentKeyBoardFocus and GetCurrentKeyBoardFocus()) then return end
  if eb.IsVisible and not eb:IsVisible() then return end
  eb:SetFocus()
  trace("gave the keyboard back to the other text box")
end

local function lendLater()
  lentDue = GetTime() + ASIDE_WAIT
  C_Timer.After(ASIDE_WAIT, function()
    if lent and GetTime() >= lentDue - 0.05 then giveBack() end
  end)
end

local openChat
local function lend(eb)
  lent = eb
  eb:ClearFocus()
  openChat()
  lendLater()
  trace("took the keyboard from another addon's text box")
end

-- Core: /yap has handled a dictation (its own chat-box closing runs first, on the same next frame).
function ns.YapDone()
  if aside then C_Timer.After(0, ns.RestoreAside) end
  if lent then C_Timer.After(0, giveBack) end
end
-- Core: a "/yap+" part came; the next part follows, so the text stays aside a while longer.
function ns.YapPart()
  if aside then touch() end
  if lent then lendLater() end
end
-- Core: the confirm box closed.
function ns.ConfirmHidden()
  if aside then C_Timer.After(0, ns.RestoreAside) end
  if lent then C_Timer.After(0, giveBack) end
end

---------------------------------------------------------------------------------------------
-- The key, outside a chat box (a key binding) and inside one (the box's own key handler: while a chat
-- box has the keyboard, key bindings don't fire).

local function openChatNow()
  local eb = ns.OpenChatBox()
  if eb then
    -- Open but without the keyboard (IM-style chat, a controller): same as inside it, then focus it.
    setAside(eb, eb:GetText())
    if not (eb.HasFocus and eb:HasFocus()) then activate(eb) end
    trace("chat was open; gave it the keyboard")
    return
  end
  local open = ChatFrame_OpenChat or (ChatFrameUtil and ChatFrameUtil.OpenChat)
  if open then open("") end
  trace("opened chat")
end

function openChat()
  opening = true
  local ok, err = pcall(openChatNow)
  opening = false
  if not ok then error(err, 0) end
end

-- Your own Enter (chat opening empty) while a message waits in the confirm box: the box takes the keyboard so
-- you can change the text, and chat closes again. Not when the addon opens chat itself, and not with text
-- already in chat ("/" or something you'd typed): then you meant chat. On the next frame, once WoW has finished
-- opening it.
local function deactivate(eb)
  local f = ChatEdit_DeactivateChat or (ChatFrameUtil and ChatFrameUtil.DeactivateChat)
  if f then f(eb) end
  if eb.HasFocus and eb:HasFocus() and eb.ClearFocus then eb:ClearFocus() end
end

local function editInstead(eb)
  if opening or not (ns.ConfirmWaiting and ns.ConfirmWaiting()) then return end
  C_Timer.After(0, function()
    local box = ns.ConfirmBox
    if not (ns.ConfirmWaiting and ns.ConfirmWaiting()) or box:HasFocus() == true then return end
    if (eb:GetText() or "") ~= "" then return end
    deactivate(eb)
    box:SetFocus()
    trace("Enter with a message waiting: the confirm box has the keyboard")
  end)
end

-- The send and drop keys when no text box has the keyboard: key bindings, like the open-chat key's.
local function keyButton(name, send)
  local b = CreateFrame("Button", name, UIParent)
  b:RegisterForClicks("AnyDown")
  b:SetScript("OnClick", function()
    local ok, err = pcall(ns.ConfirmKey, send)
    if not ok then ns.Say("|cffff5555" .. (send and "send" or "drop") .. " key failed: " .. tostring(err) .. "|r") end
  end)
end
keyButton("YapOMaticSend", true)
keyButton("YapOMaticDrop", false)

local button = CreateFrame("Button", BUTTON, UIParent)
button:RegisterForClicks("AnyDown")
button:SetScript("OnClick", function()
  local ok, err = pcall(openChat)
  if not ok then ns.Say("|cffff5555open-chat key failed: " .. tostring(err) .. "|r") end
end)

local function onKeyDown(eb, key)
  if MODS[key] then mods[MODS[key]] = true; return end
  if pressed(ns.SendKey, key) then ns.ConfirmKey(true); return end
  if pressed(ns.DropKey, key) then ns.ConfirmKey(false); return end
  if not isChord(key) then return end
  if other[eb] then
    lend(eb)
  elseif eb == ns.ConfirmBox then
    -- The confirm box has the keyboard: chat takes it, so the app's Enter can't send what's in the box.
    openChat()
  elseif not setAside(eb, eb:GetText()) then
    trace("chat box already open and empty")
  end
end

-- Safety net for a key the box didn't recognise as the chord: the app's "/yap" line pasted into what you
-- were typing ("brb/yap Guild, hi") would go out as one ordinary message. Seen as a paste that inserts a
-- line starting "/yap" into text that was there before.
local function insertedText(before, text)
  local p = 0
  while p < #before and p < #text and before:byte(p + 1) == text:byte(p + 1) do p = p + 1 end
  local s = 0
  while s < #before - p and s < #text - p and before:byte(#before - s) == text:byte(#text - s) do s = s + 1 end
  return text:sub(p + 1, #text - s)
end

local function onTextChanged(eb)
  local before, text = typed[eb] or "", eb:GetText() or ""
  typed[eb] = text
  if not before:find("%S") then return end
  local inserted = insertedText(before, text)
  if not inserted:find("^/yap%+? ") then return end
  setAside(eb, before)
  typed[eb] = inserted
  eb:SetText(inserted)
end

-- The same net in another addon's box that missed the key: the line is taken out (the box keeps what it
-- had) and goes into chat instead, where the app's Enter runs it.
local function onOtherTextChanged(eb)
  local before, text = typed[eb] or "", eb:GetText() or ""
  typed[eb] = text
  local inserted = insertedText(before, text)
  if not inserted:find("^/yap%+? ") then return end
  typed[eb] = before
  eb:SetText(before)
  lend(eb)
  local chat = ns.OpenChatBox()
  if chat then
    typed[chat] = inserted
    chat:SetText(inserted)
  end
end

-- And in the confirm box, should your Enter have handed it the keyboard just as the app opened chat with a
-- plain Enter (its fallback when the open-chat key isn't bound): the app's line goes into chat, where its
-- next Enter runs it, not out with your waiting message.
local function onConfirmTextChanged(eb)
  local text = eb:GetText() or ""
  local at = text:find("/yap%+? ")
  if not at then return end
  local before, inserted = text:sub(1, at - 1), text:sub(at)
  eb:SetText(before)
  eb:ClearFocus()
  openChat()
  local chat = ns.OpenChatBox()
  if chat then
    typed[chat] = inserted
    chat:SetText(inserted)
  end
  trace("the app's line went into the confirm box; moved it to chat")
end

local function guarded(fn)
  return function(...)
    local ok, err = pcall(fn, ...)
    if not ok and db() and db().debug then ns.Say("|cffff5555open-chat key: " .. tostring(err) .. "|r") end
  end
end

local function listen(eb, notChat)
  if type(eb) ~= "table" or hooked[eb] or not eb.HookScript then return end
  hooked[eb] = true
  other[eb] = notChat or nil
  hookedCount = hookedCount + 1
  eb:HookScript("OnKeyDown", guarded(onKeyDown))
  eb:HookScript("OnKeyUp", function(_, key) if MODS[key] then mods[MODS[key]] = false end end)
  -- Releases that happen elsewhere never reach this box.
  eb:HookScript("OnEditFocusLost", function() mods.ctrl, mods.alt, mods.shift = false, false, false end)
  if eb == ns.ConfirmBox then eb:HookScript("OnTextChanged", guarded(onConfirmTextChanged)); return end
  typed[eb] = eb.GetText and eb:GetText() or ""
  eb:HookScript("OnTextChanged", guarded(notChat and onOtherTextChanged or onTextChanged))
end

local function listenAll()
  for i = 1, (tonumber(NUM_CHAT_WINDOWS) or 10) + 10 do listen(_G["ChatFrame" .. i .. "EditBox"]) end
  listen(ns.ConfirmBox)
end

---------------------------------------------------------------------------------------------
-- Binding. Override bindings sit on top of the player's own and are never saved with them; they can't
-- change in combat, so a /reload mid-fight binds when it ends. The saved data (YapOMaticDB.openKey,
-- .openKeyAt) tells the app which key to press; WoW writes it at /reload or logout.

local owner = CreateFrame("Frame", "YapOMaticOpenChatOwner")

local function record()
  local d = db()
  if not d then return end
  d.openKey = bound
  d.openKeyAt = bound and time and time() or nil
  d.openKeyWorks = nil -- left by a test build of 0.31.0; nothing reads it
end

local function bind()
  if InCombatLockdown and InCombatLockdown() then
    notes = { "waiting for the end of combat" }
    owner:RegisterEvent("PLAYER_REGEN_ENABLED")
    return
  end
  owner:UnregisterEvent("PLAYER_REGEN_ENABLED")
  if ClearOverrideBindings then ClearOverrideBindings(owner) end
  bound, notes = nil, {}
  -- "low" picked F7 over F22 before 0.31.5; F7 is the only key now, so it's the default.
  if db() and db().openKeyChoice == "low" then db().openKeyChoice = nil end
  if db() and db().openKeyChoice == "off" then
    notes[1] = "turned off (/yom openkey auto turns it back on)"
  else
    local key = ns.OpenKey
    local ok, err = pcall(SetOverrideBindingClick, owner, true, key, BUTTON, "LeftButton")
    local action = ok and GetBindingAction and GetBindingAction(key, true)
    if ok and action == ACTION then
      bound = key
    else
      notes[1] = readable(key) .. " wasn't taken (" .. (ok and ("bound to " .. tostring(action)) or tostring(err)) .. ")"
      if ClearOverrideBindings then ClearOverrideBindings(owner) end
    end
  end
  -- The send and drop keys: bound whatever the open-chat key does.
  for _, k in ipairs({ { ns.SendKey, "YapOMaticSend" }, { ns.DropKey, "YapOMaticDrop" } }) do
    local ok, err = pcall(SetOverrideBindingClick, owner, true, k[1], k[2], "LeftButton")
    if not ok then notes[#notes + 1] = readable(k[1]) .. " wasn't taken (" .. tostring(err) .. ")" end
  end
  record()
end

-- Whisper windows add chat boxes later: each is picked up when it's activated, or failing that the first
-- time it has the keyboard.
local function pickUp(eb)
  if not hooked[eb] then listen(eb) end
  local ok, err = pcall(editInstead, eb)
  if not ok then trace(tostring(err)) end
end
if ChatEdit_ActivateChat then hooksecurefunc("ChatEdit_ActivateChat", pickUp) end
if ChatFrameUtil and ChatFrameUtil.ActivateChat then hooksecurefunc(ChatFrameUtil, "ActivateChat", pickUp) end
owner:SetScript("OnUpdate", function()
  local f = GetCurrentKeyBoardFocus and GetCurrentKeyBoardFocus()
  if not f or hooked[f] then return end
  if f.GetAttribute and f:GetAttribute("chatType") then listen(f)
  -- Another addon's text box: the open-chat key hands chat the keyboard, and the send and drop keys work there.
  elseif f.IsObjectType and f:IsObjectType("EditBox") then listen(f, true) end
end)

-- The app sees the key WoW last wrote to disk, read at login before bind() records the new one. When
-- they differ (the addon's first load, an addon update, a combat-deferred bind) the app would press the
-- wrong key or none until the next /reload or logout, so say so once.
local onDisk, reminded
local function remind()
  if reminded or not db() or bound == onDisk then return end
  reminded = true
  ns.Say("type /reload once so that dictating works with the chat box already open.")
end

owner:RegisterEvent("PLAYER_LOGIN")
owner:RegisterEvent("PLAYER_LOGOUT")
owner:SetScript("OnEvent", function(_, event)
  if event == "PLAYER_LOGIN" then
    onDisk = db() and db().openKey
    listenAll()
    bind()
    trace("listening on " .. hookedCount .. " chat boxes; " .. (bound and readable(bound) .. " bound" or table.concat(notes, "; ")))
    if not (InCombatLockdown and InCombatLockdown()) then remind() end
  elseif event == "PLAYER_REGEN_ENABLED" then
    bind()
    remind()
  elseif event == "PLAYER_LOGOUT" then
    record() -- again: /yom reset since login starts the saved data over
  end
end)

---------------------------------------------------------------------------------------------
-- /yom openkey [auto | off]  ("low" still works: it was F7, which auto is now)

function ns.OpenKeyCommand(rest)
  rest = (rest or ""):lower()
  if rest == "auto" or rest == "low" or rest == "off" then
    db().openKeyChoice = rest == "off" and "off" or nil
    bind()
  elseif rest ~= "" then
    ns.Say("/yom openkey auto | off")
    return
  end
  ns.Say("open-chat key: " .. readable(bound) .. "; listening on " .. hookedCount .. " chat boxes")
  -- Asked again each time: something may have taken the key since it was bound.
  local now = bound and GetBindingAction and GetBindingAction(bound, true)
  if now and now ~= ACTION then
    ns.Say("  but WoW now has it bound to " .. (now ~= "" and now or "nothing") .. " (/yom openkey auto binds it again)")
  end
  for _, n in ipairs(notes) do ns.Say("  " .. n) end
  if rest ~= "" then ns.Say("Type /reload so the app sees the change.") end
end
