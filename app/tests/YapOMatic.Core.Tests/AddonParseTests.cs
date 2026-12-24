using MoonSharp.Interpreter;

namespace YapOMatic.Core.Tests;

/// <summary>Runs the addon's Lua parser tests (addon/tests/parse_spec.lua) in MoonSharp.</summary>
public class AddonParseTests
{
    static string RepoFile(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var p = Path.Combine(dir.FullName, relative);
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException(relative);
    }

    [Fact]
    public void Parse_spec_passes()
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);
        var ns = new Table(script);

        // WoW calls each addon file as a chunk with (addonName, namespaceTable).
        var parse = script.LoadString(File.ReadAllText(RepoFile(Path.Combine("addon", "YapOMatic", "Parse.lua"))), null, "Parse.lua");
        script.Call(parse, "YapOMatic", ns);
        script.Globals["ns"] = ns;

        RunSpec(script, "parse_spec.lua");
    }

    // Just enough of the WoW API for Core.lua: frames record scripts/text, sends and emotes are captured.
    const string WowStubs = """
        Sent, Emoted, Handlers = {}, {}, {}
        local frame
        function frame()
          local f = { scripts = {}, text = "" }
          -- Unknown methods are no-ops that return a stub (CreateFontString etc.).
          setmetatable(f, { __index = function() return function() return frame() end end })
          f.SetScript = function(self, name, fn) self.scripts[name] = fn end
          f.HookScript = f.SetScript
          f.GetScript = function(self, name) return self.scripts[name] end
          f.SetChecked = function(self, v) self.checked = v end
          f.GetChecked = function(self) return self.checked end
          f.IsVisible = function(self) return self.shown end
          f.SetText = function(self, t) self.text = t end
          f.GetText = function(self) return self.text end
          f.RegisterEvent = function(self, e) Handlers[e] = Handlers[e] or {}; table.insert(Handlers[e], self) end
          -- DropdownButton: Menu() builds the choices as { text, isSelected(), select() }.
          f.SetupMenu = function(self, gen) self.menuGen = gen end
          f.Menu = function(self)
            local items = {}
            self.menuGen(self, { CreateRadio = function(_, text, isSel, sel) items[#items + 1] = { text = text, isSelected = isSel, select = sel } end })
            return items
          end
          return f
        end
        AllFrames, ScrollBoxes, UISpecialFrames = {}, {}, {}
        ScrollUtil = { RegisterScrollBoxWithScrollBar = function() end, AddManagedScrollBarVisibilityBehavior = function() end }
        function CreateFrame(kind, name, parent, template)
          local f = frame(); AllFrames[#AllFrames + 1] = f
          f.parent = parent
          if name then _G[name] = f end
          if kind == "EditBox" and not ConfirmBox then ConfirmBox = f end
          if template == "ScrollingEditBoxTemplate" then
            f.GetEditBox = function(self) return self end
            -- Its scroll box: extent (can it scroll?) and pct (0 top .. 1 bottom) are set by the test.
            local box = frame(); box.extent, box.pct = false, 0
            box.HasScrollableExtent = function(self) return self.extent end
            box.GetScrollPercentage = function(self) return self.pct end
            box.SetScript(box, "OnMouseWheel", function(self, delta) self.wheeled = delta end)
            ScrollBoxes[#ScrollBoxes + 1] = box
            f.GetScrollBox = function() return box end
          end
          if kind == "ScrollFrame" then
            PageScroll = f; f.vscroll = 0
            f.GetVerticalScroll = function(self) return self.vscroll end
            f.SetVerticalScroll = function(self, v) self.vscroll = v end
            f.GetVerticalScrollRange = function() return 500 end
          end
          return f
        end
        function Fire(event, ...) for _, f in ipairs(Handlers[event] or {}) do f.scripts.OnEvent(f, event, ...) end end
        Roster = { "Thrall Earthen", "Sylvanas Windrunner", "Rexxar Beastly", "Girthquake Stone" }
        -- Battle.net friend, as Forever reports it (realmName is a server ID, not a surname).
        function BNGetNumFriends() return 1 end
        C_BattleNet = {
          GetFriendNumGameAccounts = function() return 1 end,
          GetFriendGameAccountInfo = function() return { clientProgram = "WoW", characterName = "Girthquake Tremor", realmName = "CAMWOWXX1Realm0PvP" } end,
        }
        function GetNumGuildMembers() return #Roster end
        function GetGuildRosterInfo(i) return Roster[i] end
        function GetNumGroupMembers() return 0 end
        function UnitName() return nil end
        function SendChatMessage(msg, chatType, lang, dest)
          if chatType == "OFFICER" then error("not an officer") end
          Sent[#Sent + 1] = { msg = msg, chatType = chatType, dest = dest }
        end
        function BNSendWhisper(id, msg) Sent[#Sent + 1] = { msg = msg, chatType = "BN_WHISPER", dest = id } end
        function DoEmote(token) Emoted[#Emoted + 1] = token end
        function GetChannelList() return 1, "General", false, 2, "Trade", false end
        function GetChannelName(name) return 0 end
        Tip = {}
        GameTooltip = {
          SetOwner = function() Tip = {} end,
          SetText = function(_, t) Tip.title = t end,
          AddLine = function(_, t) Tip.text = t end,
          Show = function() Tip.shown = true end,
          Hide = function() Tip.shown = false end,
        }
        InGuild = true
        function IsInGuild() return InGuild end
        function IsInGroup() return true end
        function IsInRaid() return true end
        function GetTime() return 100 end
        function wipe(t) for k in pairs(t) do t[k] = nil end return t end
        SlashCmdList = {}
        StaticPopupDialogs = {}
        function StaticPopup_Show(name) PopupShown = name end
        function StaticPopup_Visible(name) return false end
        function ReloadUI() Reloaded = true end
        C_Timer = { After = function(_, fn) fn() end }
        Settings = {
          RegisterCanvasLayoutCategory = function(panel, name) return { panel = panel, GetID = function() return name end } end,
          RegisterAddOnCategory = function(c) Category = c end,
          OpenToCategory = function(id)
            OpenCount = (OpenCount or 0) + 1
            Category.panel.shown = true
            Category.panel.scripts.OnShow(Category.panel)
          end,
        }
        UIParent = frame()
        Said = {}
        DEFAULT_CHAT_FRAME = { AddMessage = function(self, m) Said[#Said + 1] = m end }
        CHAT_MSG_GUILD, CHAT_MSG_SAY, CHAT_MSG_PARTY = "Guild", "Say", "Party"
        """;

    [Fact]
    public void Core_spec_passes()
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);
        var ns = new Table(script);
        script.DoString(WowStubs, null, "stubs");
        LoadAddon(script, ns);
        RunSpec(script, "core_spec.lua");
    }

    /// <summary>The open-chat key (OpenChat.lua), with WoW's chat boxes, bindings and keyboard stubbed (chat_stubs.lua).</summary>
    [Theory]
    [InlineData("openchat_spec.lua")]
    [InlineData("openchat_reload_spec.lua")] // the /reload reminder: once per addon load, so a fresh one
    public void OpenChat_spec_passes(string spec)
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);
        var ns = new Table(script);
        script.DoString(WowStubs, null, "stubs");
        script.DoString(File.ReadAllText(RepoFile(Path.Combine("addon", "tests", "chat_stubs.lua"))), null, "chat_stubs.lua");
        LoadAddon(script, ns);
        RunSpec(script, spec);
    }

    // The addon's files in .toc order, each called as WoW does with (addonName, namespaceTable).
    static void LoadAddon(Script script, Table ns)
    {
        foreach (var file in new[] { "Parse.lua", "Core.lua", "OpenChat.lua", "Names.lua", "Lists.lua", "Options.lua" })
        {
            var chunk = script.LoadString(File.ReadAllText(RepoFile(Path.Combine("addon", "YapOMatic", file))), null, file);
            script.Call(chunk, "YapOMatic", ns);
        }
        script.Globals["ns"] = ns;
    }

    // A WoW session: the stubs and every addon file in a fresh Lua state, as after a login or /reload.
    // `reply` is YapOMaticReply as WoW saved it, carried over by value like the saved file.
    static Script StartGame(string? reply, bool reloading)
    {
        var script = new Script(CoreModules.Preset_SoftSandbox);
        var ns = new Table(script);
        script.DoString(WowStubs, null, "stubs");
        if (reply != null) script.DoString("YapOMaticReply = " + reply);
        foreach (var file in new[] { "Parse.lua", "Core.lua", "OpenChat.lua", "Names.lua", "Lists.lua", "Options.lua" })
        {
            var chunk = script.LoadString(File.ReadAllText(RepoFile(Path.Combine("addon", "YapOMatic", file))), null, file);
            script.Call(chunk, "YapOMatic", ns);
        }
        script.DoString($"""
            Fire("ADDON_LOADED", "YapOMatic")
            YapOMaticDB.default = "last"
            Fire("PLAYER_ENTERING_WORLD", {(reloading ? "false, true" : "true, false")})
            """);
        return script;
    }

    static string? SavedReply(Script s) =>
        s.DoString("""return YapOMaticReply and string.format("{ name = %q, bn = %s }", YapOMaticReply.name, tostring(YapOMaticReply.bn)) or nil""").String;

    static string Reply(Script s)
    {
        s.DoString("""before = #Sent; SlashCmdList.YAPOMATIC("Reply, on my way")""");
        return s.DoString("""return #Sent > before and (Sent[#Sent].chatType .. " " .. tostring(Sent[#Sent].dest)) or Said[#Said]""").String;
    }

    [Fact]
    public void Reply_survives_a_reload_but_not_a_login()
    {
        var first = StartGame(null, reloading: false);
        first.DoString("""Fire("CHAT_MSG_BN_WHISPER", "yo", "|Kq7|k", "", "", "", "", 0, 0, "", 0, 0, "", 7)""");
        first.DoString("""Fire("PLAYER_ENTERING_WORLD", false, false)"""); // zoning changes nothing
        Assert.Equal("BN_WHISPER 7", Reply(first));
        var saved = SavedReply(first);

        var reloaded = StartGame(saved, reloading: true);
        Assert.Equal("BN_WHISPER 7", Reply(reloaded));
        reloaded.DoString("""Fire("CHAT_MSG_WHISPER", "hey", "Jaina-Forever")""");
        Assert.Equal("WHISPER Jaina-Forever", Reply(StartGame(SavedReply(reloaded), reloading: true)));

        var loggedIn = StartGame(saved, reloading: false);
        Assert.Contains("Nobody has whispered you", Reply(loggedIn));
        Assert.Null(SavedReply(loggedIn));
    }

    static void RunSpec(Script script, string spec)
    {
        try
        {
            var result = script.DoString(File.ReadAllText(RepoFile(Path.Combine("addon", "tests", spec))), null, spec);
            Assert.Equal("ok", result.String);
        }
        catch (InterpreterException ex)
        {
            Assert.Fail(ex.DecoratedMessage ?? ex.Message);
        }
    }
}
