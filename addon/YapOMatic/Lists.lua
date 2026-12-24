-- The list window: every one-entry-per-line list (channel words, corrections, names ...) in one
-- place, picked on the left and edited on the right, with each line checked as you type
-- (ns.CheckLines). Opened from the options page's list buttons or /yom lists. It keeps its own
-- draft of all the lists: nothing is written until Save, and closing with unsaved edits asks
-- Save / Discard / Keep editing. Lines that would be dropped block Save until they're fixed.
local _, ns = ...

ns.ListSpecs = {
  { key = "channelWords", title = "Channel words", kind = "map", valueFn = ns.NormTarget,
    help = "one per line: what you say = where it goes",
    check = { format = "what you say = where it goes", targets = "send" },
    desc = "The word you start a message with decides which chat it goes to, and isn't sent: \"Guild, anyone up for keys?\" "
      .. "sends \"anyone up for keys?\" to guild chat.\n\n"
      .. "Each line is what you say = where it goes, like \"guildies = GUILD\". Where it goes can be GUILD, OFFICER, PARTY, RAID, "
      .. "RAID_WARNING, SAY, YELL, WHISPER, REPLY, or CHANNEL: and a channel's name.\n\n"
      .. "WHISPER: say the player's name next (\"Whisper Thrall, hi\"). REPLY: answers whoever whispered you last. "
      .. "CHANNEL:Trade finds your trade channel even though its full name is longer (\"Trade - City\")." },
  { key = "cancelWords", title = "Cancel words", kind = "list",
    help = "one per line: end a message with one to throw it away",
    desc = "End a message with one of these to throw it away instead of sending it: \"Guild, this is wrong, never mind\" sends nothing." },
  { key = "sendWords", title = "Send words", kind = "list",
    help = "one per line: end a message with one to send it at once",
    desc = "End a message with one of these to send it straight away, even when Confirm before sending is on. The word itself isn't sent." },
  { key = "corrections", title = "Corrections", kind = "pairs",
    help = "one per line: what was heard = what to write",
    check = { format = "what was heard = what to write" },
    desc = "Fixes words that keep coming out wrong. \"L F M = LFM\" turns \"L F M\" into \"LFM\". "
      .. "Only whole words are changed, so \"elf\" never changes inside \"shelf\". Upper or lower case doesn't matter." },
  { key = "slang", title = "Slang", kind = "list",
    help = "one per line, in the case you want",
    desc = "Words always written exactly like this, however they were capitalized. With \"lol\" here, \"LOL\" and \"Lol\" become \"lol\"; "
      .. "with \"WTS\", \"wts\" becomes \"WTS\"." },
  { key = "words", title = "Extra words", kind = "list", forApp = true,
    help = "one per line: guild name, places, items, slang the speech engine misspells",
    desc = "Words Yap-o-Matic should know how to spell: your guild's name, places, items, or slang it keeps getting wrong. "
      .. "Player names go under Player names.\n\n"
      .. "It picks up changes after you reload the interface (/reload) or log out." },
  { key = "names", title = "Player names", kind = "list", forApp = true,
    help = "one per line: First Surname",
    desc = "Players whose names should always be recognized, even when they're offline or not in your group, guild or friends list.\n\n"
      .. "Yap-o-Matic also uses these to spell the names right when it hears them. "
      .. "It picks up changes after you reload the interface (/reload) or log out." },
  { key = "nicknames", title = "Nicknames", kind = "map", forApp = true,
    help = "one per line: what you say = First Surname",
    check = { format = "what you say = First Surname" },
    desc = "Short names you use when whispering someone: \"girth = Girthquake Tremor\" makes \"Whisper Girth, hi\" go to Girthquake Tremor. "
      .. "A nickname can be two words, and has to be heard exactly (upper or lower case doesn't matter). "
      .. "Nicknames inside the message itself are left as you said them." },
  { key = "learnFrom", title = "Learn names from", kind = "list",
    help = "one per line: GUILD, PARTY, RAID, SAY, YELL, CHANNEL:Trade ...",
    check = { targets = "learn" },
    desc = "Players who talk in these chats become names that whispers and name fixes can match. The last 100 are "
      .. "remembered until you log out or reload.\n\n"
      .. "Your friends, guild, group and target count anyway, whatever this list says, and so do the last 50 people "
      .. "who whispered you, invited you or traded with you, kept apart so a busy chat can't push them out.\n\n"
      .. "One chat per line, written as in Channel words: GUILD, PARTY, RAID, SAY, YELL or CHANNEL:Trade." },
}

local byKey = {}
for _, s in ipairs(ns.ListSpecs) do byKey[s.key] = s end
function ns.ListSpec(key) return byKey[key] end

-- How many entries a saved list has.
function ns.ListCount(spec, db)
  db = db or ns.GetDB()
  local n = 0
  for _ in pairs(db and db[spec.key] or {}) do n = n + 1 end
  return n
end

local function blocking(problems)
  for _, p in ipairs(problems) do if not p.warn then return true end end
  return false
end

StaticPopupDialogs.YAPOMATIC_RELOAD = {
  text = "Yap-o-Matic only picks up changed player names, nicknames and extra words after the interface reloads. Reload now?",
  button1 = "Reload now",
  button2 = "Later",
  OnAccept = function() ReloadUI() end,
  timeout = 0, whileDead = true, hideOnEscape = true, preferredIndex = 3,
}

local W, H, NAV = 640, 440, 150
local frame = CreateFrame("Frame", "YapOMaticListsFrame", UIParent, "BasicFrameTemplateWithInset")
frame:SetSize(W, H)
frame:SetPoint("CENTER")
frame:SetFrameStrata("DIALOG"); frame:SetToplevel(true) -- above the Settings window
frame:SetMovable(true); frame:EnableMouse(true); frame:RegisterForDrag("LeftButton")
frame:SetClampedToScreen(true)
frame:SetScript("OnDragStart", frame.StartMoving)
frame:SetScript("OnDragStop", frame.StopMovingOrSizing)
if type(frame.TitleText) == "table" then frame.TitleText:SetText("Yap-o-Matic lists") end
frame:Hide()
table.insert(UISpecialFrames, "YapOMaticListsFrame") -- Esc closes it (OnHide asks about unsaved edits)

local function text(template, width)
  local fs = frame:CreateFontString(nil, "ARTWORK", template)
  fs:SetJustifyH("LEFT")
  if width then fs:SetWidth(width); fs:SetWordWrap(true) end
  return fs
end

local RIGHT = 12 + NAV + 12
local EDIT_W = W - RIGHT - 14
local title = text("GameFontNormalLarge")
title:SetPoint("TOPLEFT", RIGHT, -34)
local help = text("GameFontDisableSmall", EDIT_W)
help:SetPoint("TOPLEFT", RIGHT, -56)

local border = CreateFrame("Frame", nil, frame, "BackdropTemplate")
border:SetPoint("TOPLEFT", RIGHT, -72)
border:SetSize(EDIT_W, H - 72 - 100)
border:SetBackdrop({
  bgFile = "Interface\\Tooltips\\UI-Tooltip-Background",
  edgeFile = "Interface\\Tooltips\\UI-Tooltip-Border",
  edgeSize = 12, insets = { left = 3, right = 3, top = 3, bottom = 3 },
})
border:SetBackdropColor(0, 0, 0, 0.6)
-- ScrollingEditBoxTemplate as Chattynator uses it here: the font must be set on both the box and
-- its edit box's fontName, or the text is invisible.
local box = CreateFrame("Frame", nil, border, "ScrollingEditBoxTemplate")
box:SetPoint("TOPLEFT", 6, -6)
box:SetPoint("BOTTOMRIGHT", -16, 6) -- room for the scroll bar
local edit = box:GetEditBox()
edit.fontName = "ChatFontNormal"
box:SetFontObject("ChatFontNormal")
-- A thin scroll bar, hidden while the text fits; wired the way Auctionator and Baganator do here.
local bar = CreateFrame("EventFrame", nil, border, "MinimalScrollBar")
bar:SetPoint("TOPRIGHT", -5, -6)
bar:SetPoint("BOTTOMRIGHT", -5, 6)
ScrollUtil.RegisterScrollBoxWithScrollBar(box:GetScrollBox(), bar)
ScrollUtil.AddManagedScrollBarVisibilityBehavior(box:GetScrollBox(), bar)
-- The edit box only covers its text, so the border catches clicks on the empty area.
border:EnableMouse(true)
border:SetScript("OnMouseDown", function() edit:SetFocus() end)

local problemsText = text("GameFontRedSmall", EDIT_W)
problemsText:SetPoint("TOPLEFT", border, "BOTTOMLEFT", 2, -6)
local countText = text("GameFontDisableSmall")
countText:SetPoint("BOTTOMLEFT", RIGHT, 14)

local saveButton = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
saveButton:SetSize(90, 22)
saveButton:SetPoint("BOTTOMRIGHT", -12, 10)
saveButton:SetText("Save")
local cancelButton = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
cancelButton:SetSize(90, 22)
cancelButton:SetPoint("RIGHT", saveButton, "LEFT", -8, 0)
cancelButton:SetText("Cancel")
local restoreButton = CreateFrame("Button", nil, frame, "UIPanelButtonTemplate")
restoreButton:SetSize(150, 22)
restoreButton:SetPoint("RIGHT", cancelButton, "LEFT", -8, 0)
restoreButton:SetText("Restore this list")

------------------------------------------------------------------------------------------------
-- State: the draft text of every list, which one is shown, and whether anything changed.
local drafts, current, dirty, open, closing = {}, nil, false, false, false
-- Each list as it was when the window opened (or last saved): Save writes only the lists edited since, so
-- what /yom learn, /yom word or auto-learn adds while the window is open stays.
local loaded = {}
local navButtons = {}

local function setDirty(on)
  dirty = on
  saveButton:SetEnabled(on)
end

local function problemsOf(spec) return ns.CheckLines(drafts[spec.key], spec.kind, spec.check) end

-- Left list: the shown one in gold, lists with lines that block Save in red.
local function paintNav()
  for _, b in ipairs(navButtons) do
    local color = b.spec == current and "|cffffd100" or (blocking(problemsOf(b.spec)) and "|cffff5555" or "|cffffffff")
    b:SetText(color .. b.spec.title .. "|r")
  end
end

-- Under the box: the first problems, or nothing; and how many entries the list has.
local function showProblems(prefix)
  local problems = problemsOf(current)
  local lines = {}
  for i = 1, math.min(#problems, 2) do lines[i] = "Line " .. problems[i].line .. ": " .. problems[i].text end
  if #problems > 2 then lines[#lines + 1] = "... and " .. (#problems - 2) .. " more." end
  problemsText:SetText((prefix and #problems > 0) and (prefix .. "\n" .. table.concat(lines, "\n")) or table.concat(lines, "\n"))
  local entries = ns.FromLines(drafts[current.key], current.kind, current.valueFn)
  local n = 0
  for _ in pairs(entries) do n = n + 1 end
  countText:SetText(n .. (n == 1 and " entry" or " entries"))
  paintNav()
end

local function select(key)
  current = byKey[key] or ns.ListSpecs[1]
  title:SetText(current.title)
  help:SetText(current.help)
  box:SetText(drafts[current.key])
  showProblems()
end

for i, spec in ipairs(ns.ListSpecs) do
  local b = CreateFrame("Button", nil, frame)
  b:SetSize(NAV, 22)
  b:SetPoint("TOPLEFT", 14, -32 - (i - 1) * 24)
  b:SetNormalFontObject("GameFontHighlight")
  b:SetHighlightTexture("Interface\\QuestFrame\\UI-QuestTitleHighlight", "ADD")
  b.spec = spec
  b:SetText(spec.title)
  local fs = b:GetFontString()
  if fs then fs:ClearAllPoints(); fs:SetPoint("LEFT", 6, 0); fs:SetJustifyH("LEFT") end -- buttons centre their text
  b:SetScript("OnClick", function() select(spec.key) end)
  b:HookScript("OnEnter", function(self)
    GameTooltip:SetOwner(self, "ANCHOR_RIGHT")
    GameTooltip:SetText(spec.title, 1, 1, 1)
    GameTooltip:AddLine(spec.desc, nil, nil, nil, true)
    GameTooltip:Show()
  end)
  b:HookScript("OnLeave", function() GameTooltip:Hide() end)
  navButtons[i] = b
end

edit:HookScript("OnTextChanged", function(_, userInput)
  if not userInput or not current then return end
  drafts[current.key] = edit:GetText()
  setDirty(true)
  showProblems()
end)

local function loadDrafts()
  local db = ns.GetDB()
  for _, spec in ipairs(ns.ListSpecs) do
    drafts[spec.key] = ns.ToLines(db and db[spec.key], spec.kind)
    loaded[spec.key] = drafts[spec.key]
  end
  setDirty(false)
end

-- Writes the edited lists; refused (and that list shown) while a line would be dropped. Changed player
-- names, nicknames or extra words offer a reload: the app only reads them from the saved file.
local function commit()
  for _, spec in ipairs(ns.ListSpecs) do
    if blocking(problemsOf(spec)) then
      select(spec.key)
      showProblems("Fix this before saving:")
      return false
    end
  end
  local db = ns.GetDB()
  if not db then return false end
  local saved = {}
  for _, spec in ipairs(ns.ListSpecs) do saved[spec.key] = ns.ToLines(db[spec.key], spec.kind) end
  local changedForApp = false
  for _, spec in ipairs(ns.ListSpecs) do
    if drafts[spec.key] ~= loaded[spec.key] then
      db[spec.key] = ns.FromLines(drafts[spec.key], spec.kind, spec.valueFn)
    end
    local now = ns.ToLines(db[spec.key], spec.kind)
    if spec.forApp and now ~= saved[spec.key] then changedForApp = true end
    drafts[spec.key], loaded[spec.key] = now, now -- shown as saved: sorted, normalized, with what was learned meanwhile
  end
  setDirty(false)
  select(current.key)
  if ns.OnListsSaved then ns.OnListsSaved() end
  if changedForApp then StaticPopup_Show("YAPOMATIC_RELOAD") end
  return true
end

StaticPopupDialogs.YAPOMATIC_LISTS_UNSAVED = {
  text = "You have unsaved changes to Yap-o-Matic's lists.",
  button1 = "Save",
  button2 = "Discard",
  button3 = "Keep editing",
  OnAccept = function() if commit() then closing = true; frame:Hide() end end,
  OnCancel = function() setDirty(false); closing = true; frame:Hide() end,
  OnAlt = function() end,
  timeout = 0, whileDead = true, hideOnEscape = false, preferredIndex = 3, -- Esc must not discard
}

saveButton:SetScript("OnClick", commit)
cancelButton:SetScript("OnClick", function() frame:Hide() end) -- OnHide asks if anything changed
restoreButton:SetScript("OnClick", function()
  drafts[current.key] = ns.ToLines(ns.Defaults[current.key], current.kind)
  box:SetText(drafts[current.key])
  setDirty(true)
  showProblems()
end)

-- Closing (X, Esc, Cancel) with unsaved edits: show the window again on the next frame, after the
-- close, and ask there. Save and Discard then close it for good.
frame:SetScript("OnHide", function()
  if dirty and not closing then
    C_Timer.After(0, function()
      frame:Show()
      if not StaticPopup_Visible("YAPOMATIC_LISTS_UNSAVED") then StaticPopup_Show("YAPOMATIC_LISTS_UNSAVED") end
    end)
    return
  end
  open, closing = false, false
end)

-- Opens the window at a list (by key; the first list without one). A window that's already open
-- keeps its unsaved edits and just switches list.
function ns.OpenLists(key)
  if not ns.GetDB() then return end
  if not open then loadDrafts() end
  open = true
  frame:Show()
  select(key or (current and current.key) or ns.ListSpecs[1].key)
end
