-- WoW's chat boxes, key bindings, keyboard and frame timer, just enough for OpenChat.lua. Loaded after the
-- stubs core_spec uses (AddonParseTests.WowStubs) and before the addon's files; openchat_spec.lua drives it.

-- Time stands still until Advance(); timers then run in time order (registration order on a tie),
-- like WoW's next-frame C_Timer.After(0).
Now = 100
function GetTime() return Now end
function time() return 1763500000 end
local timers = {}
C_Timer = { After = function(delay, fn) timers[#timers + 1] = { at = Now + delay, fn = fn } end }
function Advance(seconds)
  Now = Now + (seconds or 0)
  while true do
    local best
    for i, t in ipairs(timers) do
      if t.at <= Now + 1e-9 and (not best or t.at < timers[best].at) then best = i end
    end
    if not best then return end
    table.remove(timers, best).fn()
  end
end

-- Frames: named ones are globals, Show/Hide/IsShown work, HookScript runs after what's there, and the
-- keyboard focus is one frame at a time.
local create = CreateFrame
local function hookScript(self, name, fn)
  local old = self.scripts[name]
  self.scripts[name] = old and function(...) old(...); return fn(...) end or fn
end
function CreateFrame(kind, name, ...)
  local f = create(kind, name, ...)
  if name then _G[name] = f end
  f.Show = function(self) self.shown = true end
  f.Hide = function(self)
    local was = self.shown
    self.shown = false
    if was and self.scripts.OnHide then self.scripts.OnHide(self) end
  end
  f.IsShown = function(self) return self.shown == true end
  f.HookScript = hookScript
  f.SetFocus = function(self) Focus = self end
  f.ClearFocus = function(self)
    if Focus ~= self then return end
    Focus = nil
    if self.scripts.OnEditFocusLost then self.scripts.OnEditFocusLost(self) end -- as WoW's edit boxes do
  end
  f.HasFocus = function(self) return Focus == self end
  if kind == "EditBox" then
    f.SetText = function(self, t)
      self.text = t
      if self.scripts.OnTextChanged then self.scripts.OnTextChanged(self, false) end
    end
  end
  return f
end

-- Chat boxes as WoW has them: text, chat type attributes, the frame they belong to.
NUM_CHAT_WINDOWS = 10
function ChatBox(name)
  local eb = { name = name, text = "", attrs = { chatType = "SAY", stickyType = "SAY" }, scripts = {},
    chatFrame = { shown = true, IsShown = function(self) return self.shown end } }
  function eb:GetName() return self.name end
  function eb:GetText() return self.text end
  function eb:SetText(t)
    self.text = t
    if self.scripts.OnTextChanged then self.scripts.OnTextChanged(self, false) end
  end
  function eb:GetAttribute(k) return self.attrs[k] end
  function eb:SetAttribute(k, v) self.attrs[k] = v end
  eb.HookScript = hookScript
  function eb:SetFocus() Focus = self end
  function eb:ClearFocus()
    if Focus ~= self then return end
    Focus = nil
    if self.scripts.OnEditFocusLost then self.scripts.OnEditFocusLost(self) end
  end
  function eb:HasFocus() return Focus == self end
  function eb:SetCursorPosition(n) self.cursor = n end
  _G[name] = eb
  return eb
end
ChatBox("ChatFrame1EditBox")
ChatBox("ChatFrame2EditBox")

ActiveBox = nil
function ChatEdit_GetActiveWindow() return ActiveBox end
function ChatEdit_ActivateChat(eb) ActiveBox = eb; eb:SetFocus() end
function ChatFrame_OpenChat(text, chatFrame) ChatEdit_ActivateChat(ChatFrame1EditBox); ChatFrame1EditBox:SetText(text) end
function ChatEdit_OnEscapePressed(eb) eb:SetText(""); eb:ClearFocus(); ActiveBox = nil end
function ChatEdit_DeactivateChat(eb) eb:ClearFocus(); if ActiveBox == eb then ActiveBox = nil end end
function ChatEdit_UpdateHeader(eb) eb.header = tostring(eb:GetAttribute("chatType")) .. " " .. tostring(eb:GetAttribute("tellTarget")) end
function GetCurrentKeyBoardFocus() return Focus end
function hooksecurefunc(t, name, fn)
  if type(t) == "string" then t, name, fn = _G, t, name end
  local old = t[name]
  t[name] = function(...) local r = old(...); fn(...); return r end
end
function IsControlKeyDown() return false end -- already released by the time the box handles the key
function IsAltKeyDown() return false end
function IsShiftKeyDown() return false end

-- Key bindings: a key the client doesn't know (UnknownKeys) is accepted and never bound.
Bindings, UnknownKeys = {}, {}
InCombat = false
function InCombatLockdown() return InCombat end
function SetOverrideBindingClick(owner, priority, key, button, mouse)
  if InCombat then error("can't change bindings in combat") end
  if not UnknownKeys[key:match("[^%-]+$")] then Bindings[key] = "CLICK " .. button .. ":" .. mouse end
end
function ClearOverrideBindings() Bindings = {} end
function GetBindingAction(key) return Bindings[key] or "" end

-- The keyboard. A focused edit box gets keys (bindings don't fire then); otherwise bindings do.
local function down(f, key) if f.scripts.OnKeyDown then f.scripts.OnKeyDown(f, key) end end
local function up(f, key) if f and f.scripts.OnKeyUp then f.scripts.OnKeyUp(f, key) end end

-- The app's chord, Ctrl+Alt+Shift+key. seeModifiers = false: a box that misses the modifiers.
function Chord(key, seeModifiers)
  key = key or "F7"
  local f = Focus
  if f then
    if seeModifiers ~= false then down(f, "LCTRL"); down(f, "LALT"); down(f, "LSHIFT") end
    down(f, key)
  else
    local action = Bindings["ALT-CTRL-SHIFT-" .. key]
    local button = action and _G[action:match("^CLICK (.-):")]
    if button then button.scripts.OnClick(button, "LeftButton", true) end
  end
  for _, k in ipairs({ key, "LSHIFT", "LALT", "LCTRL" }) do up(Focus, k) end
end

-- Ctrl+V: inserted at the end of the focused box's text; nowhere without a focused box.
function Paste(text) if Focus then Focus:SetText(Focus:GetText() .. text) end end

-- Enter: opens chat when nothing has the keyboard; in a chat box sends (a slash command runs instead)
-- and closes it, its chat type back to the sticky one; in another box, that box's handler.
Slashed = {}
function Enter()
  local f = Focus
  if not f then ChatFrame_OpenChat(""); return end
  if not rawget(f, "attrs") then f.scripts.OnEnterPressed(f); return end -- not a chat box: the confirm box
  local text = f:GetText()
  local cmd, rest = text:match("^(/%S+)%s*(.*)$")
  if cmd == "/yap" then SlashCmdList.YAPOMATIC(rest)
  elseif cmd == "/yap+" then SlashCmdList.YAPOMATICAPPEND(rest)
  elseif cmd then Slashed[#Slashed + 1] = text
  elseif text:find("%S") then Sent[#Sent + 1] = { msg = text, chatType = f:GetAttribute("chatType"), dest = f:GetAttribute("tellTarget") } end
  f:SetText("")
  f:SetAttribute("chatType", f:GetAttribute("stickyType"))
  f:ClearFocus()
  if ActiveBox == f then ActiveBox = nil end
end

-- What the app does for each line, with its 60 ms gaps. how: "chord" (the open-chat key) or "enter"
-- (no key saved yet, as before 0.31.3).
function Deliver(lines, how)
  for _, line in ipairs(lines) do
    if how == "chord" then Chord() else Enter() end
    Advance(0.06)
    Paste(line); Advance(0.06)
    Enter(); Advance(0.06)
  end
end

-- The player typing in chat: opens it if needed, on that channel.
function Typing(text, chatType, tellTarget)
  if not Focus then ChatFrame_OpenChat("") end
  Focus:SetAttribute("chatType", chatType or "SAY")
  Focus:SetAttribute("tellTarget", tellTarget)
  Focus:SetText(text)
end
