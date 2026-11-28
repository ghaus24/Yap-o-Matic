-- Options > AddOns > Yap-o-Matic. Same registration as other addons on this client
-- (Settings.RegisterCanvasLayoutCategory + RegisterAddOnCategory). The widgets are a draft:
-- nothing is written until Save; leaving the panel with unsaved edits asks Save / Discard.
local _, ns = ...
if not (Settings and Settings.RegisterCanvasLayoutCategory) then return end

local panel = CreateFrame("Frame")
local scroll = CreateFrame("ScrollFrame", nil, panel, "UIPanelScrollFrameTemplate")
scroll:SetPoint("TOPLEFT", 0, -4)
scroll:SetPoint("BOTTOMRIGHT", -28, 4)
-- The template scrolls half a page per wheel tick; small fixed steps feel smooth.
local function scrollPage(delta)
  local top = scroll:GetVerticalScroll() - delta * 40
  scroll:SetVerticalScroll(math.max(0, math.min(scroll:GetVerticalScrollRange(), top)))
end
scroll:SetScript("OnMouseWheel", function(_, delta) scrollPage(delta) end)
local content = CreateFrame("Frame", nil, scroll)
content:SetSize(630, 1000) -- height set once the layout is done
scroll:SetScrollChild(content)

local loaders, savers = {}, {} -- loaders: settings -> widgets; savers: widgets -> db
local dirty = false
local saveButton

local function setDirty(on)
  dirty = on
  if saveButton then saveButton:SetEnabled(on) end
end

local function label(template, s, width)
  local fs = content:CreateFontString(nil, "ARTWORK", template)
  fs:SetJustifyH("LEFT")
  if width then fs:SetWidth(width); fs:SetWordWrap(true) end
  fs:SetText(s)
  return fs
end

-- Hover description, shown in the standard game tooltip.
local function tip(frame, title, text)
  frame:HookScript("OnEnter", function(self)
    GameTooltip:SetOwner(self, "ANCHOR_RIGHT")
    GameTooltip:SetText(title, 1, 1, 1)
    GameTooltip:AddLine(text, nil, nil, nil, true)
    GameTooltip:Show()
  end)
  frame:HookScript("OnLeave", function() GameTooltip:Hide() end)
end

-- Layout: rows go top to bottom at a running y, in three headed sections.
local L, R, W = 16, 326, 290        -- left column, right column, column width
local FULL = R - L + W              -- the width of a section rule
local y = 0

-- Gold section title with a thin rule under it.
local function heading(text)
  if y < -62 then y = y - 6 end -- a little more room between sections than between rows
  label("GameFontNormalLarge", text):SetPoint("TOPLEFT", L, y)
  local line = content:CreateTexture(nil, "ARTWORK")
  line:SetColorTexture(1, 0.82, 0, 0.35)
  line:SetSize(FULL, 1)
  line:SetPoint("TOPLEFT", L, y - 22)
  y = y - 30
end

local function checkbox(text, get, set, help)
  local cb = CreateFrame("CheckButton", nil, content, "UICheckButtonTemplate")
  cb:SetPoint("TOPLEFT", 12, y + 2)
  local fs = cb:CreateFontString(nil, "ARTWORK", "GameFontHighlight") -- own label: template field names vary
  fs:SetPoint("LEFT", cb, "RIGHT", 4, 0)
  fs:SetText(text)
  cb:SetHitRectInsets(0, -320, 0, 0) -- hovering/clicking the label counts too
  tip(cb, text, help)
  cb:SetScript("OnClick", function() setDirty(true) end)
  loaders[#loaders + 1] = function(s) cb:SetChecked(get(s)) end
  savers[#savers + 1] = function(db) set(db, cb:GetChecked() and true or false) end
  y = y - 26
end

-- A titled dropdown row, built the way Chattynator, Syndicator and Leatrix Plus do on this client
-- (DropdownButton + WowStyle1DropdownTemplate + SetupMenu/CreateRadio). choices: { key, text };
-- current() is the chosen key, choose(key) runs when the player picks one (a draft until Save).
local function dropdown(title, choices, current, choose, help)
  label("GameFontNormal", title):SetPoint("TOPLEFT", L, y - 6)
  local d = CreateFrame("DropdownButton", nil, content, "WowStyle1DropdownTemplate")
  d:SetPoint("TOPLEFT", 140, y)
  d:SetWidth(260)
  d:SetupMenu(function(_, root)
    for _, c in ipairs(choices) do
      root:CreateRadio(c[2], function() return current() == c[1] end, function() choose(c[1]); setDirty(true) end)
    end
  end)
  tip(d, title, help)
  y = y - 32
  return d
end

-- A row of buttons that open the list window (Lists.lua) at a list, each with how many entries
-- the list has. The lists aren't part of this page's draft: the window saves them itself.
local listButtons = {}
local function lists(keys)
  for i, key in ipairs(keys) do
    local spec = ns.ListSpec(key)
    local b = CreateFrame("Button", nil, content, "UIPanelButtonTemplate")
    b:SetSize(190, 22)
    b:SetPoint("TOPLEFT", L + (i - 1) * 205, y)
    b:SetText(spec.title)
    b:SetScript("OnClick", function() ns.OpenLists(key) end)
    tip(b, spec.title, spec.desc .. "\n\nClick to edit it in the list window.")
    listButtons[#listButtons + 1] = { button = b, spec = spec }
  end
  y = y - 34
end

local function countLists()
  for _, l in ipairs(listButtons) do l.button:SetText(l.spec.title .. " (" .. ns.ListCount(l.spec) .. ")") end
end
ns.OnListsSaved = function() countLists() end

-- Fill the widgets from saved settings (or from the defaults, for Restore defaults).
local function load(source)
  source = source or ns.GetDB()
  if not source then return end
  for _, f in ipairs(loaders) do f(source) end
end

local function save()
  local db = ns.GetDB()
  if not db then return end
  for _, f in ipairs(savers) do f(db) end
  setDirty(false)
end

label("GameFontNormalLarge", "Yap-o-Matic"):SetPoint("TOPLEFT", 16, -10)

-- Save and Restore defaults don't scroll: they sit left of the Settings window's Close button
-- (see placeButtons), or in a bar under the scroll area if that button isn't there.
local reset = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
reset:SetSize(140, 22)
reset:SetText("Restore defaults")
reset:SetScript("OnClick", function() load(ns.Defaults); setDirty(true) end) -- still needs Save
tip(reset, "Restore defaults", "Puts every setting on this page back to how it was when you installed Yap-o-Matic. Nothing changes until you click Save. "
  .. "The lists have their own Restore this list button in the list window.")

saveButton = CreateFrame("Button", nil, panel, "UIPanelButtonTemplate")
saveButton:SetSize(90, 22)
reset:SetPoint("RIGHT", saveButton, "LEFT", -8, 0)
saveButton:SetText("Save")
saveButton:SetScript("OnClick", save)
tip(saveButton, "Save", "Applies your changes right away. The lists are saved in the list window.")

label("GameFontHighlightSmall", "How the messages you speak are sent to chat. Click Save to apply changes.", 600)
  :SetPoint("TOPLEFT", 16, -34)
y = -62

------------------------------------------------------------------------------------------------
heading("Sending")
checkbox("Confirm before sending (Enter sends, Esc discards)",
  function(s) return s.mode == "confirm" end,
  function(db, on) db.mode = on and "confirm" or "auto" end,
  "Off: your message is sent as soon as you stop talking.\n\n"
  .. "On: your message appears in a box first, so you can check or fix it. Press Enter to send it, or Esc to throw it away. "
  .. "Ending a message with \"send it\" sends it straight away, even with this on.")
checkbox("Debug: show what each dictation was understood as",
  function(s) return s.debug end, function(db, on) db.debug = on end,
  "Adds a line to your chat window for every message: what was heard and where it went. Only you can see it. "
  .. "Turn it on when a message doesn't go where you expected.")

-- Channel fallback, with a target box shown for Custom.
local FALLBACK_HELP = "What happens when a message doesn't start with a channel word like \"Guild\" or \"Party\".\n\n"
  .. "None: the message isn't sent, and chat tells you what was heard. Start every message with a channel word; "
  .. "misheard ones that still sound close work (\"Gild\" counts as guild, \"Cardi\" as party).\n\n"
  .. "Last: the message goes to the same chat as your previous one.\n\n"
  .. "Custom: the message always goes to the chat you type in the box, for example GUILD, PARTY, SAY or CHANNEL:Trade."
local CHOICES = { { "none", "None (require channel as first word)" }, { "last", "Last" }, { "custom", "Custom" } }
local choice = "none"
local custom = CreateFrame("EditBox", nil, content, "InputBoxTemplate")
local customHint = label("GameFontDisableSmall", "e.g. GUILD, PARTY, SAY, CHANNEL:Trade", 200)
local fallback
local function pick(c)
  choice = c
  custom:SetShown(c == "custom"); customHint:SetShown(c == "custom")
  fallback:GenerateMenu() -- refreshes the shown choice
end
fallback = dropdown("Channel fallback", CHOICES, function() return choice end, pick, FALLBACK_HELP)
y = y - 8 -- room for the Custom hint under the box
custom:SetPoint("LEFT", fallback, "RIGHT", 16, 0)
custom:SetSize(150, 22)
custom:SetAutoFocus(false)
custom:SetScript("OnEnterPressed", function(self) self:ClearFocus() end)
custom:SetScript("OnTextChanged", function(_, userInput) if userInput then setDirty(true) end end)
tip(custom, "Custom channel", "The chat that messages without a channel word go to. Type one of GUILD, OFFICER, PARTY, RAID, SAY or YELL, "
  .. "or the name of a channel you're in (Trade, General, one you made; CHANNEL:Trade also works). Upper or lower case both work.")
customHint:SetPoint("TOPLEFT", custom, "BOTTOMLEFT", -4, -2)
loaders[#loaders + 1] = function(s)
  local d = s.default or "none"
  custom:SetText((d == "none" or d == "last") and "" or d)
  pick((d == "none" or d == "last") and d or "custom")
end
savers[#savers + 1] = function(db)
  local v = custom:GetText():gsub("^%s+", ""):gsub("%s+$", "")
  if choice == "custom" and v ~= "" then db.default = ns.NormTarget(v)
  elseif choice == "custom" then db.default = "last" -- nothing typed: the old behaviour
  else db.default = choice end
  custom:SetText(choice == "custom" and v ~= "" and db.default or "")
  pick((db.default == "none" or db.default == "last") and db.default or "custom")
end

lists({ "channelWords", "cancelWords", "sendWords" })

------------------------------------------------------------------------------------------------
heading("Text")
checkbox("Remove the final period",
  function(s) return s.stripPeriod end, function(db, on) db.stripPeriod = on end,
  "Speech recognition ends most sentences with a period, which looks stiff in chat. This removes one period at the end of a message (\"...\" is kept).")
checkbox("Remove quote marks",
  function(s) return s.stripQuotes end, function(db, on) db.stripQuotes = on end,
  "Speech recognition often puts \"quote marks\" around words for no reason, which makes chat look like a bot wrote it. "
  .. "This removes double quotes and keeps the words inside them. Apostrophes (don't, Thrall's) are kept.")

local CASES = { { "normal", "As heard" }, { "first", "Lowercase the first letter" }, { "all", "All lowercase" } }
local caseChoice = "normal"
local caseDrop
caseDrop = dropdown("Letter case", CASES, function() return caseChoice end,
  function(c) caseChoice = c; caseDrop:GenerateMenu() end,
  "As heard: capitals where speech recognition puts them, usually at the start of each sentence and on names.\n\n"
  .. "Lowercase the first letter: the message starts with a small letter, the rest is as heard.\n\n"
  .. "All lowercase: every word is written small, player names too, for a casual chat style. "
  .. "Words in your Slang list keep their own spelling, so LFM and DPS stay in capitals.\n\n"
  .. "Who a whisper goes to isn't affected.")
loaders[#loaders + 1] = function(s) caseChoice = s.case or "normal"; caseDrop:GenerateMenu() end
savers[#savers + 1] = function(db) db.case = caseChoice end

local LEARN = { { "ask", "Ask each time" }, { "twice", "Save after seeing it twice" }, { "auto", "Save at once" } }
local learnChoice = "ask"
local learnDrop
learnDrop = dropdown("Learn corrections", LEARN, function() return learnChoice end,
  function(c) learnChoice = c; learnDrop:GenerateMenu() end,
  "When a message comes out wrong and you correct it, Yap-o-Matic can remember the words it "
  .. "misheard, so they come out right from then on. If it heard \"suck you buzz\" and you corrected that to \"succubus\", "
  .. "it can write \"succubus\" every time.\n\n"
  .. "There are two ways to correct a message: change the text in the confirm box before you send it, or type /yom fix "
  .. "after it was sent and enter what you really said.\n\n"
  .. "Ask each time: a line in your chat, which only you see, shows the correction. Type /yom learn to remember it, "
  .. "or ignore it and nothing is remembered.\n\n"
  .. "Save after seeing it twice: you're not asked. A correction is remembered once you've made the same one twice.\n\n"
  .. "Save at once: you're not asked. Every correction is remembered straight away.\n\n"
  .. "What it remembers shows up in the Corrections and Slang lists below, where you can change or delete it. "
  .. "Typing /yom unlearn removes the last one.")
loaders[#loaders + 1] = function(s) learnChoice = s.learn or "ask"; learnDrop:GenerateMenu() end
savers[#savers + 1] = function(db) db.learn = learnChoice end

lists({ "corrections", "slang", "words" })

------------------------------------------------------------------------------------------------
heading("Names")
checkbox("Fix misheard player names",
  function(s) return s.fixNames end, function(db, on) db.fixNames = on end,
  "Fixes player names that were misheard, using the players you know: your group, your target, friends, guild, "
  .. "people who whispered you, and people talking in the chats under Learn names from.\n\n"
  .. "\"Whisper Thral, hi\" goes to Thrall, and \"Jayna\" in a message becomes \"Jaina\". Turn on Debug to see each fix.")
lists({ "names", "nicknames", "learnFrom" })

content:SetHeight(-y + 10)

local function closeSettings()
  if SettingsPanel and SettingsPanel:IsShown() then HideUIPanel(SettingsPanel) end
end

StaticPopupDialogs.YAPOMATIC_UNSAVED = {
  text = "You have unsaved Yap-o-Matic settings.",
  button1 = "Save",
  button2 = "Discard",
  button3 = "Keep editing",
  OnAccept = function() save(); closeSettings() end,
  OnCancel = function() setDirty(false); load(); closeSettings() end,
  OnAlt = function() end,
  timeout = 0, whileDead = true, hideOnEscape = false, preferredIndex = 3, -- Esc must not discard
}

-- Blocking the close outright would mean overriding Blizzard's Settings window code, which
-- taints it (and can break e.g. key binding changes). Instead, if it closes (or switches
-- away) with unsaved changes, reopen our page on the next frame, after the close sequence,
-- and ask there.
local function promptIfUnsaved(why)
  local db = ns.GetDB()
  if db and db.debug then
    DEFAULT_CHAT_FRAME:AddMessage("|cff66ccffYap-o-Matic:|r settings " .. why .. ", unsaved changes: " .. tostring(dirty))
  end
  if not dirty then return end
  C_Timer.After(0, function()
    if not dirty or StaticPopup_Visible("YAPOMATIC_UNSAVED") then return end
    if not panel:IsVisible() then ns.OpenOptions() end
    StaticPopup_Show("YAPOMATIC_UNSAVED")
  end)
end

-- The Settings window calls these on canvas panels (every addon here defines them).
panel.OnCommit = function() promptIfUnsaved("closed") end
panel.OnRefresh = function() countLists(); if not dirty then load() end end
panel.OnDefault = function() load(ns.Defaults); setDirty(true) end
-- Beside Close, the buttons are children of the Settings window (our page's area may clip
-- them), so they're shown and hidden with our page. Only frames are added there; none of
-- Blizzard's code or fields is touched, so the window stays untainted.
local function placeButtons()
  local close = SettingsPanel and SettingsPanel.CloseButton
  saveButton:ClearAllPoints()
  scroll:ClearAllPoints()
  scroll:SetPoint("TOPLEFT", 0, -4)
  if close and close.GetFrameLevel then
    saveButton:SetParent(SettingsPanel); reset:SetParent(SettingsPanel)
    saveButton:SetPoint("RIGHT", close, "LEFT", -8, 0)
    saveButton:SetFrameLevel(close:GetFrameLevel()); reset:SetFrameLevel(close:GetFrameLevel())
    scroll:SetPoint("BOTTOMRIGHT", -28, 4)
  else
    saveButton:SetPoint("BOTTOMRIGHT", panel, "BOTTOMRIGHT", -8, 6)
    scroll:SetPoint("BOTTOMRIGHT", -28, 36)
  end
  saveButton:Show(); reset:Show()
end

panel:SetScript("OnShow", function() placeButtons(); panel.OnRefresh() end)
panel:SetScript("OnHide", function()
  saveButton:Hide(); reset:Hide()
  promptIfUnsaved("hidden")
end)
placeButtons()
saveButton:Hide(); reset:Hide() -- until our page is shown
setDirty(false)

local category = Settings.RegisterCanvasLayoutCategory(panel, "Yap-o-Matic")
Settings.RegisterAddOnCategory(category)
function ns.OpenOptions() Settings.OpenToCategory(category:GetID()) end
