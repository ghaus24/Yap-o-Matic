# Yap-o-Matic

Talk instead of typing in **World of Warcraft: Forever** chat. Press a hotkey, say
"Guild, anyone up for Blackrock Depths?", stop talking, and it's sent to guild chat.

Speech is turned into text **on your own computer**. No audio or text is sent anywhere.

## What you need

- Windows 10 or 11 (64-bit)
- [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). The installer
  gets it for you if it's missing.
- World of Warcraft: Forever
- A microphone
- An NVIDIA graphics card (RTX 20-series or newer) for the Whisper speech engine, the more accurate
  of the two. Without one, Yap-o-Matic uses the Parakeet engine, which runs on the processor and is
  fast on any PC (see *Speech engine*).
- About 2.5 GB of disk space with an NVIDIA card (plus 0.7 GB if you also download Parakeet), about
  1 GB without one

## Install

1. Run `Yap-o-Matic-x.y.z.exe`. It installs for your Windows account only (no admin
   needed), adds Yap-o-Matic to the Start menu, and installs .NET 10 from Microsoft first if it's
   missing (that part asks for permission). At the end it starts Yap-o-Matic.2. To update, run the newer installer; your settings and downloads stay. That includes updating
   from **WoW Dictate**, the name before 0.15: close it, run this installer, and your settings,
   speech files and addon options carry over (restart WoW afterwards so it sees the renamed addon).
   To uninstall, use
   Windows' *Settings → Apps*. It removes the WoW addon too, and asks whether to delete the
   downloads (about 2 GB) and settings.
3. **First start:** it lists the files it needs (voice detection and a speech model: Whisper and
   NVIDIA's CUDA libraries with an NVIDIA card, Parakeet without one) and where they come from. Click **Download**. Each file
   is checked against a known checksum before it's used. They're saved in
   `%LOCALAPPDATA%\YapOMatic`.
4. Yap-o-Matic finds WoW: Forever by itself and installs its addon into it. If WoW is running,
   type `/reload` in game.
5. A setup guide opens and walks you through the microphone (with a test), the talk key, the addon,
   Discord and a first message in WoW. Reopen it any time from the tray menu: *Setup guide…*.
6. It sits in the system tray (bottom right, maybe under the `^` arrow) as a goblin in a headset:
   green = ready, red = listening or transcribing, orange = something's wrong, gray = asleep. It sleeps while WoW: Forever
   isn't running (no speech engine in memory, hotkey free) and wakes up by itself when the game starts.

Its windows are always dark, whatever Windows is set to.

Double-click the tray icon to open Yap-o-Matic (or right-click it → *Open Yap-o-Matic*). The top of the
window says whether it's ready and which key to press. Its Home tab checks your microphone, WoW, Discord
and speech engine, and lists your recent messages (click one to copy it). The other tabs change the rest;
changes save as you go. On
*Advanced*, turn on *Start Yap-o-Matic when I sign in to Windows* if you want it always ready.

> If Windows SmartScreen warns about an unknown app (for the installer or the app), choose
> *More info → Run anyway*. Yap-o-Matic isn't code-signed.

## Use it

1. Have WoW in front. Press **Ctrl+Shift+D** (change it in Settings).
2. You hear a beep and see **Listening…** at the top of the screen.
3. Speak. When you pause for 1.5 seconds (you can change that on the *Talking* page), it stops, transcribes and sends.

Press the hotkey again to stop early. Keep playing while you talk: keys you press while it types
the message are held back so they don't end up in chat.

You can dictate while you're typing in chat: what you've typed is set aside, the message goes out,
and chat opens again with your text, on the same channel or whisper. If the message waits in the
confirm box, your text comes back when that box closes. This starts after your first `/reload` (or
logging out) with the 0.31.5 addon, and the addon tells you in chat when that `/reload` is needed;
until then a half-typed line is sent when the message arrives, as before.

### Saying where it goes

Start with a channel word:

| Say | Goes to |
|---|---|
| "Guild, …" or "G, …" | Guild |
| "Officer, …" | Officer |
| "Party, …" | Party |
| "Raid, …" / "Raid warning, …" | Raid / raid warning |
| "Say, …" / "Yell, …" | Say / yell |
| "Trade, …", "General, …", "LFG, …", "World, …" | That channel |
| "Whisper Girthquake Tremor, …" | Whisper to that player |
| "Reply, …" | Whoever whispered you last, Battle.net friends too |
| "Emote waves at the dwarf" | `/e waves at the dwarf` |
| "Slash dance" | `/dance` (any slash command) |

Pause briefly after the channel word; the speech engine then writes a comma or a period ("Guild, …"). A slightly misheard channel
word still works: "Gild, …" goes to guild, "Replying, …" is a reply, and a word that sounds like one counts too
("Pardi, …" is party). With Channel fallback set to None the first word has to be a channel word, so the match is
more forgiving ("Cardi, …" is party). Turn on Debug in the addon options to see when that happened.

No channel word: what happens is the **Channel fallback** in the addon options. **None** (the default for new
installs) sends nothing and shows what was heard, so every message must start with a channel word. **Last**
sends it to the same place as your last message. **Custom** always sends it to one target you choose.

**None is worth keeping.** Two things work better with it:

- **Misheard channel words are caught more often.** The first word has to be a channel word, so Yap-o-Matic can
  take the one that sounds closest, even when the speech engine got it quite wrong ("Cardi, …" for "Party, …").
  With Last or Custom it has to be careful, because "Wait, what?" could be an ordinary message and not a
  misheard "Raid", so a word that far off goes to your fallback chat as part of the message.
- **Nothing goes to the wrong chat by accident.** If the channel word isn't understood, the message isn't sent
  and chat shows what was heard. With Last, it would go wherever your previous message went.

The cost is saying the channel word every time, also when you're talking to the same chat as before.

End with **"cancel"**, **"never mind"** or **"scratch that"** to throw it away. In confirm mode,
end with **"send it"** to send without the confirm box.

A chat message holds 255 characters. A dictation longer than that is sent as its first message only;
the rest waits in the confirm box, and each Enter you press sends the next part. Yap-o-Matic never
sends more than one message for one dictation by itself.

### Player names

Names are matched against your group, friends (including Battle.net friends), guild, recent
whispers, anyone who just invited you to a group or guild, challenged you to a duel or traded with
you, people who just left your group, and people talking in chat, so "whisper Earthquake Tremor" still reaches
*Girthquake Tremor*. Names inside a message get fixed too.

When you log out (or `/reload`), the addon saves your friends list (including Battle.net friends)
and guild roster for the app, so the speech engine listens for your friends from then on. The guild
roster is saved for name recognition to use later. They stay on your PC, in WoW's `WTF` folder.

For players who aren't any of those, or whom it keeps mishearing, add them in the addon
options under **Player names**, or give them a **Nickname** (`girth = Girthquake Tremor`, then
"whisper Girth, hi").

### Speech engine

The **Speech engine** page picks what turns your voice into text:

- **Whisper** (OpenAI Whisper large-v3-turbo): the most accurate, about a tenth of a second per
  message. It runs on an NVIDIA graphics card and is **only offered on a PC that has one**: on a
  processor it takes seconds per message and gets channel words wrong. About 100 languages. Only the
  first 25 names and words of your lists fit its hints. It weighs 5 readings of what you said before
  choosing one (beam search), which halved its mistakes on real game chat ("succubus" no longer comes
  out as "suck you buzz") for a few hundredths of a second more. The beam 8 and plain choices from
  before 0.24.0 are gone; a settings file that still names one runs this.
- **Parakeet** (NVIDIA Parakeet TDT 0.6B v3): runs on the processor, so WoW keeps the graphics card,
  and takes about a tenth of a second per message on a recent PC. It's less accurate than Whisper:
  on real game chat about 1 word in 7 comes out wrong, against 1 in 25 for Whisper. Since 0.29.0 it
  no longer cuts off the last word or drops what came after a pause as often. It doesn't take
  spelling hints, so names reach chat through the addon's name matching. English and 24 other
  European languages.

**With an NVIDIA graphics card** the default is Whisper, and all four are offered. Parakeet isn't
downloaded at first: pick it and click **Download** next to it (0.7 GB, once); until then Whisper runs.

**Without one** Yap-o-Matic uses Parakeet, downloaded on the first start, and it's the only engine
listed. If Whisper can't start on a card that is there (a card too old for it, a driver problem),
Yap-o-Matic says so and uses Parakeet for that run.

Picking another engine and clicking **Save** switches to it right away, with no restart: the one in
use keeps working until the new one is loaded (a couple of seconds for Parakeet, immediate between the
Whisper choices), and a balloon says when it has taken over.

## Addon options

In game: **Options → AddOns → Yap-o-Matic** (or type `/yom`, `/yapomatic`, or `/yap` on its own; they all open it). Hover over any option for an
explanation. The page has three sections: Sending, Text and Names. The lists (channel words, corrections,
slang, names ...) open in their own window from the buttons in each section, or with `/yom lists`; it
points out lines that won't work, and they have to be fixed before it saves.

- **Confirm before sending:** shows the text first; Enter sends, Esc discards.
- **Remove quote marks** (on): drops the "quotes" speech recognition puts around words; the words stay.
- **Letter case:** as heard, lowercase the first letter, or all lowercase (names too; your slang keeps
  its spelling, so LFM stays LFM). Who a whisper goes to isn't affected.
- **Channel words, corrections, slang, cancel/send words:** all editable.
- **Learn corrections:** when a message comes out wrong, fix it in the confirm box, or type `/yom fix`
  and say what you meant. Yap-o-Matic works out which words were misheard and offers to remember them
  (`/yom learn` saves, `/yom unlearn` takes the last one back). It can also save them without asking.
- **Player names, Nicknames, Extra words:** help with names and words the speech engine gets wrong. After
  changing these, accept the reload so the app sees them.
- `/yom names` lists the names it can match right now, and how many invites, duels, trades and
  group changes the addon has seen since login. `/yom debug on` shows how each
  dictation was understood.
- `/yom openkey` shows the key Yap-o-Matic presses to open chat: **Ctrl+Alt+Shift+F7**, and says if
  something else has taken it since you logged in. If chat doesn't open when you dictate,
  `/yom openkey off` goes back to Enter; `/reload` afterwards.

## Discord

Yap-o-Matic can mute you in Discord while you dictate, so your friends don't hear you talking to
the game. On the **Discord** page turn on *Mute me in Discord while I talk* and follow the three
numbered steps: in Discord, **Settings → System → Custom Keybinds → Add a Keybind → Push to Mute**,
click its key box, then click **Press F13 in 3 s** in Yap-o-Matic: it presses the key for you. The
default key is F13, which no keyboard has, so it never clashes with anything. To use another key,
type its name (F13–F24) in step 1. The setup guide walks through this too.

## Troubleshooting

- **Nothing happens in WoW:** WoW must be the active window when the message is ready. If it
  wasn't, the text isn't lost: right-click the tray icon → *Recent* and click it to copy.
- **It doesn't hear me:** pick your microphone in Settings. The green bar next to "Listening…"
  should move when you talk.
- **It cuts me off mid-sentence:** raise *Stop listening after a pause of* on the *Talking* tab.
- **Status label not visible:** WoW must be in *Windowed (Fullscreen)* display mode (its default).
  Move the label with right-click on the tray icon → *Move the status overlay…*.
- **Addon missing in WoW:** Settings → *Reinstall addon*, then `/reload`.
- **Log:** right-click the tray icon → *Open log*.
- **Editing the settings file:** changes apply on their own as soon as you save the file. A setting
  name Yap-o-Matic doesn't know (usually a typo) stays in the file and a balloon names it. If the
  file has a mistake, the app uses defaults until you fix it, and keeps your version as
  `config.invalid.json` before anything overwrites it.

## Debug recordings

Hidden, for measuring speech recognition on real use: nothing in Settings or the addon panel
shows it. (For a quick look at what one dictation was understood as, `/yom debug on` prints it
in chat instead; that saves nothing.) It saves your voice and other players' names, only on your PC.

**Settings file** (`%APPDATA%\YapOMatic\config.json`; these lines aren't there until you add them):

| Setting | Default | What it does |
|---|---|---|
| `"DebugRecordings": true` | off | Saves every dictation's audio and what became of it. Applies at once. |
| `"DebugShadowEngine": true` | off | With `DebugRecordings`: also loads the other speech engine (Parakeet beside Whisper, or Whisper beside Parakeet) and runs it on every recording after the message is sent. Several hundred MB more memory. Needs a restart. |

Recordings go to `%LOCALAPPDATA%\YapOMatic\debug\recordings`, one `.wav` and one `.json` per
dictation. When Whisper heard it, the `.json` also lists each word with how sure Whisper was of it
(`Words`, 0 to 1). Yap-o-Matic never deletes them (a 5-second dictation is about 160 KB); delete the dated
folders yourself when you want the space back. While it's on, the tray tooltip says *(debug recordings on)*, and the tray menu has
**Debug → Replay last dictation** (transcribes the last recording again with the current engine
and names; nothing is typed) and **Open recordings folder**.

**In WoW:**

| Command | What it does |
|---|---|
| `/yom debug log on` / `off` | Logs what each dictation turned into: channel, whisper name and the closest names, fixes, what was sent. Also whether the chat box had to be closed afterwards and where the keyboard was (for controller problems). |
| `/yom fix` | Opens the box with your last dictation as heard. Type what you actually said and press Enter; nothing is sent. Works without the debug log too; with it on, your answer is also saved for the recording. |
| `/yom fix <text>` | The same, without the box. |

In confirm mode, the messages you send count as right answers too (edited ones are flagged). The
app reads the log when WoW saves it, at `/reload` or logout, and attaches it to the recordings.

## Is this allowed?

It types chat messages for you, like Windows' own voice typing (Win+H); it doesn't play the
game or touch WoW's memory or files (except installing its addon). We're not aware of anyone
being actioned for speech-to-text in chat, but Blizzard hasn't ruled on tools like this, so use
it at your own discretion.

## Credits

Speech models: [Whisper](https://github.com/openai/whisper) (MIT) through
[whisper.cpp](https://github.com/ggml-org/whisper.cpp), and
[NVIDIA Parakeet TDT 0.6B v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) (CC-BY-4.0) through
[sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx). Voice detection: [Silero VAD](https://github.com/snakers4/silero-vad).
