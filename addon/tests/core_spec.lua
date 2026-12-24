-- Drives Core.lua with stubbed WoW API. Run by app/tests (MoonSharp) after loading Parse.lua and Core.lua
-- into `ns`; the stubs below are installed as globals before Core.lua loads (see WowStubs).
local failures = {}
local function eq(actual, expected, what)
  if actual ~= expected then
    failures[#failures + 1] = what .. ": expected [" .. tostring(expected) .. "] got [" .. tostring(actual) .. "]"
  end
end

local function dict(text) SlashCmdList.YAPOMATIC(text) end
local function last() return Sent[#Sent] end

Fire("ADDON_LOADED", "YapOMatic")
eq(YapOMaticDB.default, "none", "new installs require a channel word")
YapOMaticDB.default = "last" -- most tests below rely on reusing the last channel

-- Until the app has sent a dictation, the settings page says the addon needs it (docs/adr/0002, rule 5).
ns.OpenOptions()
eq(Category.panel.needsApp, true, "needs-the-app box before any dictation")
eq(Category.panel.appText:GetText():find("yapomatic.com", 1, true) ~= nil, true, "needs-the-app box gives the website")
SlashCmdList.YAPOMATIC("") -- the player typing /yap on its own opens the settings: not the app
eq(YapOMaticDB.heardFromApp, nil, "a bare /yap isn't the app")

-- Auto mode: channel words route the message.
dict("Guild, anyone up for keys?")
eq(last().msg, "anyone up for keys?", "guild msg"); eq(last().chatType, "GUILD", "guild type")
eq(YapOMaticDB.heardFromApp, true, "a dictation is remembered as the app")
Category.panel.OnRefresh()
eq(Category.panel.needsApp, false, "needs-the-app box gone once the app has sent one")

dict("Trade, WTS Arcanite Bar")
eq(last().chatType, "CHANNEL", "trade type"); eq(last().dest, 2, "trade channel id")

-- No channel word: last target is reused.
dict("Still selling")
eq(last().chatType, "CHANNEL", "last reused"); eq(last().msg, "Still selling", "last msg")

-- Reply needs a whisper first.
local before = #Sent
dict("Reply, sure")
eq(#Sent, before, "reply without whisper sends nothing")
Fire("CHAT_MSG_WHISPER", "hey", "Jaina-Forever")
dict("Reply, sure thing")
eq(last().chatType, "WHISPER", "reply type"); eq(last().dest, "Jaina-Forever", "reply dest")
-- A Battle.net whisper is answered over Battle.net, as /r does (arg 13 is the sender's account id).
Fire("CHAT_MSG_BN_WHISPER", "yo", "|Kq7|k", "", "", "", "", 0, 0, "", 0, 0, "", 7)
dict("Reply, on my way")
eq(last().chatType, "BN_WHISPER", "bn reply type"); eq(last().dest, 7, "bn reply dest")
dict("Still coming")
eq(last().chatType, "BN_WHISPER", "bn reply reused without a channel word")
Fire("CHAT_MSG_WHISPER", "hey", "Jaina-Forever")
dict("Reply, sure thing")
eq(last().chatType, "WHISPER", "character whisper after bn"); eq(last().dest, "Jaina-Forever", "reply dest after bn")

-- Existing installs keep their saved fallback.
local saved = YapOMaticDB
YapOMaticDB = { default = "last" }
Fire("ADDON_LOADED", "YapOMatic")
eq(YapOMaticDB.default, "last", "saved Last is kept")
YapOMaticDB = saved
Fire("ADDON_LOADED", "YapOMatic")
-- The old "lowercase the first letter" checkbox becomes that case choice.
YapOMaticDB = { lowerFirst = true }
Fire("ADDON_LOADED", "YapOMatic")
eq(YapOMaticDB.case, "first", "lowerFirst on becomes case first"); eq(YapOMaticDB.lowerFirst, nil, "lowerFirst removed")
YapOMaticDB = { lowerFirst = false }
Fire("ADDON_LOADED", "YapOMatic")
eq(YapOMaticDB.case, "normal", "lowerFirst off becomes case normal")
YapOMaticDB = saved
Fire("ADDON_LOADED", "YapOMatic")

-- None: a message without a channel word isn't sent, and chat says what was heard.
SlashCmdList.YAPOMATICCONFIG("default none")
before = #Sent
dict("Hello there")
eq(#Sent, before, "none: nothing sent without a channel word")
eq(Said[#Said]:find("Hello there", 1, true) ~= nil, true, "none: heard text shown")
dict("Gild anyone around")
eq(last().chatType, "GUILD", "none: misheard channel word")
SlashCmdList.YAPOMATICCONFIG("default last")

-- Names: whisper targets and message text match known players (guild roster stub).
dict("Whisper Thral, hi")
eq(last().dest, "Thrall Earthen", "whisper by first name finds full name")
dict("Whisper Girthquake Termor. How you doing?")
eq(last().dest, "Girthquake Tremor", "misheard surname matched"); eq(last().msg, "How you doing?", "surname not in message")
dict("Whisper earthquake tremor. This is a test.")
eq(last().dest, "Girthquake Tremor", "battle.net friend matched"); eq(last().msg, "This is a test", "battle.net msg")
SlashCmdList.YAPOMATICCONFIG("names")
local listed = false
for _, m in ipairs(Said) do if m:find("Girthquake Tremor  (battle.net)", 1, true) then listed = true end end
eq(listed, true, "/yom names lists sources")
-- Your own names list and nicknames.
YapOMaticDB.names = { "Valeera Sanguinar" }
dict("Whisper Valera Sanguiner, hi")
eq(last().dest, "Valeera Sanguinar", "your list matched")
dict("WhisperValeraSanguiner, hi")
eq(last().dest, "Valeera Sanguinar", "whisper run into the name: split, then matched")
YapOMaticDB.nicknames = { girth = "Girthquake Tremor", ["big v"] = "Valeera Sanguinar" }
dict("Whisper Girth, hi there")
eq(last().dest, "Girthquake Tremor", "nickname"); eq(last().msg, "hi there", "nickname msg")
dict("Whisper big V, hi")
eq(last().dest, "Valeera Sanguinar", "two-word nickname")
YapOMaticDB.case = "all"
dict("Whisper Girth, tell Valera LFM")
eq(last().dest, "Girthquake Tremor", "all lowercase: whisper target keeps its case")
eq(last().msg, "tell valeera LFM", "all lowercase: name fixed first, slang kept")
YapOMaticDB.case = "normal"
YapOMaticDB.fixNames = false
dict("Whisper Girth, hi")
eq(last().dest, "Girthquake Tremor", "nickname works with name fixing off")
YapOMaticDB.fixNames = true
YapOMaticDB.names, YapOMaticDB.nicknames = {}, {}

-- Names as close as each other: the box asks who it's for, and a spoken number picks.
before = #Sent
dict("Whisper Girthquake, hi")
eq(#Sent, before, "two Girthquakes: not sent yet")
eq(ConfirmBox.text, "hi", "tie: the message waits in the box")
dict("Party, pulling now")
eq(#Sent, before, "a message dictated meanwhile waits its turn")
dict("Hm")
eq(#Sent, before, "a few words with no channel word aren't sent while it asks")
eq(Said[#Said]:find("Didn't catch a number", 1, true) ~= nil, true, "and it says it wanted a number")
dict("Number 5.")
eq(Said[#Said]:find("no 5", 1, true) ~= nil, true, "a number past the list")
dict("Too.")
eq(Sent[before + 1] and Sent[before + 1].dest, "Girthquake Stone", "\"too\" picks the second")
eq(Sent[before + 1] and Sent[before + 1].msg, "hi", "picked: the message")
eq(Sent[before + 2] and Sent[before + 2].chatType, "PARTY", "then the one that waited goes by itself")
before = #Sent
dict("Whisper Girthquake, hi")
eq(ns.HelpLine(), "Say a number  ·  \"cancel\" drops", "help line: asking says to name a number")
ns.ConfirmKey(true)
eq(#Sent, before, "the talk key doesn't send while it asks")
eq(Said[#Said]:find("say a number", 1, true) ~= nil, true, "it says to say a number")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(last().dest, "Girthquake Tremor", "Enter picks the first")
before = #Sent
dict("Whisper Girthquake, hi")
dict("Cancel")
eq(#Sent, before, "\"cancel\" drops it")
dict("Guild, Rexar is on")
eq(last().msg, "Rexxar is on", "name in message fixed")
-- Speakers in listed channels become known; others don't.
Fire("CHAT_MSG_CHANNEL", "wts", "Gromash Ironhand", "", "2. Trade - City", "", "", 0, 2, "Trade - City")
Fire("CHAT_MSG_CHANNEL", "hi", "Valeera Sanguinar", "", "5. Secret", "", "", 0, 5, "Secret")
dict("Whisper Gromish, still selling?")
eq(last().dest, "Gromash Ironhand", "trade speaker learned")
before = #Sent
dict("Whisper Valera, hi")
eq(#Sent, before, "unlisted channel speaker not learned, so the name is unknown: not sent")
eq(Said[#Said]:find("Nobody you know sounds like \"Valera\"", 1, true) ~= nil, true, "unknown name: says so, nothing offered")
YapOMaticDB.askUnsureNames = false
dict("Whisper Valera, hi")
eq(last().dest, "Valera", "unsure names not checked: sent to the name as heard")
YapOMaticDB.askUnsureNames = true
-- Players who just interacted with us are known, ahead of the guild, whatever learnFrom says.
Fire("PARTY_INVITE_REQUEST", "Mordecai Vex")
Fire("DUEL_REQUESTED", "Brannoc Hale")
Fire("GUILD_INVITE_REQUEST", "Selwyn Dusk", "Some Guild")
Fire("TRADE_REQUEST", "Orrin Pike")
local known, knownFrom = ns.KnownNames()
local function pos(name) for i, n in ipairs(known) do if n == name then return i end end end
eq(knownFrom["Mordecai Vex"], "invite", "party inviter known")
eq(knownFrom["Brannoc Hale"], "duel", "duel challenger known")
eq(knownFrom["Selwyn Dusk"], "guild invite", "guild inviter known")
eq(knownFrom["Orrin Pike"], "trade", "trade partner known")
eq(pos("Mordecai Vex") < pos("Thrall Earthen"), true, "interactions rank above the guild")
YapOMaticDB.names = { "Orrin PIKE" }
known, knownFrom = ns.KnownNames()
local pikes = 0
for _, n in ipairs(known) do if n:lower() == "orrin pike" then pikes = pikes + 1 end end
eq(pikes, 1, "a name in two capitalizations is known once")
YapOMaticDB.names = {}
known, knownFrom = ns.KnownNames()
SlashCmdList.YAPOMATICCONFIG("names")
local function said(text) for _, m in ipairs(Said) do if m:find(text, 1, true) then return true end end return false end
eq(said("PARTY_INVITE_REQUEST: 1 seen, last Mordecai Vex"), true, "/yom names reports interaction events")
dict("Whisper Mordekai, sure")
eq(last().dest, "Mordecai Vex", "whisper to party inviter resolved")
-- Someone who leaves the group stays known.
local members = { "Hadria", "Kael" }
local surnames = { Hadria = "Stormcall", Kael = "Ashveil" }
GetNumGroupMembers = function() return #members end
UnitName = function(unit) local n = members[tonumber(unit:match("%d+") or 0)]; if n then return n, surnames[n] end end
Fire("GROUP_ROSTER_UPDATE")
members = { "Kael" }
Fire("GROUP_ROSTER_UPDATE")
known, knownFrom = ns.KnownNames()
eq(knownFrom["Hadria Stormcall"], "left group", "member who left known")
eq(knownFrom["Kael Ashveil"], "group", "member still in group")
-- A busy Trade chat can't push out someone who whispered you: they're kept apart (100 speakers, 50 contacts).
Fire("CHAT_MSG_WHISPER", "psst", "Tamsin Harrow")
for i = 1, 150 do
  Fire("CHAT_MSG_CHANNEL", "wts", "Seller" .. i .. " Busy", "", "2. Trade - City", "", "", 0, 2, "Trade - City")
end
known, knownFrom = ns.KnownNames()
eq(knownFrom["Tamsin Harrow"], "whisper", "a whisperer stays known after 150 Trade speakers")
eq(knownFrom["Seller150 Busy"], "channel", "the latest Trade speaker is known")
eq(knownFrom["Seller50 Busy"], nil, "the oldest Trade speakers made room (100 kept)")
eq(knownFrom["Seller51 Busy"], "channel", "the 100th latest is kept")
Fire("CHAT_MSG_CHANNEL", "wts", "Gromash Ironhand", "", "2. Trade - City", "", "", 0, 2, "Trade - City") -- later tests whisper him
GetNumGroupMembers = function() return 0 end
UnitName = function() return nil end
-- Logout saves friends and guild for the app; stale group and chat names aren't saved.
Fire("PLAYER_LOGOUT")
local function has(list, name) for _, n in ipairs(list or {}) do if n == name then return true end end return false end
eq(has(YapOMaticKnown.guild, "Thrall Earthen"), true, "export: guild")
eq(has(YapOMaticKnown.friends, "Girthquake Tremor"), true, "export: battle.net friend")
eq(YapOMaticKnown.chat, nil, "export: no chat speakers")
eq(YapOMaticKnown.close, nil, "export: no group or target")
-- Off: sent as heard.
YapOMaticDB.fixNames = false
dict("Whisper Thral, hi")
eq(last().dest, "Thral", "fixNames off")
YapOMaticDB.fixNames = true

-- Not in the channel: error, nothing sent.
before = #Sent
dict("World, hello")
eq(#Sent, before, "unjoined channel sends nothing")

-- Not in a guild: said in chat, nothing sent.
InGuild = false
before = #Sent
dict("Guild, it's a lovely day")
eq(#Sent, before, "no guild sends nothing")
eq(Said[#Said]:find("not in a guild", 1, true) ~= nil, true, "no guild reported")
InGuild = true

-- Cancel.
before = #Sent
dict("Guild, this is wrong, never mind")
eq(#Sent, before, "cancel sends nothing")

-- /yap+ parts are joined.
SlashCmdList.YAPOMATICAPPEND("Party, first half")
dict("second half")
eq(last().msg, "first half second half", "joined parts"); eq(last().chatType, "PARTY", "joined type")

-- Long message on an unrestricted channel: still one sent now, the rest wait in the confirm box.
before = #Sent
dict("Guild, " .. string.rep("word ", 120))
eq(#Sent - before, 1, "long guild message sends one part")
eq(ns.HelpLine(), "Enter edits  ·  talk key sends  ·  twice drops  ·  1 more after this", "help line: how many parts follow")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(#Sent - before, 3, "each Enter sends the next guild part")
eq(last().chatType, "GUILD", "confirmed parts go to guild")

-- Long message on restricted channel: one sent now, rest waits in the confirm box.
before = #Sent
dict("Say, " .. string.rep("word ", 120))
eq(#Sent - before, 1, "restricted sends one part")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(#Sent - before, 2, "Enter sends next part")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
eq(#Sent - before, 2, "Esc drops the last part")

-- Confirm mode.
PopupShown = nil
SlashCmdList.YAPOMATICCONFIG("mode confirm")
eq(PopupShown, "YAPOMATIC_RELOAD_MODE", "/yom mode offers a reload")
PopupShown = nil
SlashCmdList.YAPOMATICCONFIG("mode confirm")
eq(PopupShown, nil, "no reload when the mode was already that")
before = #Sent
dict("Guild, check this first")
eq(#Sent, before, "confirm mode waits")
eq(ns.HelpLine(), "Enter edits  ·  talk key sends  ·  twice drops", "help line: which keys do what")
eq(ConfirmBox.text, "check this first", "confirm box text")
ConfirmBox.text = "check this first, edited"
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(last().msg, "check this first, edited", "confirm sends edited text")
-- The classic box works the same way.
YapOMaticDB.boxStyle = "classic"
dict("Guild, the old box")
eq(ConfirmBox.text, "the old box", "classic confirm box text")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(last().msg, "the old box", "classic confirm sends")
YapOMaticDB.boxStyle = "modern"
-- Placed where /yom move put it.
YapOMaticDB.place = { point = "TOPLEFT", x = 0.0289, y = -0.5951 }
dict("Guild, where I put it")
eq(ConfirmBox.text, "where I put it", "confirm box opens where it was placed")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
-- /yom move shows the box to drag; a dictation arriving meanwhile takes it over.
SlashCmdList.YAPOMATICCONFIG("move")
eq(ConfirmBox.text:find("Drag the HUD", 1, true) ~= nil, true, "/yom move shows the HUD to drag")
dict("Guild, in the middle of placing")
eq(ConfirmBox.text, "in the middle of placing", "a dictation takes the box from placing")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
YapOMaticDB.boxWidth = 640
dict("Guild, at the width I set")
eq(ConfirmBox.text, "at the width I set", "confirm box opens at the width set while placing")
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
YapOMaticDB.pickPlace = { point = "TOPLEFT", x = 0.1, y = -0.2 }
YapOMaticDB.pickWidth = 420
SlashCmdList.YAPOMATICCONFIG("move reset")
eq(YapOMaticDB.pickPlace, nil, "/yom move reset puts the list of names back under the box")
eq(YapOMaticDB.place, nil, "/yom move reset forgets the place")
eq(YapOMaticDB.boxWidth, nil, "/yom move reset forgets the width")
eq(YapOMaticDB.pickWidth, nil, "/yom move reset forgets the list's width")

-- Debug log: off by default; on, it notes what each dictation became and keeps sent edits.
eq(YapOMaticDebug, nil, "debug log off by default")
SlashCmdList.YAPOMATICCONFIG("fix")
SlashCmdList.YAPOMATICCONFIG("debug log on")
dict("Guild, check this toe")
ConfirmBox.text = "check this too"
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
local entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.heard, "Guild, check this toe", "log: heard")
eq(entry.prefix, "Guild,", "log: words before the message")
eq(entry.suffix, "", "log: no send words")
eq(entry.shown, "check this toe", "log: shown in the box")
eq(entry.sent, "check this too", "log: sent after the edit")
eq(entry.target, "GUILD", "log: target")
eq(entry.mode, "confirm", "log: mode")
dict("Guild, never mind this")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
eq(YapOMaticDebug.log[#YapOMaticDebug.log].result, "discarded", "log: discarded")
-- /yom fix: the box shows what was heard; Enter notes the correction and sends nothing.
before = #Sent
SlashCmdList.YAPOMATICCONFIG("fix")
eq(ConfirmBox.text, "Guild, never mind this", "fix box shows what was heard")
ConfirmBox.text = "Guild, never mind that"
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(#Sent, before, "fix sends nothing")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].fix, "Guild, never mind that", "fix noted")
SlashCmdList.YAPOMATICCONFIG("fix Guild, typed fix")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].fix, "Guild, typed fix", "fix with text")
SlashCmdList.YAPOMATICCONFIG("mode auto")
dict("Whisper Gromish, still selling? Send it")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.name, "Gromish -> Gromash Ironhand", "log: name fix noted")
eq(entry.prefix, "Whisper Gromish,", "log: whisper prefix")
eq(entry.suffix, "Send it", "log: send words kept")
eq(entry.sent, last().msg, "log: auto sent")
eq(entry.whisperWord, "Gromish,", "log: whisper word as heard")
eq(entry.candidates[1].name, "Gromash Ironhand", "log: closest candidate")
eq(entry.candidates[1].d, 1, "log: its distance")
eq(entry.candidates[1].from, "channel", "log: its source")
eq(#entry.candidates <= 5, true, "log: at most 5 candidates")
eq(entry.channel, "said", "log: channel word said")
eq(entry.known:find("guild %d+") ~= nil, true, "log: known names by source")
dict("Gild, Rexar is on")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.channel, "misheard: Gild -> guild", "log: misheard channel word")
eq(entry.fixes, "Rexar -> Rexxar", "log: name fixed in the message")
dict("Kuilt, anyone on?")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.channel, "misheard: Kuilt -> guild (by sound)", "log: channel word matched by sound")
dict("Whisper Girthquake, hi")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.ties ~= nil and entry.ties:find(" / ", 1, true) ~= nil, true, "log: tied names")
eq(entry.result, "asked who it's for", "log: a tie asks")
eq(entry.offered, "Girthquake Tremor / Girthquake Stone", "log: the names offered")
dict("one")
eq(entry.picked, "1: Girthquake Tremor", "log: the name picked")
eq(entry.sent, "hi", "log: sent once picked")
-- /yom debug test: a whisper is logged as meant for the target, with every name it was matched against.
local oldIsPlayer, oldUnitName = UnitIsPlayer, UnitName
UnitIsPlayer = function(unit) return unit == "target" end
UnitName = function(unit) if unit == "target" then return "Gromash", "Ironhand" end end
dict("Guild, no test yet")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].targetName, "Gromash Ironhand", "log: the target's name")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].meant, nil, "log: not meant for anyone without the test")
SlashCmdList.YAPOMATICCONFIG("debug test on")
dict("Whisper Gromish, test")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.meant, "Gromash Ironhand", "test: the whisper is meant for the target")
eq(entry.names ~= nil and #entry.names > 5, true, "test: the names it was matched against")
eq(entry.namesFrom ~= nil and #entry.namesFrom == #entry.names, true, "test: each with its source")
local gi
for i, n in ipairs(entry.names) do if n == "Gromash Ironhand" then gi = i end end
eq(gi ~= nil and entry.namesFrom[gi] or nil, "target", "test: the source lines up with its name (the target ranks first)")
dict("Guild, not a whisper")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].meant, nil, "test: only whispers are meant for someone")
SlashCmdList.YAPOMATICCONFIG("debug test off")
dict("Whisper Gromish, test")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].meant, nil, "test off: not meant for anyone")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].names, nil, "test off: no name list")
UnitIsPlayer, UnitName = oldIsPlayer, oldUnitName
for i = 1, 510 do dict("Guild, filler " .. i) end
eq(#YapOMaticDebug.log, 500, "debug log keeps the last 500")
SlashCmdList.YAPOMATICCONFIG("debug log off")
local count = #YapOMaticDebug.log
dict("Guild, not logged")
eq(#YapOMaticDebug.log, count, "debug log off logs nothing")
SlashCmdList.YAPOMATICCONFIG("debug log off")
eq(YapOMaticDB.debug, false, "debug log leaves chat debug alone")
SlashCmdList.YAPOMATICCONFIG("mode confirm")

-- "send it" forces send in confirm mode.
dict("Guild, urgent, send it")
eq(last().msg, "urgent,", "send it forces")

-- Escape discards.
before = #Sent
dict("Guild, nope")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
eq(#Sent, before, "escape discards")

-- Settings commands.
SlashCmdList.YAPOMATICCONFIG("mode auto")
SlashCmdList.YAPOMATICCONFIG("word GUILD gee")
dict("Gee, custom word works")
eq(last().chatType, "GUILD", "custom channel word")
SlashCmdList.YAPOMATICCONFIG("default channel:Trade")
eq(YapOMaticDB.default, "CHANNEL:Trade", "default channel keeps case")
SlashCmdList.YAPOMATICCONFIG("reset")
eq(YapOMaticDB.mode, "auto", "reset mode"); eq(YapOMaticDB.channelWords.gee, nil, "reset words")

-- A fallback that names no chat says so; a joined channel's name without CHANNEL: sends there.
local savedDefault = YapOMaticDB.default
YapOMaticDB.default = "GILD"
dict("Banana bread recipe")
eq(Said[#Said]:find("no chat called GILD", 1, true) ~= nil, true, "unknown fallback explained")
YapOMaticDB.default = "TRADE"
dict("Banana bread recipe")
eq(last().chatType, "CHANNEL", "bare channel name type"); eq(last().dest, 2, "bare channel name id")
eq(YapOMaticDB.last, "CHANNEL:Trade", "bare channel name remembered as a channel")
YapOMaticDB.default = savedDefault

-- A failing send is reported in chat, not thrown.
dict("Officer, secret plans")
eq(Said[#Said]:find("not an officer", 1, true) ~= nil, true, "send error reported")

-- Debug shows what was understood.
SlashCmdList.YAPOMATICCONFIG("debug on")
dict("Guild, it's a lovely day.")
local seen = false
for _, m in ipairs(Said) do if m:find("GUILD: it's a lovely day", 1, true) then seen = true end end
eq(seen, true, "debug output")

-- Options panel. Widgets are a draft: nothing is written until Save.
local function find(pred) for _, f in ipairs(AllFrames) do if pred(f) then return f end end end
local function findLast(pred) local r; for _, f in ipairs(AllFrames) do if pred(f) then r = f end end; return r end
local function open() SlashCmdList.YAPOMATICCONFIG("") end   -- OnShow loads widgets
local function close() Category.panel.shown = false; Category.panel.scripts.OnHide(Category.panel) end
-- The confirm box's Save is move mode's, not a list's.
local confirmFrame = YapOMaticConfirm
local function isSave(f) return f.text == "Save" and f.parent ~= confirmFrame end
-- The list window (Lists.lua) loads first, so the page's Save is the last one.
local saveBtn = findLast(isSave)
local resetBtn = find(function(f) return f.text == "Restore defaults" end)
local confirmBox -- the first checkbox: Confirm before sending

SlashCmdList.YAPOMATICCONFIG("reset")
open()
confirmBox = find(function(f) return rawget(f, "checked") ~= nil end)
eq(confirmBox.checked, false, "confirm checkbox shows the default")

-- Saving untouched widgets round-trips every setting.
PopupShown = nil
saveBtn.scripts.OnClick(saveBtn)
local d = YapOMaticDB
eq(d.default, "none", "save keeps default")
eq(d.mode, "auto", "save keeps mode")
eq(PopupShown, nil, "no reload offered when the mode stays")
eq(d.channelWords["raid warning"], "RAID_WARNING", "page save leaves the lists alone")

-- Closing without changes: no prompt.
PopupShown = nil
close()
eq(PopupShown, nil, "no prompt without changes")

-- A change, then close: prompt; Discard leaves settings alone.
local function tick() confirmBox.checked = true; confirmBox.scripts.OnClick(confirmBox) end
open()
tick()
eq(YapOMaticDB.mode, "auto", "change not applied before save")
close()
eq(PopupShown, "YAPOMATIC_UNSAVED", "prompt on unsaved close")
eq(Category.panel.shown, true, "unsaved close reopens the panel")
-- Keep editing: still unsaved, so closing again asks again.
StaticPopupDialogs.YAPOMATIC_UNSAVED.OnAlt()
PopupShown = nil
close()
eq(PopupShown, "YAPOMATIC_UNSAVED", "keep editing then close asks again")
StaticPopupDialogs.YAPOMATIC_UNSAVED.OnCancel()
eq(YapOMaticDB.mode, "auto", "discard keeps saved settings")

-- Reopening after discard shows the saved settings again; Save applies a change.
open()
eq(confirmBox.checked, false, "reopen reloads saved settings")
tick()
PopupShown = nil
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.mode, "confirm", "save applies the change")
-- The app only sees the mode once WoW saves the settings, so a changed mode offers a reload.
eq(PopupShown, "YAPOMATIC_RELOAD_MODE", "reload offered after the mode changes")
eq(StaticPopupDialogs.YAPOMATIC_RELOAD_MODE.text, "Yap-o-Matic: Reload to apply.", "reload prompt wording")

-- Restore defaults fills the widgets but still needs Save (here via the close prompt).
resetBtn.scripts.OnClick(resetBtn)
eq(YapOMaticDB.mode, "confirm", "restore not applied before save")
PopupShown = nil
close()
eq(PopupShown, "YAPOMATIC_UNSAVED", "prompt after restore")
StaticPopupDialogs.YAPOMATIC_UNSAVED.OnAccept()
eq(YapOMaticDB.mode, "auto", "restore + save resets")

-- The Settings window's own hooks: OnCommit on close prompts, OnDefault fills defaults.
open()
tick()
PopupShown = nil
Category.panel.OnCommit()
eq(PopupShown, "YAPOMATIC_UNSAVED", "OnCommit prompts when unsaved")
StaticPopupDialogs.YAPOMATIC_UNSAVED.OnCancel()
Category.panel.OnDefault()
PopupShown = nil
Category.panel.OnCommit()
eq(PopupShown, "YAPOMATIC_UNSAVED", "OnDefault leaves unsaved defaults")
StaticPopupDialogs.YAPOMATIC_UNSAVED.OnCancel()

-- The page's list buttons show each list's size and open the list window at that list.
local listBtn = find(function(f) return type(f.text) == "string" and f.text:find("^Channel words %(") end)
local defaultWords = 0
for _ in pairs(ns.Defaults.channelWords) do defaultWords = defaultWords + 1 end
eq(listBtn.text, "Channel words (" .. defaultWords .. ")", "list button shows the count")
local slangBtn = find(function(f) return type(f.text) == "string" and f.text:find("^Slang %(") end)
eq(slangBtn.text, "Slang (" .. #ns.Defaults.slang .. ")", "slang count")

-- List window: one draft for every list, saved by its own Save.
local listsFrame = findLast(function(f) return f.scripts.OnDragStart end) -- the confirm box (made first) drags for /yom move
local listsSave = find(isSave)
local listsCancel = findLast(function(f) return f.text == "Cancel" end) -- Core's /yom move has one too, made first
local restoreList = find(function(f) return f.text == "Restore this list" end)
local function nav(title) return find(function(f) return type(f.text) == "string" and f.text:find("|c%x%x%x%x%x%x%x%x" .. title .. "|r") end) end
local function hide() listsFrame.scripts.OnHide(listsFrame) end -- what Hide does in the game

listBtn.scripts.OnClick(listBtn)
local listEdit = find(function(f) return type(f.text) == "string" and f.text:find("raid warning = RAID_WARNING", 1, true) end)
eq(listEdit ~= nil, true, "list window opens at channel words")
eq(nav("Channel words").text:find("ffd100", 1, true) ~= nil, true, "shown list is gold in the left list")
local function type_(text) listEdit.text = text; listEdit.scripts.OnTextChanged(listEdit, true) end
type_(listEdit.text .. "\nyell loud = yell")
eq(YapOMaticDB.channelWords["yell loud"], nil, "list edit not applied before save")

-- Switching lists keeps the draft; Save writes it.
nav("Slang").scripts.OnClick(nav("Slang"))
eq(listEdit.text:sub(1, 3), "lol", "switching shows the other list")
nav("Channel words").scripts.OnClick(nav("Channel words"))
eq(listEdit.text:find("yell loud = yell", 1, true) ~= nil, true, "switching back keeps the draft")
listsSave.scripts.OnClick(listsSave)
eq(YapOMaticDB.channelWords["yell loud"], "YELL", "list save applies the edit")
eq(listBtn.text, "Channel words (" .. (defaultWords + 1) .. ")", "page count follows the save")

-- A line that would be dropped blocks Save and shows its list; a warning doesn't.
nav("Nicknames").scripts.OnClick(nav("Nicknames"))
type_("girth = Girthquake Tremor\njaina")
nav("Slang").scripts.OnClick(nav("Slang"))
eq(nav("Nicknames").text:find("ff5555", 1, true) ~= nil, true, "list with a problem is red")
listsSave.scripts.OnClick(listsSave)
eq(next(YapOMaticDB.nicknames), nil, "blocked save writes nothing")
eq(listEdit.text, "girth = Girthquake Tremor\njaina", "blocked save shows the list with the problem")
type_("girth = Girthquake Tremor\nGirth = Girthquake Stone")
PopupShown = nil
listsSave.scripts.OnClick(listsSave)
eq(YapOMaticDB.nicknames.girth, "Girthquake Stone", "a duplicate only warns; the later line wins")
eq(PopupShown, "YAPOMATIC_RELOAD", "reload offered after nicknames change")
StaticPopupDialogs.YAPOMATIC_RELOAD.OnAccept()
eq(Reloaded, true, "reload now reloads")
PopupShown = nil
nav("Cancel words").scripts.OnClick(nav("Cancel words"))
type_(listEdit.text .. "\nforget it")
listsSave.scripts.OnClick(listsSave)
eq(YapOMaticDB.cancelWords[#YapOMaticDB.cancelWords], "forget it", "cancel words saved")
eq(PopupShown, nil, "other lists don't need a reload")

-- Closing with unsaved edits asks; Discard keeps the saved lists.
type_(listEdit.text .. "\nnope")
PopupShown = nil
listsCancel.scripts.OnClick(listsCancel); hide()
eq(PopupShown, "YAPOMATIC_LISTS_UNSAVED", "unsaved close asks")
StaticPopupDialogs.YAPOMATIC_LISTS_UNSAVED.OnCancel(); hide()
eq(YapOMaticDB.cancelWords[#YapOMaticDB.cancelWords], "forget it", "discard keeps saved lists")
SlashCmdList.YAPOMATICCONFIG("lists")
eq(listEdit.text:find("nope", 1, true), nil, "/yom lists reopens with the saved lists")
-- Restore this list: the defaults as an unsaved draft; Save from the close prompt keeps them.
restoreList.scripts.OnClick(restoreList)
eq(YapOMaticDB.cancelWords[#YapOMaticDB.cancelWords], "forget it", "restore not applied before save")
PopupShown = nil
hide()
eq(PopupShown, "YAPOMATIC_LISTS_UNSAVED", "restore then close asks")
StaticPopupDialogs.YAPOMATIC_LISTS_UNSAVED.OnAccept(); hide()
eq(#YapOMaticDB.cancelWords, #ns.Defaults.cancelWords, "restore + save resets the list")
PopupShown = nil
hide()
eq(PopupShown, nil, "closing without changes doesn't ask")

-- What's added while the window is open (/yom word, /yom learn) survives saving another list.
SlashCmdList.YAPOMATICCONFIG("lists")
SlashCmdList.YAPOMATICCONFIG("word GUILD gee")
nav("Cancel words").scripts.OnClick(nav("Cancel words"))
type_(listEdit.text .. "\nscrap that")
listsSave.scripts.OnClick(listsSave)
eq(YapOMaticDB.channelWords.gee, "GUILD", "word added while the lists are open survives Save")
eq(YapOMaticDB.cancelWords[#YapOMaticDB.cancelWords], "scrap that", "the edited list is saved")
nav("Channel words").scripts.OnClick(nav("Channel words"))
eq(listEdit.text:find("gee = GUILD", 1, true) ~= nil, true, "after Save the window shows it")
hide()

-- Channel fallback: None / Last / Custom with a target box.
local function dropdownWith(text)
  return find(function(f)
    if rawget(f, "menuGen") == nil then return false end
    for _, c in ipairs(f:Menu()) do if c.text == text then return true end end
    return false
  end)
end

-- Theme: Modern by default, Classic saved when picked.
open()
local styleDrop = dropdownWith("Classic")
local function styleChoice(text) for _, c in ipairs(styleDrop:Menu()) do if c.text == text then return c end end end
eq(styleChoice("Modern").isSelected(), true, "the confirm box is modern by default")
styleChoice("Classic").select()
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.boxStyle, "classic", "classic theme saved")
styleChoice("Modern").select()
saveBtn.scripts.OnClick(saveBtn)
hide()

local dropdown = dropdownWith("Custom")
local function choice(text) for _, c in ipairs(dropdown:Menu()) do if c.text == text then return c end end end
SlashCmdList.YAPOMATICCONFIG("default GUILD")
open()
local customBox = find(function(f) return f.text == "GUILD" end)
eq(customBox ~= nil, true, "custom target shown in its box")
eq(choice("Custom").isSelected(), true, "a fixed target selects Custom")
customBox.text = "channel:Trade"
customBox.scripts.OnTextChanged(customBox, true)
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.default, "CHANNEL:Trade", "custom target saved")
SlashCmdList.YAPOMATICCONFIG("default none")
open()
eq(customBox.text, "", "none leaves the custom box empty")
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.default, "none", "none round-trips")
eq(#dropdown:Menu(), 3, "three fallback choices")
eq(choice("None (require channel as first word)").isSelected(), true, "None selected")
choice("Last").select()
eq(choice("Last").isSelected(), true, "Last selected"); eq(choice("None (require channel as first word)").isSelected(), false, "None not selected")
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.default, "last", "Last saved")

-- Learn corrections and Letter case dropdowns (with Theme and Channel fallback), found by one of their choices.
local drops = {}
for _, f in ipairs(AllFrames) do if rawget(f, "menuGen") ~= nil then drops[#drops + 1] = f end end
eq(#drops, 4, "four dropdowns")
local function dropWith(text)
  for _, f in ipairs(drops) do for _, c in ipairs(f:Menu()) do if c.text == text then return f end end end
end
local learnDrop, caseDrop = dropWith("Save at once"), dropWith("All lowercase")
open()
eq(#learnDrop:Menu(), 3, "three ways to learn")
for _, c in ipairs(learnDrop:Menu()) do if c.text == "Save at once" then c.select() end end
eq(YapOMaticDB.learn, "ask", "learn choice not applied before save")
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.learn, "auto", "learn choice saved")

eq(#caseDrop:Menu(), 3, "three case choices")
for _, c in ipairs(caseDrop:Menu()) do if c.text == "All lowercase" then c.select() end end
eq(YapOMaticDB.case, "normal", "case not applied before save")
saveBtn.scripts.OnClick(saveBtn)
eq(YapOMaticDB.case, "all", "case saved")
YapOMaticDB.case = "normal"

-- Hover descriptions.
local hovered = 0
for _, f in ipairs(AllFrames) do
  if f.scripts and f.scripts.OnEnter then
    Tip = {}
    f.scripts.OnEnter(f)
    if Tip.shown and Tip.title and Tip.text and Tip.text ~= "" then hovered = hovered + 1 end
    f.scripts.OnLeave(f)
    eq(Tip.shown, false, "tooltip hides on leave")
  end
end
eq(hovered, 7 + 4 + 1 + 1 + 2 + 9 + 9, "every option has a hover description") -- checkboxes, dropdowns, custom box, save + reset, list buttons, list window's left list

-- The chat box is closed after a dictation if it kept focus (and is empty), else left alone.
local chat = { focus = true, text = "" }
function chat:HasFocus() return self.focus end
function chat:GetText() return self.text end
ChatEdit_GetActiveWindow = function() return chat end
ChatEdit_OnEscapePressed = function(eb) eb.focus = false end
local chatLines = #Said
SlashCmdList.YAPOMATICCONFIG("debug on")
dict("Guild, closing chat")
eq(chat.focus, false, "focused empty chat box closed")
for i = chatLines + 1, #Said do
  eq(tostring(Said[i]):find("chat box", 1, true), nil, "closing the chat box prints nothing in chat, even with chat debug on")
end
SlashCmdList.YAPOMATICCONFIG("debug off")
-- With the debug log on, the dictation's entry says what happened to the chat box and where the keyboard was.
SlashCmdList.YAPOMATICCONFIG("debug log on")
chat.focus = true
dict("Guild, closing chat logged")
entry = YapOMaticDebug.log[#YapOMaticDebug.log]
eq(entry.chatBox, "still open after the dictation; closed it", "log: chat box closed")
eq(entry.focus:find("keyboard is in nothing; active chat box: ", 1, true), 1, "log: where the keyboard was")
chat.focus, chat.text = true, "half typed"
dict("Guild, keep typing")
eq(chat.focus, true, "chat box with text left open")
eq(YapOMaticDebug.log[#YapOMaticDebug.log].chatBox, "left open: there's text in it", "log: chat box left open")
SlashCmdList.YAPOMATICCONFIG("debug log off")
-- Open but without the keyboard (as a controller can leave it): still closed.
chat.focus, chat.text, chat.open = false, "", true
ChatEdit_OnEscapePressed = function(eb) eb.open = false end
dict("Guild, open without focus")
eq(chat.open, false, "open empty chat box closed even without focus")
ChatEdit_GetActiveWindow, ChatEdit_OnEscapePressed = nil, nil

-- A client that only has the newer names.
chat.open = true
ChatFrameUtil = { GetActiveWindow = function() return chat end, DeactivateChat = function(eb) eb.open = false end }
dict("Guild, newer client")
eq(chat.open, false, "chat box closed through ChatFrameUtil")
ChatFrameUtil = nil

-- No "active chat box" at all: the chat box holding the keyboard gives it up; anything else keeps it.
chat.focus = true
function chat:GetAttribute(name) return name == "chatType" and "SAY" or nil end
function chat:ClearFocus() self.focus = false end
GetCurrentKeyBoardFocus = function() return chat end
dict("Guild, only keyboard focus")
eq(chat.focus, false, "chat box with the keyboard gives it up")
local other = { focus = true, text = "" }
function other:HasFocus() return self.focus end
function other:GetText() return self.text end
function other:GetAttribute() return nil end
function other:ClearFocus() self.focus = false end
GetCurrentKeyBoardFocus = function() return other end
dict("Guild, some other box")
eq(other.focus, true, "another addon's edit box is left alone")
GetCurrentKeyBoardFocus = nil

-- The debug log's line on where the keyboard is after a dictation (for the controller problem).
eq(ns.DescribeFocus(), "keyboard is in nothing; active chat box: none; chat style ?; gamepad ?; controller addons: none found",
  "focus line on a client without those calls")
GetCurrentKeyBoardFocus = function() return { GetDebugName = function() return "ConsolePortKeyboardFrame" end } end
ChatEdit_GetActiveWindow = function() return { GetName = function() return "ChatFrame1EditBox" end } end
GetCVar = function(name) return name == "chatStyle" and "im" or "1" end
C_AddOns = { IsAddOnLoaded = function(name) return name == "ConsolePort" end }
eq(ns.DescribeFocus(), "keyboard is in ConsolePortKeyboardFrame; active chat box: ChatFrame1EditBox; chat style im; gamepad 1; controller addons: ConsolePort",
  "focus line names the frame, the chat box, the settings and the controller addon")
GetCurrentKeyBoardFocus, ChatEdit_GetActiveWindow, GetCVar, C_AddOns = nil, nil, nil, nil

-- "/yap" on its own is a player asking for the settings, unless a "/yap+" part is waiting.
local opened, openOptions, sentBefore = 0, ns.OpenOptions, #Sent
ns.OpenOptions = function() opened = opened + 1 end
dict("")
eq(opened, 1, "bare /yap opens the settings"); eq(#Sent, sentBefore, "bare /yap sends nothing")
SlashCmdList.YAPOMATICAPPEND("Guild, buffered part")
dict("")
eq(opened, 1, "bare /yap after /yap+ is a dictation"); eq(last().msg, "buffered part", "the buffered part is sent")
ns.OpenOptions = openOptions

-- Learning corrections. /yom fix needs no debug log; "ask" offers the pair and /yom learn saves it.
SlashCmdList.YAPOMATICCONFIG("reset")
eq(YapOMaticDB.debugLog, false, "learning: debug log is off")
eq(YapOMaticDB.learn, "ask", "learning: ask by default")
local corr, slang = YapOMaticDB.corrections, YapOMaticDB.slang
local nCorr = #corr
dict("Guild, my suck you buzz died")
SlashCmdList.YAPOMATICCONFIG("fix Guild, my succubus died")
eq(#corr, nCorr, "ask: nothing saved before /yom learn")
eq(Said[#Said]:find("\"suck you buzz\" = \"succubus\"", 1, true) ~= nil, true, "ask: the pair is offered")
SlashCmdList.YAPOMATICCONFIG("learn")
eq(#corr, nCorr + 1, "ask: /yom learn saves it")
dict("Guild, my suck you buzz died again")
eq(last().msg, "my succubus died again", "a learned correction is applied")
SlashCmdList.YAPOMATICCONFIG("fix Guild, my succubus died again")
eq(#corr, nCorr + 1, "a correction already known isn't offered again")
SlashCmdList.YAPOMATICCONFIG("unlearn")
eq(#corr, nCorr, "unlearn takes it back")
SlashCmdList.YAPOMATICCONFIG("unlearn")
eq(Said[#Said]:find("Nothing to take back", 1, true) ~= nil, true, "unlearn twice does nothing")
-- The bare command opens the box with what was heard.
dict("Guild, hello their")
SlashCmdList.YAPOMATICCONFIG("fix")
eq(ConfirmBox.text, "Guild, hello their", "fix box works without the debug log")
ConfirmBox.scripts.OnEscapePressed(ConfirmBox)
-- twice: saved the second time the same pair is seen.
SlashCmdList.YAPOMATICCONFIG("learn twice")
dict("Guild, my suck you buzz died")
SlashCmdList.YAPOMATICCONFIG("fix Guild, my succubus died")
eq(#corr, nCorr, "twice: not saved the first time")
dict("Guild, my suck you buzz died")
SlashCmdList.YAPOMATICCONFIG("fix Guild, my succubus died")
eq(#corr, nCorr + 1, "twice: saved the second time")
-- auto: an edit in the confirm box is saved at once; a case-only edit goes to slang.
SlashCmdList.YAPOMATICCONFIG("learn auto")
SlashCmdList.YAPOMATICCONFIG("mode confirm")
dict("Guild, check this toe")
ConfirmBox.text = "check this too"
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(corr[#corr][1] .. "=" .. corr[#corr][2], "toe=too", "auto: confirm-box edit learned")
dict("Guild, need a tank for brd")
ConfirmBox.text = "need a tank for BRD"
ConfirmBox.scripts.OnEnterPressed(ConfirmBox)
eq(slang[#slang], "BRD", "auto: case-only edit goes to slang")
SlashCmdList.YAPOMATICCONFIG("mode auto")
dict("Guild, brd anyone")
eq(last().msg, "BRD anyone", "learned slang is applied")

-- Settings saved before the default lists grew get the new entries once, and only once.
YapOMaticDB = { slang = { "lol" }, corrections = { { "L F M", "LFM" } } }
Fire("ADDON_LOADED", "YapOMatic")
eq(#YapOMaticDB.slang, #ns.Defaults.slang, "old settings gain the new slang")
eq(#YapOMaticDB.corrections, #ns.Defaults.corrections, "old settings gain the new corrections")
table.remove(YapOMaticDB.slang)
Fire("ADDON_LOADED", "YapOMatic")
eq(#YapOMaticDB.slang, #ns.Defaults.slang - 1, "an entry deleted afterwards stays deleted")
SlashCmdList.YAPOMATICCONFIG("reset")

-- A mode changed without a reload: the app still has the old one, so each dictation says to reload, at most
-- once a minute, until the mode matches what this session loaded with again.
local clock = 1000
local realGetTime = GetTime
GetTime = function() return clock end
local function reminded()
  for _, m in ipairs(Said) do if m:find("/reload to apply", 1, true) then return m end end
end
YapOMaticDB.mode = "confirm"
Fire("ADDON_LOADED", "YapOMatic")
SlashCmdList.YAPOMATICCONFIG("mode auto")
wipe(Said); PopupShown = nil
dict("Guild, now in auto")
eq(reminded() and reminded():find("/reload to apply auto mode.", 1, true) ~= nil, true, "auto since loading in confirm: says to reload")
eq(PopupShown, nil, "in chat only, no popup")
wipe(Said)
clock = clock + 30
dict("Guild, half a minute later")
eq(reminded(), nil, "not again within a minute")
clock = clock + 31
dict("Guild, a minute later")
eq(reminded() ~= nil, true, "again after a minute")
SlashCmdList.YAPOMATICCONFIG("mode confirm")
wipe(Said)
clock = clock + 61
dict("Guild, back to confirm")
eq(reminded(), nil, "back to the mode it loaded with: no reminder")
if ConfirmBox.scripts.OnEscapePressed then ConfirmBox.scripts.OnEscapePressed(ConfirmBox) end
YapOMaticDB.mode = "auto"
Fire("ADDON_LOADED", "YapOMatic")
SlashCmdList.YAPOMATICCONFIG("mode confirm")
wipe(Said)
clock = clock + 61
dict("Guild, now confirming")
eq(reminded() and reminded():find("/reload to apply confirm mode.", 1, true) ~= nil, true, "confirm since loading in auto: says to reload")
if ConfirmBox.scripts.OnEscapePressed then ConfirmBox.scripts.OnEscapePressed(ConfirmBox) end
GetTime = realGetTime
SlashCmdList.YAPOMATICCONFIG("reset")

if #failures > 0 then error(table.concat(failures, "\n"), 0) end
return "ok"
