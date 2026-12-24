-- Tests for Parse.lua. Run by app/tests (MoonSharp); expects `ns` already populated by Parse.lua.
-- Most tests use the Last fallback (a message without a channel word is fine); `none` is the default.
local P, none = ns.Parse, ns.Defaults
local cfg = setmetatable({ default = "last" }, { __index = ns.Defaults })
local failures = {}

local function eq(actual, expected, what)
  if actual ~= expected then
    failures[#failures + 1] = what .. ": expected [" .. tostring(expected) .. "] got [" .. tostring(actual) .. "]"
  end
end

local function msg(text, target, out, force)
  local r = P(text, cfg)
  eq(r.kind, "message", text .. " kind")
  eq(r.target, target, text .. " target")
  eq(r.text, out, text .. " text")
  if force ~= nil then eq(r.force, force, text .. " force") end
end

-- Channel words, as Whisper actually writes them (capitalized, comma after).
msg("Guild, anyone up for keys?", "GUILD", "anyone up for keys?")
msg("Party. Pull in five", "PARTY", "Pull in five")
msg("Raid warning, stack on the tank.", "RAID_WARNING", "stack on the tank")
msg("Raid, ready check", "RAID", "ready check")
msg("Trade, WTS Arcanite Bar", "CHANNEL:Trade", "WTS Arcanite Bar")
msg("Looking for group, LFM BRD", "CHANNEL:LookingForGroup", "LFM BRD")
msg("Say hello there.", "SAY", "hello there")

-- No channel word: target nil (Core applies the default).
msg("Anyone up for keys?", nil, "Anyone up for keys?")

-- Whisper / reply.
msg("Whisper Thrall, hey are you around?", "WHISPER:Thrall", "hey are you around?")
msg("tell JAINA omw", "WHISPER:Jaina", "omw")
-- Forever names have a surname; with no known names, punctuation after the second word says so.
msg("Whisper Girthquake Termor. How you doing?", "WHISPER:Girthquake Termor", "How you doing?")
msg("Whisper Girthquake you there?", "WHISPER:Girthquake", "you there?")
msg("Reply, sure thing", "REPLY", "sure thing")
msg("Replying, sure thing", "REPLY", "sure thing")
-- Misheard channel words: after punctuation with any fallback, any first word with None.
msg("Gild, anyone around?", "GUILD", "anyone around?")
msg("Replied, sure", "REPLY", "sure")
eq(P("Whispered Thrall, hi", none).target, "WHISPER:Thrall", "none: ending stripped from whisper")
msg("Yelling. Run!", "YELL", "Run!")
msg("Sad to hear that", nil, "Sad to hear that")           -- no punctuation: left alone
msg("Pardy, pull", "PARTY", "pull")
eq(P("Gild, hi", cfg).fuzzy, "Gild -> guild", "fuzzy reported for debug")
eq(P("Guild, hi", cfg).fuzzy, nil, "exact match isn't fuzzy")
msg("Sat, hello", nil, "Sat, hello")                       -- 3 letters: exact only
msg("Fell, hi", nil, "Fell, hi")                           -- 1 from yell and from tell: tie
eq(P("Replying sure", none).target, "REPLY", "none: any first word is tried")
eq(P("Gild anyone around", none).target, "GUILD", "none: fuzzy without punctuation")
-- A channel word run into the next word is split off when the rest starts with a capital.
msg("WhisperZipSlaw, what's up?", "WHISPER:Zipslaw", "what's up?")
eq(P("WhisperZipSlaw, what's up?", none).target, "WHISPER:Zipslaw", "none: glued whisper split")
eq(table.concat(P("WhisperZip Slaw, hi", none).whisperWords, " "), "Zip Slaw, hi", "glued: name words kept for Core")
msg("GuildAnyone up for keys?", "GUILD", "Anyone up for keys?")
msg("Guildmaster says hi", nil, "Guildmaster says hi")     -- small letter after: one word
msg("GGs everyone", nil, "GGs everyone")                   -- "g" is too short to split off
-- By sound: letters that sound alike (d/t, i/y, b/p) are a quarter of an edit each.
eq(ns.SoundDistance("pardi", "party"), 0.5, "sound distance: two sound-alike letters")
eq(ns.SoundDistance("cardi", "party"), 1.5, "sound distance: one other letter and two sound-alike")
eq(ns.SoundDistance("cardi", "raid"), 3, "sound distance: nothing alike")
msg("Pardi, pull", "PARTY", "pull")
eq(P("Pardi, pull", cfg).fuzzy, "Pardi -> party (by sound)", "sound match says so for debug")
eq(P("Pardy, pull", cfg).fuzzy, "Pardy -> party", "one letter off is still a spelling match")
eq(P("Dell, Thrall hi", cfg).target, "WHISPER:Thrall", "tell by sound, though yell is one letter off too")
-- A channel word is required (None): half an edit more, so a wrong first consonant still matches.
eq(P("Cardi, I'm in Durotar", none).target, "PARTY", "none: cardi is party by sound")
eq(P("Cardi, I'm in Durotar", none).fuzzy, "Cardi -> party (by sound)", "none: cardi reported for debug")
msg("Cardi, I'm in Durotar", nil, "Cardi, I'm in Durotar") -- with a fallback that's too far
msg("Wait, what?", nil, "Wait, what?")                     -- 1.25 from raid: left alone with a fallback
local r = P("Hello there", none)
eq(r.kind, "error", "none: no channel word is an error")
eq(r.message and r.message:find("Hello there", 1, true) ~= nil, true, "none: error shows what was heard")
eq(P("Guild, hi", none).target, "GUILD", "none: channel words still work")

eq(P("Whisper", cfg).kind, "error", "whisper without name")
eq(P("Guild.", cfg).kind, "error", "channel word only")

-- Spoken commands at the end.
eq(P("Guild, I'm selling my stuff, never mind.", cfg).kind, "cancel", "never mind")
eq(P("Party, pull now. Cancel.", cfg).kind, "cancel", "cancel")
eq(P("Scratch that", cfg).kind, "cancel", "scratch that alone")
msg("Guild, heading out, send it.", "GUILD", "heading out,", true)
eq(P("Send it.", cfg).kind, "empty", "send it alone")

-- Custom emote text ("slash ..." is handled by the app).
msg("Emote waves at the dwarf.", "EMOTE", "waves at the dwarf")

-- Cleanup.
msg("Guild, LOL that was great. GG.", "GUILD", "lol that was great. gg")
msg("Trade, L F M for Molten Core, need D P S", "CHANNEL:Trade", "LFM for Molten Core, need DPS")
msg("Party, lf 1 m tank", "PARTY", "LF1M tank")
msg("Guild, wait...", "GUILD", "wait...")
-- Corrections are whole-word only.
msg("Guild, the elf moved", "GUILD", "the elf moved")
-- Double quotes go (straight and curly), the words stay, and the period behind a quote goes too.
msg("Guild, that boss is \"so\" easy.\"", "GUILD", "that boss is so easy")
msg("Party, he said \226\128\156pull now\226\128\157.", "PARTY", "he said pull now")
msg("Guild, don't touch Thrall's 'stuff'", "GUILD", "don't touch Thrall's 'stuff'")
eq(ns.Cleanup("say \"hi\"", setmetatable({ stripQuotes = false }, { __index = ns.Defaults })), "say \"hi\"", "quotes kept when off")

-- Letter case, applied last (after FixNames).
local function case(c) return setmetatable({ case = c }, { __index = ns.Defaults }) end
eq(ns.ApplyCase("Hello Jaina, LFM", ns.Defaults), "Hello Jaina, LFM", "case normal by default")
eq(ns.ApplyCase("Hello Jaina, LFM", case("first")), "hello Jaina, LFM", "case first")
eq(ns.ApplyCase("LFM for BRD", case("first")), "LFM for BRD", "case first keeps slang")
eq(ns.ApplyCase("Hello Jaina, I need DPS. OK?", case("all")), "hello jaina, i need DPS. ok?", "case all keeps slang")
eq(ns.ApplyCase((ns.FixNames("Hi Jayna", { "Jaina" })), case("all")), "hi jaina", "case all after a fixed name")

-- Commas, dropped at the same last step when asked; numbers keep theirs.
local commas = setmetatable({ stripCommas = true }, { __index = ns.Defaults })
eq(ns.ApplyCase("Hello Jaina, LFM", ns.Defaults), "Hello Jaina, LFM", "commas kept by default")
eq(ns.ApplyCase("Ok, so, on my way, brb", commas), "Ok so on my way brb", "commas removed")
eq(ns.ApplyCase("WTS for 1,000 gold, or 1,000,000", commas), "WTS for 1,000 gold or 1,000,000", "number commas kept")
eq(ns.ApplyCase("Hello, Jaina", setmetatable({ stripCommas = true, case = "all" }, { __index = ns.Defaults })),
  "hello jaina", "commas and case together")

-- What a correction teaches: the stretches that differ, as "heard=written", then case-only words.
local function diff(heard, meant)
  local found, slang = ns.DiffPairs(heard, meant)
  local out = {}
  for _, p in ipairs(found) do out[#out + 1] = p[1] .. "=" .. p[2] end
  for _, s in ipairs(slang) do out[#out + 1] = s end
  return table.concat(out, "|")
end
eq(diff("Guild, check this toe", "Guild, check this too"), "toe=too", "diff: one word")
eq(diff("Guild, my suck you buzz, died.", "Guild, my succubus died"), "suck you buzz=succubus", "diff: several words become one, punctuation dropped")
eq(diff("Party, pull the bass now and the ad", "Party, pull the boss now and the add"), "bass=boss|ad=add", "diff: two stretches")
eq(diff("Guild, lfm for brd", "Guild, LFM for BRD"), "LFM|BRD", "diff: case-only changes are slang")
eq(diff("guild, hi there", "Guild, hi there"), "", "diff: the first word's capital teaches nothing")
eq(diff("check this first", "check this first, edited"), "", "diff: added words teach nothing")
eq(diff("check this first please", "check this first"), "", "diff: removed words teach nothing")
eq(diff("I think we should go", "let us leave now"), "", "diff: a rewording teaches nothing")
eq(diff("Guild, one two three four five end", "Guild, x end"), "", "diff: a stretch over 4 words is a rewording")
eq(diff("Guild, same", "Guild, same"), "", "diff: no change")

-- Split.
local parts = ns.Split(string.rep("abcdefghi ", 60), 255)
eq(#parts, 3, "split count")
for i, p in ipairs(parts) do
  if #p > 255 then failures[#failures + 1] = "split part " .. i .. " is " .. #p .. " bytes" end
end
eq(#ns.Split(string.rep("x", 600), 255), 3, "giant word split")
eq(#ns.Split("   ", 255), 0, "empty split")

-- Settings text round trips.
local words = { ["raid warning"] = "RAID_WARNING", guild = "GUILD" }
eq(ns.ToLines(words, "map"), "guild = GUILD\nraid warning = RAID_WARNING", "map to lines")
local back = ns.FromLines("  Raid Warning = raid_warning \n\nbogus line\nTrade=channel:Trade\n", "map", ns.NormTarget)
eq(back["raid warning"], "RAID_WARNING", "map from lines normalizes")
eq(back.trade, "CHANNEL:Trade", "map keeps channel case")
eq(back["bogus line"], nil, "map skips lines without =")
local pairsBack = ns.FromLines(ns.ToLines(cfg.corrections, "pairs"), "pairs")
eq(#pairsBack, #cfg.corrections, "pairs round trip count")
eq(pairsBack[1][2], cfg.corrections[1][2], "pairs round trip value")
eq(table.concat(ns.FromLines("cancel\n\n never mind \n", "list"), "|"), "cancel|never mind", "list from lines")

-- Line checking for the list editor: what would be dropped, or not do what it looks like.
local function check(text, kind, opts)
  local out = {}
  for _, p in ipairs(ns.CheckLines(text, kind, opts)) do out[#out + 1] = p.line .. (p.warn and "w" or "") .. ":" .. p.text end
  return table.concat(out, "|")
end
eq(check("girth = Girthquake Tremor\n\njaina\n", "map", { format = "what you say = First Surname" }),
  "3:\"jaina\" needs both sides of the = (what you say = First Surname).", "check: missing =")
eq(check("L F M =\n= LFM", "pairs"), "1:\"L F M =\" needs both sides of the =.|2:\"= LFM\" needs both sides of the =.", "check: empty side")
eq(check("guild = GUILD\nguildies = guilde\ntrade = channel:Trade\nw = whisper\nx = CHANNEL:", "map", { targets = "send" }),
  "2:\"guilde\" isn't a chat. Use GUILD, PARTY, RAID, SAY, WHISPER, REPLY ... or CHANNEL: and a name.|5:\"CHANNEL:\" isn't a chat. Use GUILD, PARTY, RAID, SAY, WHISPER, REPLY ... or CHANNEL: and a name.",
  "check: send targets")
eq(check("g = GUILD\nparty = PARTY\nG = OFFICER", "map", { targets = "send" }), "3w:\"g\" is also on line 1; this line wins.", "check: duplicate is a warning")
eq(check("GUILD\nsay\nCHANNEL:Trade\nREPLY\nofficer", "list", { targets = "learn" }),
  "4:\"REPLY\" isn't a chat names can be learned from.|5:\"officer\" isn't a chat names can be learned from.", "check: learn targets")
eq(check("lol\ngg\r\n\n", "list"), "", "check: plain list has no rules")
eq(check(ns.ToLines(ns.Defaults.channelWords, "map"), "map", { targets = "send" }), "", "check: default channel words pass")
eq(check(table.concat(ns.Defaults.learnFrom, "\n"), "list", { targets = "learn" }), "", "check: default learn-from passes")

-- Player names.
eq(ns.Distance("thral", "thrall"), 1, "distance")
local names = { "Thrall-Forever", "Jaina", "Sylvanas", "Rest", "Corey", "Anna", "Anya" }
eq(ns.MatchName("Thral", names, "whisper"), "Thrall-Forever", "whisper close match keeps realm")
eq(ns.MatchName("jaina", names, "whisper"), "Jaina", "exact any case")
eq(ns.MatchName("Garrosh", names, "whisper"), nil, "no match")
local none, ties = ns.MatchName("Ana", names, "whisper")
eq(none, nil, "tie gives no name"); eq(ties and #ties, 2, "tie lists both")
eq(ns.MatchName("Shrall", names, "whisper"), "Thrall-Forever", "whisper ignores first letter")
eq(ns.MatchName("Shrall", names, "text"), nil, "text needs first letter")

eq(ns.Distance("termor", "tremor"), 1, "swapped letters are one edit")
local function split(s) local a, b = ns.SplitName(s); return a .. "|" .. tostring(b) end
eq(split("Girthquake Tremor"), "Girthquake|Tremor", "split space")
eq(split("Girthquake Tremor-EU"), "Girthquake|Tremor", "split space with suffix")
eq(split("Girthquake-Tremor"), "Girthquake|Tremor", "split dash")
eq(split("Thrall"), "Thrall|nil", "split single")

local forever = { "Girthquake Tremor", "Girthquake Stone", "Jaina Proudmoore" }
eq(ns.MatchName("Girthquake Termor", forever, "whisper"), "Girthquake Tremor", "full name close match")
eq(ns.MatchName("Jayna", forever, "whisper"), "Jaina Proudmoore", "first name alone finds full name")
local _, gties = ns.MatchName("Girthquake", forever, "whisper")
eq(gties and #gties, 2, "same first name, different surnames is a tie")
local function pick(text, list)
  local ws = {}; for x in text:gmatch("%S+") do ws[#ws + 1] = x end
  local n, rest, t = ns.PickWhisper(ws, list)
  return t and ("tie " .. #t) or (n .. "|" .. rest)
end
eq(pick("Girthquake Termor. How you doing?", forever), "Girthquake Tremor|How you doing?", "pick full name")
eq(pick("Jayna, hi", forever), "Jaina Proudmoore|hi", "pick by first name")
eq(pick("Girthquake, hi", forever), "tie 2", "pick tie")
local twice = { "Kazooka ZoomZoom", "Kazooka Zoomzoom" } -- a nickname typed with other capitals than the game's
eq(pick("Kazooka, Zoom, Zoom, hey.", twice), "Kazooka ZoomZoom|hey.", "one player in two capitalizations isn't a tie")
eq(pick("Kazooka, hey", twice), "Kazooka ZoomZoom|hey", "nor by first name")
eq(ns.MatchName("Kazooka", twice, "whisper"), "Kazooka ZoomZoom", "MatchName: nor in the message")
eq(pick("Earthquake tremor. This is a test.", { "Girthquake Tremor" }), "Girthquake Tremor|This is a test.", "heard 'Earthquake tremor'")
eq(pick("Gurthkwake Tremer, hi", { "Girthquake Tremor" }), "Girthquake Tremor|hi", "first name matched alone, near surname kept out of the message")
eq(pick("Garrosh Hellscream, hi", forever), "Garrosh Hellscream|hi", "unknown full name kept")
eq(pick("Thrall, hi there", { "Thrall" }), "Thrall|hi there", "a name without a surname doesn't take the message's first word")
eq(pick("Thral hi there", { "Thrall" }), "Thrall|hi there", "nor when it's misheard and no comma follows")

-- A choice from the box's numbered list of names, however Whisper wrote it.
eq(ns.PickNumber("Two."), 2, "pick: two")
eq(ns.PickNumber("2"), 2, "pick: a digit")
eq(ns.PickNumber("Too."), 2, "pick: too")
eq(ns.PickNumber("For."), 4, "pick: for")
eq(ns.PickNumber("Number three."), 3, "pick: number three")
eq(ns.PickNumber("The second."), 2, "pick: the second")
eq(ns.PickNumber("#5"), 5, "pick: #5")
eq(ns.PickNumber("Six."), nil, "pick: six isn't a choice, the list stops at five")
eq(ns.MAX_CHOICES, 5, "pick: five names at most")
eq(ns.PickNumber("Cancel."), "drop", "pick: cancel drops")
eq(ns.PickNumber("No one."), "drop", "pick: no one drops")
eq(ns.PickNumber("Guild, two of us"), nil, "pick: a message isn't a choice")
eq(ns.PickNumber("Thank you."), nil, "pick: other short words aren't")
local _, _, _, _, offered = ns.PickWhisper({ "Girthquake,", "hi" }, forever)
eq(offered and #offered, 2, "choices: the two Girthquakes, and no name only heard")
local _, _, _, _, none2 = ns.PickWhisper({ "Zorbajorb,", "McFlorbajorb.", "Hello?" }, forever)
eq(none2 and #none2, 0, "choices: nobody known sounds close, nothing offered")

-- A name heard across several words, run together, or with a digit; scored by sound against whole names.
local function pick4(text, list)
  local ws = {}; for x in text:gmatch("%S+") do ws[#ws + 1] = x end
  local n, rest, t, unsure = ns.PickWhisper(ws, list)
  return t and ("tie " .. #t) or (n .. "|" .. rest .. (unsure and "|unsure" or ""))
end
local town = { "Cow Pie", "Howie Doodle", "Jo Mo", "Iwo Jima", "Wanna Bettor", "Ragecage Foreripper", "Bearack Joebama" }
eq(pick4("how we doodle, I'm in town.", town), "Howie Doodle|I'm in town.", "several heard words beat a one-word first-name match")
eq(pick4("wanna bet, or not? Hi.", town), "Wanna Bettor|not? Hi.", "a name across a comma")eq(pick4("Rage Cage 4 Ripper, hey", town), "Ragecage Foreripper|hey", "a digit read as a word")
eq(pick4("BearRackJobama, hey", town), "Bearack Joebama|hey", "both names heard as one word")
eq(pick4("how, hi there", { "Cow Pie", "Jo Mo" }), "Cow Pie|hi there|unsure", "a short word one letter off a first name is unsure")
eq(pick4("Garrosh Hellscream, hi", forever), "Garrosh Hellscream|hi|unsure", "a name nobody knows is unsure")
eq(pick4("Frostmourne, hi there", forever), "Frostmourne|hi there|unsure", "one unknown word before a comma stays one word")
eq(pick4("Grimlok Stonefist hi there", forever), "Grimlok Stonefist|hi there|unsure", "otherwise an unknown name is two words")
eq(pick4("Jaina Proudmoore, hi", forever), "Jaina Proudmoore|hi", "an exact name is sure")
eq(pick4("Girthquake Termor. Hi", forever), "Girthquake Tremor|Hi", "the surname settles a shared first name")

eq(ns.FixNames("tell Termor hi", forever), "tell Tremor hi", "surname in message fixed")

local function fix(text) return (ns.FixNames(text, names)) end
eq(fix("tell Jayna and Zylvanas hi"), "tell Jaina and Zylvanas hi", "text: close names fixed, first letter must agree")
eq(fix("is Sylvanus coming? Rast is."), "is Sylvanas coming? Rast is.", "start of sentence: short word left alone")
eq(fix("Sylvanus, you coming?"), "Sylvanas, you coming?", "start of sentence: long close match fixed")
eq(fix("tank for Thral's group"), "tank for Thrall's group", "possessive, realm dropped")
eq(fix("need a rest and LFM Molten Core"), "need a rest and LFM Molten Corey", "known risk: ordinary capitalized word near a name")
eq(fix("Rest is good"), "Rest is good", "exact name unchanged")

if #failures > 0 then error(table.concat(failures, "\n"), 0) end
return "ok"
