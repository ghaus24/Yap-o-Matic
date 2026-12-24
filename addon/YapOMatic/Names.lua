-- Names the player is likely to say, gathered live from the game: the lists are rebuilt from the
-- client each dictation, plus recent speakers kept in memory. At logout and /reload friends and guild
-- are saved for the app (ns.ExportKnown).
local _, ns = ...

-- Two lists, most recent first ({ name = "Thrall-Realm", from = "CHANNEL:Trade" }): people talking in the chats
-- under Learn names from, and people who did something to us (whispers, invites, duels, trades, leaving the
-- group). Apart, so a busy Trade chat can't push out someone who whispered you a while ago.
local MAX_SPEAKERS, MAX_CONTACTS = 100, 50
local speakers, contacts = {}, {}
local INTERACTED -- which `from`s are contacts; set below

-- Chat payloads can be secret values on this client (e.g. in instances); skip those.
local function plain(v)
  if issecretvalue and issecretvalue(v) then return nil end
  if type(v) == "string" and v ~= "" then return v end
end

local function remember(name, from)
  name = plain(name)
  if not name then return end
  local list, max = speakers, MAX_SPEAKERS
  if INTERACTED[from] then list, max = contacts, MAX_CONTACTS end
  for i, s in ipairs(list) do
    if s.name == name then table.remove(list, i); break end
  end
  table.insert(list, 1, { name = name, from = from })
  if #list > max then list[#list] = nil end
end

-- Event -> the learnFrom entry it counts as ("CHANNEL" is resolved per message).
local SOURCES = {
  CHAT_MSG_GUILD = "GUILD", CHAT_MSG_OFFICER = "GUILD",
  CHAT_MSG_PARTY = "PARTY", CHAT_MSG_PARTY_LEADER = "PARTY",
  CHAT_MSG_RAID = "RAID", CHAT_MSG_RAID_LEADER = "RAID", CHAT_MSG_RAID_WARNING = "RAID",
  CHAT_MSG_SAY = "SAY", CHAT_MSG_YELL = "YELL",
  CHAT_MSG_WHISPER = "WHISPER", CHAT_MSG_WHISPER_INFORM = "WHISPER",
  CHAT_MSG_CHANNEL = "CHANNEL",
}

-- Players who just did something to us, by the event that says so: the name is its first argument.
-- Kept whatever learnFrom says, and matched right after recent whisperers.
local INTERACTIONS = {
  PARTY_INVITE_REQUEST = "invite", GUILD_INVITE_REQUEST = "guild invite",
  DUEL_REQUESTED = "duel", TRADE_REQUEST = "trade",
}
INTERACTED = { WHISPER = true, LEFT_GROUP = true }
for _, kind in pairs(INTERACTIONS) do INTERACTED[kind:upper()] = true end

-- On Forever UnitName's realm slot holds the surname; rosters, chat and Battle.net already
-- write "First Surname".
local function join(name, surname)
  if plain(name) and plain(surname) then return name .. " " .. surname end
  return name
end

local function groupMembers()
  local names = {}
  local prefix = (IsInRaid and IsInRaid()) and "raid" or "party"
  for i = 1, (GetNumGroupMembers and GetNumGroupMembers() or 0) do
    local n = plain(join(UnitName(prefix .. i)))
    if n then names[#names + 1] = n end
  end
  return names
end

-- Is this chat in the user's learnFrom list? Channels match by name prefix, like sending does.
local function wanted(from, channelName)
  if from == "WHISPER" then return true end
  local db = ns.GetDB()
  for _, t in ipairs(db and db.learnFrom or {}) do
    t = ns.NormTarget(t)
    if from == "CHANNEL" then
      local want = t:match("^CHANNEL:(.+)$")
      if want and channelName and channelName:lower():find(want:lower(), 1, true) == 1 then return true end
    elseif t == from then
      return true
    end
  end
  return false
end

-- Group members at the last roster change, so those who leave are remembered.
local lastGroup = {}
local function rosterChanged()
  local now, still = groupMembers(), {}
  for _, n in ipairs(now) do still[n] = true end
  for _, n in ipairs(lastGroup) do if not still[n] then remember(n, "LEFT_GROUP") end end
  lastGroup = now
end

local events = CreateFrame("Frame")
for event in pairs(SOURCES) do events:RegisterEvent(event) end
-- Not every client has every interaction event; one it lacks must not stop the addon loading.
-- ns.InteractionEvents says which registered and what each has seen, for /yom names.
local INTERACTION_EVENTS = { "PARTY_INVITE_REQUEST", "GUILD_INVITE_REQUEST", "DUEL_REQUESTED", "TRADE_REQUEST",
  "TRADE_SHOW", "GROUP_ROSTER_UPDATE" }
ns.InteractionEvents = {}
for _, event in ipairs(INTERACTION_EVENTS) do
  ns.InteractionEvents[#ns.InteractionEvents + 1] =
    { event = event, registered = pcall(events.RegisterEvent, events, event), count = 0 }
end
local function saw(event, name)
  for _, e in ipairs(ns.InteractionEvents) do
    if e.event == event then e.count = e.count + 1; e.last = plain(name) or e.last end
  end
end
events:RegisterEvent("PLAYER_ENTERING_WORLD")
events:RegisterEvent("PLAYER_LOGOUT")
events:SetScript("OnEvent", function(_, event, ...)
  if INTERACTIONS[event] then saw(event, (...)); remember((...), INTERACTIONS[event]:upper()); return end
  if event == "TRADE_SHOW" then -- the trade partner
    local name = join(UnitName("npc")); saw(event, name); remember(name, "TRADE"); return
  end
  if event == "GROUP_ROSTER_UPDATE" then saw(event); pcall(rosterChanged); return end
  local _, sender, _, channelLabel, _, _, _, _, channelBase = ...
  if event == "PLAYER_LOGOUT" then
    pcall(ns.ExportKnown) -- never in the way of logging out
    return
  end
  if event == "PLAYER_ENTERING_WORLD" then
    pcall(function() lastGroup = groupMembers() end)
    -- Ask the server for the guild roster so GetGuildRosterInfo has names.
    if C_GuildInfo and C_GuildInfo.GuildRoster then pcall(C_GuildInfo.GuildRoster)
    elseif GuildRoster then pcall(GuildRoster) end
    return
  end
  local from = SOURCES[event]
  local channelName
  if from == "CHANNEL" then
    channelName = plain(channelBase) or (plain(channelLabel) and channelLabel:gsub("^%d+%.%s*", ""))
  end
  if wanted(from, channelName) then remember(sender, from) end
end)

-- The sources that outlast a session, shared with ns.ExportKnown.
local function addFriends(add)
  if not (C_FriendList and C_FriendList.GetNumFriends) then return end
  for i = 1, C_FriendList.GetNumFriends() do
    local info = C_FriendList.GetFriendInfoByIndex(i)
    add(info and info.name, "friend")
  end
end

local function addBattleNet(add)
  if not (BNGetNumFriends and C_BattleNet and C_BattleNet.GetFriendNumGameAccounts) then return end
  for i = 1, BNGetNumFriends() do
    for j = 1, C_BattleNet.GetFriendNumGameAccounts(i) do
      local g = C_BattleNet.GetFriendGameAccountInfo(i, j)
      -- characterName is already "First Surname"; realmName is a server ID ("CAMWOWXX1Realm0PvP").
      if g and g.clientProgram == "WoW" then add(g.characterName, "battle.net") end
    end
  end
end

local function addGuild(add)
  if not (IsInGuild and IsInGuild() and GetNumGuildMembers) then return end
  for i = 1, GetNumGuildMembers() do add((GetGuildRosterInfo(i)), "guild") end
end

-- The current target's name ("First Surname") when it's a player, else nil: the debug log's whisper test
-- takes it as whom a whisper was meant for.
function ns.TargetName()
  if UnitIsPlayer and UnitIsPlayer("target") then return plain(join(UnitName("target"))) end
end

-- Every known name, most likely first, without duplicates (however a list capitalizes it: a nickname
-- typed "MoMana" is the game's "Momana"); from[name] says where it came from.
-- Each source is read under pcall: one API failing must not stop the dictation.
function ns.KnownNames()
  local list, seen, from = {}, {}, {}
  local function add(name, source)
    name = plain(name)
    if name and not seen[name:lower()] then seen[name:lower()] = true; list[#list + 1] = name; from[name] = source end
  end
  local function source(label, fn)
    local ok, err = pcall(fn)
    if not ok then from["!" .. label] = tostring(err) end
  end

  source("group", function()
    for _, n in ipairs(groupMembers()) do add(n, "group") end
  end)
  source("target", function()
    if UnitIsPlayer and UnitIsPlayer("target") then add(join(UnitName("target")), "target") end
  end)
  local db = ns.GetDB() or {}
  for _, n in ipairs(db.names or {}) do add(n, "your list") end
  for _, n in pairs(db.nicknames or {}) do add(n, "nickname") end
  -- Whispers, invites, duels, trades and those who just left the group, most recent first.
  for _, s in ipairs(contacts) do add(s.name, (s.from:lower():gsub("_", " "))) end
  source("friends", function() addFriends(add) end)
  source("battle.net", function() addBattleNet(add) end)
  source("guild", function() addGuild(add) end)
  for _, s in ipairs(speakers) do add(s.name, s.from:lower()) end
  return list, from
end

-- Saves this character's friends (and Battle.net friends) and guild for the app, which hints them to
-- its speech engine: YapOMaticKnown (SavedVariablesPerCharacter, so each character's guild stays its
-- own). WoW writes it only at logout and /reload, so only lists that outlast a session are worth saving;
-- group, target and chat names would be stale by then, and the live matching here covers them.
function ns.ExportKnown()
  local out = { friends = {}, guild = {}, savedAt = time and time() or 0 }
  local function into(list)
    local seen = {}
    return function(name)
      name = plain(name)
      if name and not seen[name] then seen[name] = true; list[#list + 1] = name end
    end
  end
  local friends = into(out.friends)
  pcall(addFriends, friends)
  pcall(addBattleNet, friends)
  pcall(addGuild, into(out.guild))
  YapOMaticKnown = out
  return out
end
