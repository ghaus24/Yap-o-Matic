-- The open-chat key (OpenChat.lua): binding, setting what you were typing aside, and putting it back.
-- Run by app/tests (MoonSharp) on top of chat_stubs.lua; see that file for how keys and chat boxes behave.
local failures = {}
local function eq(actual, expected, what)
  if actual ~= expected then
    failures[#failures + 1] = what .. ": expected [" .. tostring(expected) .. "] got [" .. tostring(actual) .. "]"
  end
end
local function last() return Sent[#Sent] end
local function said(text) for _, m in ipairs(Said) do if m:find(text, 1, true) then return true end end return false end
local chat, chat2 = ChatFrame1EditBox, ChatFrame2EditBox
local function closeAll() if Focus then Focus:ClearFocus() end ActiveBox = nil; chat:SetText(""); chat2:SetText("") end
local KEY = "ALT-CTRL-SHIFT-F7"

Fire("ADDON_LOADED", "YapOMatic")
YapOMaticDB.default = "last"
YapOMaticDB.openKeyWorks = KEY -- left by a test build of 0.31.0
Fire("PLAYER_LOGIN")
eq(YapOMaticDB.openKey, KEY, "login binds Ctrl+Alt+Shift+F7 and says so in the saved data")
eq(YapOMaticDB.openKeyAt, 1763500000, "with the time")
eq(Bindings[KEY], "CLICK YapOMaticOpenChat:LeftButton", "bound to the addon's button")
eq(YapOMaticDB.openKeyWorks, nil, "the test build's openKeyWorks is cleared")
eq(said("type /reload once"), true, "first load: asks for a /reload so the app sees the key")

-- Chat closed: the key opens it and the dictation goes out as before; chat is closed afterwards.
Deliver({ "/yap Guild, hello all" }, "chord")
eq(last().msg, "hello all", "closed chat: sent"); eq(last().chatType, "GUILD", "closed chat: to guild")
eq(ActiveBox, nil, "closed chat: closed again")

-- Open with half a whisper typed: the whisper isn't sent, the dictation is, and the whisper comes back.
Typing("brb, one sec", "WHISPER", "Jaina Proudmoore")
local before = #Sent
Deliver({ "/yap Guild, pulling now" }, "chord")
eq(#Sent, before + 1, "half-typed: one message only")
eq(last().msg, "pulling now", "half-typed: the dictation is sent"); eq(last().chatType, "GUILD", "half-typed: to guild")
eq(chat:GetText(), "brb, one sec", "half-typed: the text is back")
eq(Focus, chat, "half-typed: chat has the keyboard again")
eq(chat:GetAttribute("chatType"), "WHISPER", "half-typed: still a whisper")
eq(chat:GetAttribute("tellTarget"), "Jaina Proudmoore", "half-typed: to the same player")
eq(chat.header, "WHISPER Jaina Proudmoore", "half-typed: the header shows it")
eq(chat.cursor, #"brb, one sec", "half-typed: cursor at the end")
Enter()
eq(last().msg, "brb, one sec", "the player sends it after all"); eq(last().chatType, "WHISPER", "as a whisper")

-- Open and empty: nothing to set aside, and nothing is put back.
Typing("")
Deliver({ "/yap Party, inc" }, "chord")
eq(last().msg, "inc", "open empty: sent")
eq(ActiveBox, nil, "open empty: chat closed afterwards")

-- Open without the keyboard (IM-style chat): the binding fires; text set aside, box given the keyboard.
Typing("lf tank", "SAY")
Focus = nil
Deliver({ "/yap Guild, anyone?" }, "chord")
eq(last().msg, "anyone?", "open unfocused: sent")
eq(chat:GetText(), "lf tank", "open unfocused: text back")
closeAll()

-- A long dictation: the parts go out one Enter at a time and the text waits for the last one (0.30.0:
-- one message auto-sent, the rest in the confirm box). The box doesn't take the keyboard, so the text comes
-- straight back and you carry on typing.
Typing("half typed", "SAY") -- then 299 characters in two lines from the app, two messages
before = #Sent
Chord(); Advance(0.06); Paste("/yap+ " .. string.rep("word ", 48):sub(1, -2)); Advance(0.06); Enter(); Advance(0.06)
eq(chat:GetText(), "", "long: not put back between the app's lines")
Chord(); Advance(0.06)
eq(chat:GetText(), "", "long: the next line goes into an empty box")
Paste("/yap " .. string.rep("word ", 12):sub(1, -2)); Advance(0.06); Enter(); Advance(0.06)
eq(#Sent, before + 1, "long: one message sent")
eq(YapOMaticConfirm:IsShown(), true, "long: the rest waits in the confirm box")
eq(chat:GetText(), "half typed", "long: the text is back while the box waits")
eq(Focus, chat, "long: chat has the keyboard, not the box")
closeAll()
-- Your Enter with nothing typed: the box takes the keyboard (chat closes again), and Enter then sends it.
Enter(); Advance(0)
eq(Focus, ConfirmBox, "long: Enter hands the box the keyboard")
eq(ActiveBox, nil, "long: chat closed again")
Enter(); Advance(0)
eq(#Sent, before + 2, "long: the next Enter sends the rest")
eq(YapOMaticConfirm:IsShown(), false, "long: confirm box done")
closeAll()

-- Confirm mode: the text comes straight back, and Esc discards the dictation.
SlashCmdList.YAPOMATICCONFIG("mode confirm")
Typing("wait for me", "PARTY")
before = #Sent
Deliver({ "/yap Guild, on my way" }, "chord")
eq(YapOMaticConfirm:IsShown(), true, "confirm: box shown")
eq(chat:GetText(), "wait for me", "confirm: text back at once")
eq(chat:GetAttribute("chatType"), "PARTY", "confirm: on its channel")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox); Advance(0)
eq(#Sent, before, "confirm: nothing sent")
closeAll()
SlashCmdList.YAPOMATICCONFIG("mode auto")

-- The app falling back to a plain Enter (no open-chat key) while a box waits: that Enter opens chat, the box
-- takes the keyboard as for yours, and the line pasted into it moves to chat, where the app's Enter runs it.
SlashCmdList.YAPOMATICCONFIG("mode confirm")
Deliver({ "/yap Guild, waiting" }, "chord")
before = #Sent
Deliver({ "/yap Guild, behind it" }, "enter")
eq(#Sent, before, "plain Enter: nothing sent")
eq(ConfirmBox:GetText(), "waiting", "plain Enter: the waiting message is untouched")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(last().msg, "waiting", "plain Enter: the first goes first")
eq(ConfirmBox:GetText(), "behind it", "plain Enter: the dictation waits behind it")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
closeAll()
SlashCmdList.YAPOMATICCONFIG("mode auto")

-- The key while the confirm box has the keyboard: chat takes it, so the app's Enter can't send the box.
SlashCmdList.YAPOMATICCONFIG("mode confirm")
Deliver({ "/yap Guild, first" }, "chord")
eq(Focus, nil, "confirm box waits without the keyboard")
Enter(); Advance(0)
eq(Focus, ConfirmBox, "confirm box has the keyboard after Enter")
before = #Sent
Chord(); Advance(0.06)
eq(Focus, chat, "the key moves the keyboard to chat")
eq(#Sent, before, "nothing sent from the confirm box")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
closeAll()
SlashCmdList.YAPOMATICCONFIG("mode auto")

-- The app's send and drop keys (the talk key once, or twice) work on the confirm box wherever the keyboard is.
SlashCmdList.YAPOMATICCONFIG("mode confirm")
eq(Bindings["ALT-CTRL-SHIFT-F8"], "CLICK YapOMaticSend:LeftButton", "send key bound")
eq(Bindings["ALT-CTRL-SHIFT-F9"], "CLICK YapOMaticDrop:LeftButton", "drop key bound")
Deliver({ "/yap Guild, send me" }, "chord")
eq(Focus, nil, "send key: the box waits without the keyboard")
Chord("F8")
eq(last().msg, "send me", "send key in the box sends it")
eq(YapOMaticConfirm:IsShown(), false, "send key: the box closes")
Deliver({ "/yap Guild, from the binding" }, "chord")
ConfirmBox:ClearFocus()
Chord("F8")
eq(last().msg, "from the binding", "send key with no text box focused: the binding sends it")
Deliver({ "/yap Guild, while typing" }, "chord")
ChatEdit_ActivateChat(chat) -- the player clicks into chat while the box waits
Typing("half a thought", "SAY")
Chord("F8")
eq(last().msg, "while typing", "send key while typing in chat sends the box")
eq(chat:GetText(), "half a thought", "send key in chat: the chat text stays")
eq(Focus, chat, "send key in chat: chat keeps the keyboard")
closeAll()
Deliver({ "/yap Guild, from another box" }, "chord")
local search = CreateFrame("EditBox", "SomeAddonSearchBox")
search.GetAttribute = function() return nil end -- not a chat box
search:SetFocus() -- the player clicks into another addon's text box while the box waits
YapOMaticOpenChatOwner.scripts.OnUpdate(YapOMaticOpenChatOwner) -- the next frame picks it up
Chord("F8")
eq(last().msg, "from another box", "send key in another addon's text box sends the box")
eq(Focus, search, "send key in another box: that box keeps the keyboard")
search:ClearFocus()
Deliver({ "/yap Guild, never mind this" }, "chord")
before = #Sent
Chord("F9")
eq(#Sent, before, "drop key sends nothing")
eq(YapOMaticConfirm:IsShown(), false, "drop key closes the box")
before = #Sent
Chord("F8")
eq(#Sent, before, "send key with no box does nothing")
closeAll()
SlashCmdList.YAPOMATICCONFIG("mode auto")

-- Another addon's whisper window (EnhanceQoL's): its box isn't a chat box, key bindings don't fire in it,
-- and its Enter whispers whatever is in it. The key hands chat the keyboard, the dictation goes where it
-- says, and the window gets the keyboard back with its text (2026-12-05: "/yap Say, ..." was whispered).
local whispered = {}
local im = CreateFrame("EditBox", "SomeAddonWhisperInput")
im.GetAttribute = function() return nil end
im.SetText = function(self, t) self.text = t; if self.scripts.OnTextChanged then self.scripts.OnTextChanged(self, true) end end
im.scripts.OnEnterPressed = function(self) whispered[#whispered + 1] = self:GetText(); self:SetText(""); self:ClearFocus() end
im:Show()
im:SetFocus()
im:SetText("see you at")
YapOMaticOpenChatOwner.scripts.OnUpdate(YapOMaticOpenChatOwner)
before = #Sent
Deliver({ "/yap Say, hello there" }, "chord")
eq(#whispered, 0, "whisper window: nothing whispered")
eq(#Sent, before + 1, "whisper window: the dictation is sent")
eq(last().msg, "hello there", "whisper window: as said"); eq(last().chatType, "SAY", "whisper window: to say")
eq(im:GetText(), "see you at", "whisper window: its text kept")
eq(Focus, im, "whisper window: gets the keyboard back")
-- The key missed (its modifiers lost): the pasted line is taken out of the window and run from chat.
before = #Sent
Chord("F7", false); Advance(0.06)
Paste("/yap Party, net"); Advance(0.06)
eq(im:GetText(), "see you at", "whisper window net: the line taken out")
Enter(); Advance(0.06)
eq(#whispered, 0, "whisper window net: nothing whispered")
eq(last().msg, "net", "whisper window net: the dictation is sent"); eq(last().chatType, "PARTY", "whisper window net: to party")
eq(Focus, im, "whisper window net: keyboard back")
-- The player's own text in it is theirs to send.
Enter()
eq(whispered[1], "see you at", "whisper window: the player's Enter still whispers")
closeAll()

-- A box that missed the chord's modifiers: the "/yap" pasted into the text is caught and split off.
Typing("brb", "SAY")
before = #Sent
Chord("F7", false); Advance(0.06)
eq(chat:GetText(), "brb", "modifiers missed: nothing set aside by the key")
Paste("/yap Guild, safety net"); Advance(0.06)
eq(chat:GetText(), "/yap Guild, safety net", "the pasted line is split off")
Enter(); Advance(0.06)
eq(#Sent, before + 1, "safety net: one message"); eq(last().msg, "safety net", "safety net: the dictation")
eq(chat:GetText(), "brb", "safety net: text back")
closeAll()
-- Typing "/yap" by hand isn't a paste.
Typing("see /ya", "SAY")
chat:SetText("see /yap "); Advance(0)
eq(chat:GetText(), "see /yap ", "typing letter by letter is left alone")
closeAll()

-- A spoken slash command is typed as is ("/dance"): no /yap, so the text comes back after a short wait.
Typing("gg", "SAY")
Deliver({ "/dance" }, "chord")
eq(Slashed[#Slashed], "/dance", "slash command typed")
eq(chat:GetText(), "", "slash command: not back at once")
Advance(3)
eq(chat:GetText(), "gg", "slash command: back after the wait")
closeAll()
-- Typed something new in the meantime: kept, and the old text is shown in chat, not lost.
Typing("old", "SAY")
Deliver({ "/dance" }, "chord")
Typing("new", "SAY")
Advance(3)
eq(chat:GetText(), "new", "new text kept")
eq(said("What you were typing before the dictation: old"), true, "old text shown in chat")
closeAll()

-- A whisper window that closed since: the text goes back into the main chat box, still a whisper.
chat2.chatFrame.shown = true
ChatEdit_ActivateChat(chat2)
Typing("are you there", "WHISPER", "Thrall Earthen")
Chord(); Advance(0.06); Paste("/yap Guild, back"); Advance(0.06)
eq(chat2:GetText(), "/yap Guild, back", "whisper window: emptied for the line")
chat2.chatFrame.shown = false
Enter(); Advance(0.06)
eq(chat:GetText(), "are you there", "closed whisper window: text in the main box")
eq(chat:GetAttribute("tellTarget"), "Thrall Earthen", "closed whisper window: same player")
closeAll()

-- Boxes made later (whisper windows) are listened on once activated.
local late = ChatBox("ChatFrame11EditBox")
ChatEdit_ActivateChat(late)
Typing("later box", "WHISPER", "Rexxar Beastly")
Deliver({ "/yap Guild, late" }, "chord")
eq(last().msg, "late", "late box: sent")
eq(late:GetText(), "later box", "late box: text back")
closeAll()

-- Until the app has read the key (the first session after the addon loads) it presses Enter, as before.
Deliver({ "/yap Guild, plain enter" }, "enter")
eq(last().msg, "plain enter", "enter path: sent")
closeAll()

-- A key the client won't take: nothing bound, /yom openkey says why, and the app keeps to Enter.
UnknownKeys.F7 = true
SlashCmdList.YAPOMATICCONFIG("openkey auto")
eq(YapOMaticDB.openKey, nil, "F7 not taken: no key in the saved data")
eq(Bindings[KEY], nil, "F7 not taken: nothing bound")
eq(said("Ctrl+Alt+Shift+F7 wasn't taken"), true, "/yom openkey says why")
eq(said("Type /reload so the app sees the change."), true, "and that the app needs a /reload")
UnknownKeys.F7 = nil
SlashCmdList.YAPOMATICCONFIG("openkey off")
eq(YapOMaticDB.openKey, nil, "off: nothing in the saved data")
eq(Bindings[KEY], nil, "off: nothing bound")
eq(Bindings["ALT-CTRL-SHIFT-F8"], "CLICK YapOMaticSend:LeftButton", "off: the send key is still bound")
SlashCmdList.YAPOMATICCONFIG("openkey auto")
eq(YapOMaticDB.openKey, KEY, "auto: F7 again")
eq(YapOMaticDB.openKeyChoice, nil, "auto is the default, not saved")
-- "low" picked F7 over F22 before 0.31.5: it still works, as the default, and a saved "low" is cleared.
SlashCmdList.YAPOMATICCONFIG("openkey off")
SlashCmdList.YAPOMATICCONFIG("openkey low")
eq(YapOMaticDB.openKey, KEY, "low: F7"); eq(YapOMaticDB.openKeyChoice, nil, "low: not saved")
YapOMaticDB.openKeyChoice = "low"
SlashCmdList.YAPOMATICCONFIG("openkey auto")
eq(YapOMaticDB.openKeyChoice, nil, "a saved low is cleared")
-- /yom openkey asks WoW, not what it bound at login: something may have taken the key since.
Bindings[KEY] = "TOGGLEFRIENDNAMEPLATES"
SlashCmdList.YAPOMATICCONFIG("openkey")
eq(said("but WoW now has it bound to TOGGLEFRIENDNAMEPLATES"), true, "/yom openkey sees the key taken")
SlashCmdList.YAPOMATICCONFIG("openkey auto")
eq(Bindings[KEY], "CLICK YapOMaticOpenChat:LeftButton", "auto binds it again")

-- In combat the binding waits for the fight to end.
InCombat = true
SlashCmdList.YAPOMATICCONFIG("openkey off")
eq(YapOMaticDB.openKey, KEY, "in combat: unchanged")
eq(said("waiting for the end of combat"), true, "in combat: says it waits")
InCombat = false
Fire("PLAYER_REGEN_ENABLED")
eq(YapOMaticDB.openKey, nil, "after combat: off")
SlashCmdList.YAPOMATICCONFIG("openkey auto")

-- /yom reset starts the saved data over; logout writes the key again.
SlashCmdList.YAPOMATICCONFIG("reset")
eq(YapOMaticDB.openKey, nil, "reset clears it")
Fire("PLAYER_LOGOUT")
eq(YapOMaticDB.openKey, KEY, "logout writes it again")

-- Chat debug says what happened.
SlashCmdList.YAPOMATICCONFIG("debug on")
Typing("typing", "SAY")
Deliver({ "/yap Guild, debug" }, "chord")
eq(said("open-chat key: set aside \"typing\""), true, "debug: set aside")
eq(said("open-chat key: put back \"typing\""), true, "debug: put back")
SlashCmdList.YAPOMATICCONFIG("debug off")
closeAll()

if #failures > 0 then error(table.concat(failures, "\n"), 0) end
return "ok"
