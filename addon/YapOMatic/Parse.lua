-- Pure text logic for Yap-o-Matic: no WoW API calls, so it is unit-tested outside the game
-- (app/tests runs tests/parse_spec.lua). Must stay valid Lua 5.1.
local _, ns = ...

ns.Defaults = {
  mode = "auto",        -- "auto": send at once; "confirm": show an edit box, Enter sends
  default = "none",     -- channel fallback: "none" (channel word required), "last", or a target like "GUILD"
  stripPeriod = true,   -- chat looks more natural without the final "."
  stripQuotes = true,   -- remove the double quotes Whisper adds around words
  case = "normal",      -- "normal", "first" (lowercase the first letter) or "all" (lowercase, slang kept)
  debug = false,        -- print what each dictation was understood as
  fixNames = true,      -- correct misheard player names (whisper targets and message text)
  debugLog = false,     -- /yom debug log: save dictations and fixes for the app's debug recordings

  -- Chat whose speakers become known names (friends, guild, group and whispers always are).
  learnFrom = { "GUILD", "PARTY", "RAID", "SAY", "YELL", "CHANNEL:Trade", "CHANNEL:General", "CHANNEL:LookingForGroup" },

  -- Always-known names ("Girthquake Tremor"), and spoken nicknames -> name ("girth" = ...).
  -- The app also reads both from the saved file to help Whisper spell them.
  names = {},
  nicknames = {},
  -- Spelling hints for the app's Whisper (guild name, places, slang); not used by the addon.
  words = {},

  -- Spoken first word(s) -> target. CHANNEL:<name> matches joined channels by name prefix.
  channelWords = {
    ["guild"] = "GUILD", ["g"] = "GUILD",
    ["officer"] = "OFFICER",
    ["party"] = "PARTY",
    ["raid"] = "RAID",
    ["raid warning"] = "RAID_WARNING",
    ["say"] = "SAY",
    ["yell"] = "YELL",
    ["trade"] = "CHANNEL:Trade",
    ["general"] = "CHANNEL:General",
    ["lfg"] = "CHANNEL:LookingForGroup", ["looking for group"] = "CHANNEL:LookingForGroup",
    ["world"] = "CHANNEL:World",
    ["local defense"] = "CHANNEL:LocalDefense",
    ["whisper"] = "WHISPER", ["tell"] = "WHISPER",
    ["reply"] = "REPLY",
  },

  -- Said at the very end of a dictation.
  cancelWords = { "cancel", "never mind", "nevermind", "scratch that" },
  sendWords = { "send it" },

  -- Written in exactly this form however Whisper capitalizes them.
  slang = { "lol", "gg", "ty", "brb", "afk", "omw", "ns", "gz", "LFM", "LF1M", "LF2M", "LFG", "WTS", "WTB",
            "wtt", "LFW", "PST", "inv", "rez", "np", "mb", "omg", "idk", "imo", "ofc",
            "OOM", "AoE", "DPS", "BiS", "CC", "LF3M" },

  -- Case-insensitive whole-word fixes for how Whisper spells out abbreviations.
  corrections = {
    { "L F M", "LFM" }, { "LF 1 M", "LF1M" }, { "LF 2 M", "LF2M" }, { "L F G", "LFG" },
    { "D P S", "DPS" }, { "W T S", "WTS" }, { "W T B", "WTB" },
    { "A O E", "AoE" }, { "O O M", "OOM" }, { "B I S", "BiS" }, { "L F W", "LFW" }, { "W T T", "WTT" },
    { "P S T", "PST" }, { "L F 1 M", "LF1M" }, { "L F 2 M", "LF2M" }, { "LF 3 M", "LF3M" }, { "L F 3 M", "LF3M" },
    { "A F K", "afk" }, { "B R B", "brb" },
  },
  -- Raised when slang or corrections above gain entries: existing settings get the new ones once (Core).
  listsVersion = 1,

  -- What a /yom fix or an edit in the confirm box teaches: "ask" offers each "heard = written" pair
  -- (/yom learn saves it), "twice" saves a pair the second time it's seen, "auto" saves at once.
  learn = "ask",
}

local function words(text)
  local t = {}
  for w in text:gmatch("%S+") do t[#t + 1] = w end
  return t
end

-- Lowercase, letters/digits only: how spoken words are compared.
local function norm(w)
  return (w:lower():gsub("[^%w]", ""))
end

local function normWords(list)
  local t = {}
  for i, w in ipairs(list) do t[i] = norm(w) end
  return t
end

-- Does the normalized word list end with the phrase?
local function endsWith(nw, phrase)
  local pw = words(phrase:lower())
  if #pw == 0 or #pw > #nw then return false end
  for i = 1, #pw do
    if nw[#nw - #pw + i] ~= norm(pw[i]) then return false end
  end
  return true
end

local function anyEnds(nw, phrases)
  for _, p in ipairs(phrases or {}) do
    if endsWith(nw, p) then return #words(p) end
  end
  return nil
end

local function join(list, from, to)
  local t = {}
  for i = from, to or #list do t[#t + 1] = list[i] end
  return table.concat(t, " ")
end

-- "L F M" -> "%f[%w][lL]%s+[fF]%s+[mM]%f[%W]": case-insensitive, whole words, any spacing.
local function phrasePattern(s)
  local parts = {}
  for w in s:gmatch("%S+") do
    parts[#parts + 1] = w:gsub("%a", function(c) return "[" .. c:lower() .. c:upper() .. "]" end)
                         :gsub("([%^%$%(%)%%%.%+%-%*%?])", "%%%1")
  end
  return "%f[%w]" .. table.concat(parts, "%s+") .. "%f[%W]"
end

local function slangSet(cfg)
  local slang = {}
  for _, s in ipairs(cfg.slang or {}) do slang[s:lower()] = s end
  return slang
end

-- Corrections, slang spelling, quote marks and the final period. Letter case comes later
-- (ns.ApplyCase), after names are fixed: FixNames only looks at capitalized words.
function ns.Cleanup(text, cfg)
  -- Whisper puts quote marks around words for no reason; in chat they read like a bot.
  -- Straight and curly double quotes only: single ones are apostrophes too.
  if cfg.stripQuotes then
    text = text:gsub("\"", ""):gsub("\226\128\156", ""):gsub("\226\128\157", "")
  end
  for _, pair in ipairs(cfg.corrections or {}) do
    text = text:gsub(phrasePattern(pair[1]), (pair[2]:gsub("%%", "%%%%")))
  end

  local slang = slangSet(cfg)
  local out = {}
  for _, w in ipairs(words(text)) do
    local pre, core, post = w:match("^(%p*)(.-)(%p*)$")
    local s = slang[core:lower()]
    out[#out + 1] = s and (pre .. s .. post) or w
  end
  text = table.concat(out, " ")

  if cfg.stripPeriod and text:sub(-1) == "." and text:sub(-2) ~= ".." then
    text = text:sub(1, -2)
  end
  return text
end

--[[ ApplyCase(text, cfg) -> text
  cfg.case: "normal" leaves the text alone; "first" lowercases the first letter; "all" lowercases
  every word, names included. Slang keeps its own spelling either way ("LFM", "DPS"). Runs last,
  after FixNames, which needs the capitals to find names. ]]
function ns.ApplyCase(text, cfg)
  local case = cfg.case or "normal"
  if case ~= "first" and case ~= "all" then return text end
  local slang = slangSet(cfg)
  local out = {}
  for i, w in ipairs(words(text)) do
    local core = w:match("^%p*(.-)%p*$")
    if not slang[core:lower()] then
      if case == "all" then w = w:lower()
      elseif i == 1 then w = w:gsub("^(%p*)(%u)", function(p, c) return p .. c:lower() end) end
    end
    out[#out + 1] = w
  end
  return table.concat(out, " ")
end

local function bare(s) return (s:gsub("^%p+", ""):gsub("%p+$", "")) end

--[[ DiffPairs(heard, meant) -> pairs, slang
  What a correction teaches. The two texts are lined up word by word (longest common run of words,
  compared without case or punctuation); each stretch that differs on both sides is a pair
  { heard, written } for the corrections list, and a word that only changed case (not the first
  word, which is capitalized anyway) goes to slang. Words only added or only removed teach nothing.
  Nothing at all comes back when no word survived or a stretch is over 4 words: that's a
  rewording, not a mishearing. ]]
function ns.DiffPairs(heard, meant)
  local a, b = words(heard or ""), words(meant or "")
  local na, nb = normWords(a), normWords(b)
  local L = {} -- L[i][j]: longest common run of a[i..] and b[j..]
  for i = #a + 1, 1, -1 do
    L[i] = {}
    for j = #b + 1, 1, -1 do
      if i > #a or j > #b then L[i][j] = 0
      elseif na[i] == nb[j] then L[i][j] = L[i + 1][j + 1] + 1
      else L[i][j] = math.max(L[i + 1][j], L[i][j + 1]) end
    end
  end
  if L[1][1] == 0 then return {}, {} end

  local found, slang, h, m, tooLong = {}, {}, {}, {}, false
  local function flush()
    if #h > 4 or #m > 4 then tooLong = true end
    local hs, ms = bare(table.concat(h, " ")), bare(table.concat(m, " "))
    if hs ~= "" and ms ~= "" then found[#found + 1] = { hs, ms } end
    h, m = {}, {}
  end
  local i, j = 1, 1
  while i <= #a or j <= #b do
    if i <= #a and j <= #b and na[i] == nb[j] then
      flush()
      if j > 1 and bare(a[i]) ~= bare(b[j]) then slang[#slang + 1] = bare(b[j]) end
      i, j = i + 1, j + 1
    elseif j > #b or (i <= #a and L[i + 1][j] >= L[i][j + 1]) then
      h[#h + 1] = a[i]; i = i + 1
    else
      m[#m + 1] = b[j]; j = j + 1
    end
  end
  flush()
  if tooLong then return {}, {} end
  return found, slang
end

-- Endings stripped before an exact match ("Replying" -> "reply", "Replied" -> "reply").
local ENDINGS = { { "ing", "" }, { "ied", "y" }, { "ies", "y" }, { "ed", "" }, { "s", "" } }

--[[ A misheard single-word channel word: the stripped word matched exactly, else the closest
  word by sound (ns.SoundDistance: a letter swapped for one that sounds alike is a quarter of an
  edit) within 1 (4-6 letters heard) or 2 (7+). `loose` (a channel word is required, so the first
  word must be one) allows half an edit more: "cardi" is 1.5 from "party". With a fallback channel
  that would take ordinary first words ("Wait, ..." is 1.25 from "raid"). Words of 3 letters or
  fewer must be exact. Two different targets equally close -> no match.
  Returns target, the channel word, and true when only the sound made it a match. ]]
local function fuzzyChannel(heard, channelWords, loose)
  for _, e in ipairs(ENDINGS) do
    local base = heard:match("^(.+)" .. e[1] .. "$")
    if base and #base >= 2 and channelWords[base .. e[2]] then return channelWords[base .. e[2]], base .. e[2] end
  end
  if #heard <= 3 then return nil end
  local spelling = #heard <= 6 and 1 or 2
  local limit = spelling + (loose and 0.5 or 0)
  local best, bestWord, bestD, tie
  for word, t in pairs(channelWords) do
    if not word:find(" ") then
      local d = ns.SoundDistance(heard, word)
      if d <= limit then
        if not bestD or d < bestD then best, bestWord, bestD, tie = t, word, d, false
        elseif d == bestD and t ~= best then tie = true end
      end
    end
  end
  if tie or not best then return nil end
  return best, bestWord, ns.Distance(heard, bestWord) > spelling
end

--[[ Parse(text, cfg) returns one of:
  { kind = "empty" }
  { kind = "cancel" }
  { kind = "error", message = "..." }
  { kind = "message", target = "GUILD" | "CHANNEL:Trade" | "WHISPER:Name" | "REPLY" | "EMOTE" | nil,
    text = "...", force = true|nil,        -- target nil = no channel word said (use default)
    fuzzy = "Gild -> guild" | nil,         -- set when the channel word was misheard; ends in
                                           -- " (by sound)" when the spelling alone was too far off
    restWords = 3, sendWords = 0 }         -- heard words in the message and in a trailing "send it"
]]
function ns.Parse(text, cfg)
  local w = words(text or "")
  if #w == 0 then return { kind = "empty" } end
  local nw = normWords(w)

  if anyEnds(nw, cfg.cancelWords) then return { kind = "cancel" } end

  local force
  local n = anyEnds(nw, cfg.sendWords)
  local sent = n or 0
  if n then
    force = true
    for _ = 1, n do table.remove(w); table.remove(nw) end
    if #w == 0 then return { kind = "empty" } end
  end

  -- "Slash dance" never reaches the addon: the app types "/dance" itself, because addons
  -- can't perform emotes on this client. "Emote <text>" is a custom /e message.
  if nw[1] == "emote" and #w > 1 then
    return { kind = "message", target = "EMOTE", text = ns.Cleanup(join(w, 2), cfg), force = force,
             restWords = #w - 1, sendWords = sent }
  end

  -- Channel word(s): longest match first, up to three words.
  local target, used
  for k = math.min(3, #nw), 1, -1 do
    local t = (cfg.channelWords or {})[join(nw, 1, k)]
    if t then target, used = t, k; break end
  end

  -- A misheard channel word. Normally only before punctuation ("Gild, ..."), which is how Whisper
  -- writes a word you paused on, so an ordinary first word ("Sad to hear") is left alone. With no
  -- fallback channel every message starts with a channel word, so any first word is tried.
  local fuzzy
  if not target and nw[1] ~= "" and (cfg.default == "none" or w[1]:find("[,.:;!?]$")) then
    local t, word, bySound = fuzzyChannel(nw[1], cfg.channelWords or {}, cfg.default == "none")
    if t then
      target, used = t, 1
      fuzzy = w[1]:gsub("%p+$", "") .. " -> " .. word .. (bySound and " (by sound)" or "")
    end
  end

  if not target and cfg.default == "none" then
    return { kind = "error", message = "Start with a channel word (\"Guild, ...\"). Heard: \"" .. text .. "\"" }
  end

  if target == "WHISPER" then
    -- Name and message are split again by Core once it knows the players' names.
    local after = { (unpack or table.unpack)(w, used + 1) }
    local name, rest = ns.PickWhisper(after, nil, cfg.nicknames)
    if not name then return { kind = "error", message = "Whisper who? Say the name right after \"whisper\"." } end
    if rest == "" then return { kind = "error", message = "Nothing to send after the channel word." } end
    return { kind = "message", target = "WHISPER:" .. name, text = ns.Cleanup(rest, cfg), force = force,
             whisperWords = after, fuzzy = fuzzy, restWords = #words(rest), sendWords = sent }
  end

  local rest = join(w, (used or 0) + 1)
  if rest == "" then return { kind = "error", message = "Nothing to send after the channel word." } end
  return { kind = "message", target = target, text = ns.Cleanup(rest, cfg), force = force, fuzzy = fuzzy,
           restWords = #w - (used or 0), sendWords = sent }
end

-- "guild" -> "GUILD"; "channel:Trade" -> "CHANNEL:Trade" (channel names keep their case).
-- Exposed for the debug log, which splits what was heard the same way.
ns.Words = words

function ns.NormTarget(s)
  local name = s:match("^[Cc][Hh][Aa][Nn][Nn][Ee][Ll]:(.+)$")
  return name and ("CHANNEL:" .. name) or s:upper()
end

local function trim(s) return (s:gsub("^%s+", ""):gsub("%s+$", "")) end

--[[ Settings lists <-> editable text, one entry per line.
  kind "map":   { ["raid warning"] = "RAID_WARNING" }  <->  "raid warning = RAID_WARNING"  (sorted)
  kind "pairs": { { "L F M", "LFM" } }                 <->  "L F M = LFM"
  kind "list":  { "cancel" }                           <->  "cancel"
]]
function ns.ToLines(value, kind)
  local lines = {}
  if kind == "map" then
    local keys = {}
    for k in pairs(value or {}) do keys[#keys + 1] = k end
    table.sort(keys)
    for _, k in ipairs(keys) do lines[#lines + 1] = k .. " = " .. value[k] end
  elseif kind == "pairs" then
    for _, p in ipairs(value or {}) do lines[#lines + 1] = p[1] .. " = " .. p[2] end
  else
    for _, v in ipairs(value or {}) do lines[#lines + 1] = v end
  end
  return table.concat(lines, "\n")
end

-- Blank lines and "map"/"pairs" lines without "=" are skipped. Map keys (spoken words) are
-- lowercased; valueFn, if given, normalizes map values (e.g. ns.NormTarget).
function ns.FromLines(text, kind, valueFn)
  local out = {}
  for line in (text or ""):gmatch("[^\r\n]+") do
    line = trim(line)
    if line ~= "" then
      if kind == "list" then
        out[#out + 1] = line
      else
        local k, v = line:match("^(.-)%s*=%s*(.-)$")
        if k and k ~= "" and v ~= "" then
          if kind == "map" then
            out[k:lower()] = valueFn and valueFn(v) or v
          else
            out[#out + 1] = { k, v }
          end
        end
      end
    end
  end
  return out
end

-- Chats a target can name, by what it's for: sending a message, or learning who talks there.
-- CHANNEL:<name> is accepted by both.
local TARGETS = {
  send = { GUILD = true, OFFICER = true, PARTY = true, RAID = true, RAID_WARNING = true, SAY = true,
           YELL = true, EMOTE = true, WHISPER = true, REPLY = true, INSTANCE_CHAT = true },
  learn = { GUILD = true, PARTY = true, RAID = true, SAY = true, YELL = true, WHISPER = true },
}

-- True for a chat a message can be sent to by its name (GUILD, SAY, ...), not counting CHANNEL:<name>.
function ns.IsSendChat(kind) return TARGETS.send[kind] == true end

local function badTarget(value, chats)
  local t = ns.NormTarget(trim(value))
  local kind, arg = t:match("^([%u_]+):?(.*)$")
  if kind == "CHANNEL" then return arg == "" end
  return not (kind and chats[kind])
end

--[[ CheckLines(text, kind, opts) -> problems
  What the list editor shows under its box: lines that would be dropped on save, or wouldn't do
  what they look like. kind as in FromLines. opts (optional):
    format  - how a line is written, for the message ("what you say = where it goes")
    targets - "send" or "learn": the map's values ("send") or the list's entries ("learn") must be
              chats of that kind
  Each problem: { line = n, text = message, warn = true for ones that don't block saving }.
  A word said twice in a map is a warning: the later line wins, as FromLines keeps it. ]]
function ns.CheckLines(text, kind, opts)
  opts = opts or {}
  local chats = opts.targets and TARGETS[opts.targets]
  local problems, seen, n = {}, {}, 0
  local function add(msg, warn) problems[#problems + 1] = { line = n, text = msg, warn = warn } end
  for line in ((text or "") .. "\n"):gmatch("([^\n]*)\n") do
    n = n + 1
    line = trim(line:gsub("\r", ""))
    if line ~= "" then
      if kind == "list" then
        if chats and badTarget(line, chats) then add("\"" .. line .. "\" isn't a chat names can be learned from.") end
      else
        local k, v = line:match("^(.-)%s*=%s*(.-)$")
        if not k or k == "" or v == "" then
          add("\"" .. line .. "\" needs both sides of the =" .. (opts.format and (" (" .. opts.format .. ")") or "") .. ".")
        elseif chats and badTarget(v, chats) then
          add("\"" .. v .. "\" isn't a chat. Use GUILD, PARTY, RAID, SAY, WHISPER, REPLY ... or CHANNEL: and a name.")
        elseif kind == "map" then
          local key = k:lower()
          if seen[key] then add("\"" .. key .. "\" is also on line " .. seen[key] .. "; this line wins.", true) end
          seen[key] = n
        end
      end
    end
  end
  return problems
end

---------------------------------------------------------------------------------------------
-- Player names. On Forever every character has a first name and a surname, which the client
-- reports where other versions put the realm: "Girthquake Tremor" in rosters and chat, or
-- UnitName -> "Girthquake", "Tremor". Matching is on lowercase letters; names keep their
-- real spelling.

-- Levenshtein, plus swapped neighbours ("termor"/"tremor") as one edit. `swap(x, y)`, when given,
-- is the cost of writing letter y for a different letter x (1 without it).
local function distance(a, b, swap)
  local d = {}
  for i = 0, #a do d[i] = { [0] = i } end
  for j = 0, #b do d[0][j] = j end
  for i = 1, #a do
    for j = 1, #b do
      local x, y = a:sub(i, i), b:sub(j, j)
      local cost = (x == y) and 0 or (swap and swap(x, y) or 1)
      d[i][j] = math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + cost)
      if i > 1 and j > 1 and a:sub(i, i) == b:sub(j - 1, j - 1) and a:sub(i - 1, i - 1) == b:sub(j, j) then
        d[i][j] = math.min(d[i][j], d[i - 2][j - 2] + 1)
      end
    end
  end
  return d[#a][#b]
end
ns.Distance = distance

-- Letters a speech engine writes for one another because they sound alike: the groups of Editex
-- (Zobel & Dart, 1996), with g added to c/k/q. A letter can be in two groups (c: "cat", "cell").
local SOUND_GROUPS = { "aeiouy", "bp", "cgkq", "dt", "lr", "mn", "gj", "fpv", "sxz", "csz" }
local function soundSwap(x, y)
  for _, g in ipairs(SOUND_GROUPS) do
    if g:find(x, 1, true) and g:find(y, 1, true) then return 0.25 end
  end
  return 1
end

-- Distance by sound, for lowercase words: "pardi"/"party" 0.5, "cardi"/"party" 1.5, "cardi"/"raid" 3.
function ns.SoundDistance(a, b) return distance(a, b, soundSwap) end

-- Letters only, lowercase; UTF-8 bytes (accented letters) are kept.
local function key(s) return (s:lower():gsub("[^%a\128-\255]", "")) end

-- "Girthquake Tremor-EU" / "Girthquake Tremor" / "Girthquake-Tremor" -> "Girthquake", "Tremor"
-- (on other clients the second part is a realm, which matching then treats the same way).
function ns.SplitName(full)
  if full:find(" ") then
    local first, rest = (full:gsub("%-.*$", "")):match("^(%S+)%s+(.+)$")
    return first or full, rest
  end
  local first, rest = full:match("^([^%-]+)%-?(.*)$")
  return first or full, (rest ~= "" and rest or nil)
end

-- How far a heard word may be from a name. Whisper targets can be further off than words in
-- the message, where a near miss would rewrite an ordinary word. A sentence's first word is
-- capitalized anyway, so only near-certain matches on longer words count there.
local function allowed(len, mode)
  if mode == "whisper" then return len <= 4 and 1 or (len <= 7 and 2 or 3) end
  if mode == "start" then return len < 5 and 0 or 1 end
  return len < 4 and 0 or (len <= 6 and 1 or 2)
end

--[[ MatchName(heard, names, mode) -> name, ties
  heard: one word (matched to first names) or "First Surname" (matched to full names).
  names: names as the game writes them. mode: "whisper" (loosest), "text" (a capitalized word
  in the message), "start" (first word of a sentence); outside whispers the first letter must
  agree too. Returns the single closest name within the allowed distance, or nil plus the tied
  names when different names are equally close (two "Girthquake"s with different surnames). ]]
function ns.MatchName(heard, names, mode)
  local loose = mode == "whisper"
  local twoWords = heard:find("%S%s+%S") ~= nil
  local h = key(heard)
  if h == "" then return nil end
  local limit = allowed(#h, mode)
  local best, bestD, ties = nil, limit + 1, {}
  for _, full in ipairs(names or {}) do
    local first, surname = ns.SplitName(full)
    local n = twoWords and key(first .. (surname or "")) or key(first)
    if twoWords and n == h then return full end
    -- Two words heard are "First Surname": a name without one would take the message's first word
    -- ("Thrall hi" is two letters from "Thrall").
    if math.abs(#n - #h) <= limit and (loose or n:sub(1, 1) == h:sub(1, 1)) and (surname or not twoWords) then
      local d = distance(h, n)
      if d < bestD then best, bestD, ties = full, d, { full }
      elseif best and d == bestD and full ~= best then ties[#ties + 1] = full end
    end
  end
  if #ties > 1 then return nil, ties end
  return best
end

local function cleanName(w) return (w:gsub("[^%w'\128-\255]", "")) end
local function title(w) return w:sub(1, 1):upper() .. w:sub(2):lower() end

--[[ PickWhisper(words, names) -> name, rest   or   nil, nil, ties
  words: what followed "whisper". With known names, "First Surname" is tried first, then the
  first name alone. Without a match, the surname is assumed to be there when the second word
  ends the name with punctuation ("Girthquake Tremor, hi") and the first word doesn't. ]]
function ns.PickWhisper(ws, names, nicknames)
  if not ws[1] or cleanName(ws[1]) == "" then return nil end
  local one = cleanName(ws[1])
  local two = ws[2] and cleanName(ws[2]) ~= "" and (one .. " " .. cleanName(ws[2])) or nil
  -- Nicknames are exact (any case): "whisper Girth" or "whisper big girth".
  for k, n in pairs(nicknames or {}) do
    if two and key(k) == key(two) and k:find(" ") then return n, join(ws, 3) end
  end
  for k, n in pairs(nicknames or {}) do
    if key(k) == key(one) and not k:find(" ") then return n, join(ws, 2) end
  end
  if names then
    if two then
      local n = ns.MatchName(two, names, "whisper")
      if n then return n, join(ws, 3) end
    end
    local n, ties = ns.MatchName(one, names, "whisper")
    if ties then return nil, nil, ties end
    if n then
      -- "Earthquake Termor": first name matched alone; a near-surname second word is the name too.
      local _, surname = ns.SplitName(n)
      if two and surname and ns.MatchName(cleanName(ws[2]), { surname }, "whisper") then return n, join(ws, 3) end
      return n, join(ws, 2)
    end
  end
  if two and not ws[1]:find("%p$") and ws[2]:find("[,.:;!?]$") then
    return title(one) .. " " .. title(cleanName(ws[2])), join(ws, 3)
  end
  return title(one), join(ws, 2)
end

--[[ WhisperCandidates(words, names, from, max) -> { { name, d, from }, ... }
  For the debug log only: the known names whose first name is closest to the first word after
  "whisper", however far (PickWhisper stops at its limit), closest first and in known-names order
  on equal distance. Shows how near the right name was when a whisper went wrong. ]]
function ns.WhisperCandidates(ws, names, from, max)
  local h = ws[1] and key(cleanName(ws[1])) or ""
  if h == "" then return {} end
  local list = {}
  for i, full in ipairs(names or {}) do
    local first = ns.SplitName(full)
    list[#list + 1] = { name = full, d = distance(h, key(first)), from = from and from[full], i = i }
  end
  table.sort(list, function(a, b) if a.d ~= b.d then return a.d < b.d end return a.i < b.i end)
  for i = #list, (max or 5) + 1, -1 do list[i] = nil end
  for _, c in ipairs(list) do c.i = nil end
  return list
end

-- Correct capitalized words in the message that are close to part of a known name (a first
-- name or a surname); ties are left alone. Returns the new text and "heard -> name" changes.
function ns.FixNames(text, names)
  local parts, seen = {}, {}
  for _, full in ipairs(names or {}) do
    local first, surname = ns.SplitName(full)
    for _, p in ipairs({ first, surname or false }) do
      if p and not p:find(" ") and not seen[p] then seen[p] = true; parts[#parts + 1] = p end
    end
  end
  local out, changes, sentenceStart = {}, {}, true
  for _, w in ipairs(words(text)) do
    local pre, core, post = w:match("^(%p*)(.-)(%p*)$")
    local base, poss = core:match("^(.-)('s)$")
    base = base or core
    if base:match("^%u%l") then
      local name = ns.MatchName(base, parts, sentenceStart and "start" or "text")
      if name and name ~= base then
        changes[#changes + 1] = base .. " -> " .. name
        w = pre .. name .. (poss or "") .. post
      end
    end
    out[#out + 1] = w
    sentenceStart = post:find("[%.!?]") ~= nil
  end
  return table.concat(out, " "), changes
end

-- Split at spaces into pieces of at most max bytes (WoW's limit is 255).
-- shortcut: a single word longer than max is cut at a byte boundary, which can split a UTF-8 character.
function ns.Split(text, max)
  max = max or 255
  local parts, cur = {}, ""
  for _, w in ipairs(words(text)) do
    while #w > 0 do
      local room = (#cur == 0) and max or (max - #cur - 1)
      if #w <= room then
        cur = (#cur == 0) and w or (cur .. " " .. w)
        w = ""
      elseif #cur > 0 then
        parts[#parts + 1] = cur; cur = ""
      else
        parts[#parts + 1] = w:sub(1, max); w = w:sub(max + 1)
      end
    end
  end
  if #cur > 0 then parts[#parts + 1] = cur end
  return parts
end
