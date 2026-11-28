-- The /reload reminder (OpenChat.lua): shown at login only when the key on disk, which is what the app
-- reads, isn't the key just bound. Its own spec because it is shown once per load of the addon.
local failures = {}
local function eq(actual, expected, what)
  if actual ~= expected then
    failures[#failures + 1] = what .. ": expected [" .. tostring(expected) .. "] got [" .. tostring(actual) .. "]"
  end
end
local function reminded()
  for _, m in ipairs(Said) do if m:find("type /reload once", 1, true) then return true end end
  return false
end
local KEY, OLD = "ALT-CTRL-SHIFT-F7", "ALT-CTRL-SHIFT-F22"

-- A /reload or a later login: the key is already on disk, so nothing to say.
YapOMaticDB = { openKey = KEY }
Fire("ADDON_LOADED", "YapOMatic")
Fire("PLAYER_LOGIN")
eq(YapOMaticDB.openKey, KEY, "bound")
eq(reminded(), false, "key already on disk: no reminder")

-- A /reload in combat: binding waits for the fight to end, and so does the check.
InCombat = true
Fire("PLAYER_LOGIN")
eq(reminded(), false, "in combat: no reminder yet")
InCombat = false
Fire("PLAYER_REGEN_ENABLED")
eq(reminded(), false, "after combat, same key as on disk: no reminder")

-- On disk is another key than the one bound (F22 from 0.31.3, F7 now): the app is out of date.
YapOMaticDB.openKey = OLD
Fire("PLAYER_LOGIN")
eq(YapOMaticDB.openKey, KEY, "F7 bound")
eq(reminded(), true, "key on disk differs: reminder")

if #failures > 0 then error(table.concat(failures, "\n"), 0) end
return "ok"
