# Yap-o-Matic

![Yap-o-Matic: speech-to-chat for WoW Forever](assets/social-preview.png)

[![Latest release](https://img.shields.io/github/v/release/ghaus24/Yap-o-Matic?label=download)](https://github.com/ghaus24/Yap-o-Matic/releases/latest)
[![Licence: GPL-3.0](https://img.shields.io/github/license/ghaus24/Yap-o-Matic)](LICENSE)
![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-blue)

**Talk to World of Warcraft: Forever chat instead of typing it.**

Press a key, say *"Guild, anyone up for Blackrock Depths?"*, stop talking, and it's in guild chat.
No alt-tabbing, no letting go of your movement keys, no typing mid-pull. And if you're in Discord,
it mutes you there while you talk, so your friends don't hear you dictating.

**[⬇ Download Yap-o-Matic](https://github.com/ghaus24/Yap-o-Matic/releases/latest)** for
Windows 10 and 11. Run `YapOMatic-win-Setup.exe` and a setup guide takes it from there.

## Why you'll like it

- **Fast.** It writes your message in about a tenth of a second. It sends when you pause, or tap
  your key again to send it straight away.
- **Private.** Your voice is turned into text on your own PC. No audio and no text is sent anywhere,
  and there's no account to make.
- **Your Discord friends don't hear it.** Yap-o-Matic mutes you in Discord while you dictate and
  unmutes you when you're done, so you can talk to the game and your group without switching
  anything.
- **It knows where to send things.** Start with "Guild", "Party", "Raid", "Trade", "Whisper *name*" or
  "Reply", and that's where it goes.
- **It gets names right.** "Whisper Earthquake Tremor" still reaches *Girthquake Tremor*: names are
  matched against your group, friends, guild and the people around you.
- **It stays out of the way.** It sleeps while WoW is closed, wakes up when you start the game, and
  updates itself while you're not playing.

## Will it work on my PC?

You need:

- **Windows 10 or 11** (64-bit)
- **World of Warcraft: Forever**
- **A microphone** (your headset's is fine)
- **About 1 to 2 GB of disk space** for the speech files it downloads the first time

Any graphics card works. What you have decides which speech engine Yap-o-Matic uses:

| Your graphics card | Speech engine | What to expect |
|---|---|---|
| **NVIDIA** (RTX 20-series or newer) | Whisper | The most accurate: about 1 word in 25 comes out wrong on real game chat. |
| **AMD, Intel, or none** | Parakeet | Runs on the processor, so your graphics card stays with the game. Fast on any recent PC, but less accurate: about 1 word in 8. |

**What it uses while WoW is running:**

| | Whisper (NVIDIA) | Parakeet |
|---|---|---|
| Graphics memory (VRAM) | About 1.9 GB | None |
| Memory (RAM) | About 0.4 GB | About 0.7 GB |
| Processor or graphics card | Busy for a fraction of a second per message, idle otherwise | The same, on the processor |

While WoW is closed, Yap-o-Matic sleeps with no speech engine loaded, so it uses almost nothing.

## Get started

1. **[Download the installer](https://github.com/ghaus24/Yap-o-Matic/releases/latest)**
   (`YapOMatic-win-Setup.exe`) and run it. It doesn't need admin rights.
   - **Windows says "Windows protected your PC"?** Click *More info*, then *Run anyway*. Yap-o-Matic
     isn't code-signed yet, so Windows doesn't recognise it.
   - If your PC is missing Microsoft's .NET 10, the installer gets it for you. That part asks for
     permission.
2. **Download the speech files.** The first time it starts, Yap-o-Matic lists the files it needs and
   where they come from. Click **Download** (about 1 GB, once).
3. **Follow the setup guide.** It walks you through your microphone (with a test), your talk key,
   Discord, and a first message in WoW. You can open it again any time.

Yap-o-Matic finds WoW by itself and installs its addon for you. If the game was already running,
type `/reload` in chat once.

After that, look for the **goblin in a headset** in your system tray (bottom right, maybe under the
`^` arrow):

| Goblin | Means |
|---|---|
| 🟢 Green | Ready: press your talk key |
| 🔴 Red | Listening, or writing your message |
| ⚪ Gray | Asleep, because WoW isn't running. It wakes up by itself. |
| 🟠 Orange | Something's wrong: double-click it to see what |

Want it ready every time you play? Double-click the goblin, go to *Advanced*, and turn on *Start
Yap-o-Matic when I sign in to Windows*.

## Talking to chat

1. With WoW in front, press **Ctrl+Shift+D** (you can pick another key).
2. You hear a beep and see **Listening…** at the top of the screen.
3. Say where it goes, then your message. Pause for a moment (or tap your key again), and it's sent.

Keep playing while you talk: the keys you press stay in the game, not in your message.

**Start with where it goes:**

| Say | It goes to |
|---|---|
| "Guild, …" | Guild chat |
| "Party, …" / "Raid, …" | Your party or raid |
| "Say, …" / "Yell, …" | Players around you |
| "Trade, …" / "General, …" / "LFG, …" | That channel |
| "Whisper Thrall, …" | A whisper to Thrall |
| "Reply, …" | Whoever whispered you last |
| "Emote waves at the dwarf" | `/e waves at the dwarf` |
| "Slash dance" | `/dance` |

A short pause after the channel word helps. If it mishears "Guild" as "Gild", it still works out what
you meant.

**Changed your mind?** End with *"cancel"* or *"scratch that"* and nothing is sent.

**Not sure who a whisper is for?** When a name was misheard and Yap-o-Matic can't tell who you meant,
the whisper waits with a numbered list of the closest names. Say *"two"* to send it to the second one,
or *"cancel"* to throw it away, so it never goes to the wrong person unseen.

**Want to check before it sends?** Turn on *Confirm before sending* in the addon's settings. Your
message then waits in a box while you keep playing: press your talk key to send it, or press it twice
to throw it away. To fix a word first, press Enter, and the box takes the keyboard. If it misheard you,
Yap-o-Matic can learn the right word from your fix.

## Stay quiet in Discord

Talking to the game shouldn't mean talking to your group. Turn on *Mute me in Discord while I talk*
on the app's *Discord* page: from the moment you press your talk key until your message is in chat,
Discord mutes your microphone, then unmutes it.

It takes one setting in Discord, a *Push to Mute* keybind, and the app presses the key for you to
set it up. The setup guide walks you through it. It uses a key no keyboard has (F13), so it never
gets in the way of your own keys.

## Make it yours

- **The addon's settings:** type `/yom` in WoW. Hover over anything there for an explanation. This
  is where you add your own channel words, slang, nicknames for friends, and corrections for words it
  keeps getting wrong.
- **The app's settings:** double-click the goblin. Change your microphone, your talk key, how long a
  pause ends a message, and your speech engine.
- **Game names coming out wrong?** On the *Speech engine* page, try *Fix misheard game names*
  (beta): "are you in Mogor" goes to chat as "are you in Mulgore". It knows zones and places best so
  far, and works when you speak English.
- **Speak another language?** On the *Speech engine* page, set *Speech language*: English, German,
  French, Spanish, Italian, Portuguese, Russian or Polish. The channel words start in English, so add
  your own: `/yom lists` in WoW, then *Channel words* (for example "Gilde" for guild).

## If something isn't working

- **Nothing showed up in chat:** WoW has to be the active window when your message is ready. Your
  message isn't lost: right-click the goblin → *Recent*, and click it to copy it.
- **It doesn't hear you:** pick your microphone in the app's settings. The bars next to "Listening"
  should move when you talk.
- **It cuts you off mid-sentence:** on the *Talking* page, give yourself a longer pause.
- **The addon is missing in WoW:** in the app's *Game* page, click *Reinstall addon*, then `/reload`.
- **Still stuck?** See *Help* below.

## Your privacy

- **Your voice never leaves your PC.** It's turned into text there, and the recording is thrown away.
- **Nothing is sent to us**, and there's no account or tracking.
- **It only goes online to download:** the speech files the first time (from Hugging Face, GitHub
  and, for NVIDIA cards, NVIDIA), and its own updates (from GitHub).

## Questions

**Can I get banned for it?** It types chat messages for you, the way Windows' own voice typing
(Win+H) does. It doesn't play the game, and it doesn't touch WoW's memory or files apart from
installing its addon. We don't know of anyone being actioned for speech-to-text in chat, but Blizzard
hasn't ruled on tools like this, so use it at your own discretion.

**Will it slow my game down?** No. Parakeet leaves your graphics card alone, and Whisper uses it for
about a tenth of a second per message. Whisper does keep about 1.9 GB of graphics memory while WoW is
running; if your card is short of memory, switch to Parakeet on the *Speech engine* page. While WoW
is closed, Yap-o-Matic sleeps. See *What it uses* above.

**Does it work with other versions of WoW?** No, only World of Warcraft: Forever.

**Does it need the internet?** Only for downloads. Talking to chat works offline.

**How do I update it?** You don't have to: it updates itself while you're not playing. To check for a
new version yourself, or to turn automatic updates off, open its *Advanced* page.

**How do I uninstall it?** In Windows *Settings → Apps*, find Yap-o-Matic and uninstall it. That
also removes its addon from WoW and the speech files. Your settings are kept, in case you come back.

**Is the app in other languages?** Not yet: the app and the addon are in English. You can still
speak in the languages above.

## Help

- **Something's broken:** [report a bug](https://github.com/ghaus24/Yap-o-Matic/issues/new/choose).
  The form asks for what it needs, including the app's log (right-click the goblin → *Open log*).

---

Yap-o-Matic is open source under the [GPL-3.0](LICENSE). Speech recognition by
[Whisper](https://github.com/openai/whisper) and
[NVIDIA Parakeet](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3); other credits are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

World of Warcraft and Blizzard Entertainment are trademarks or registered trademarks of Blizzard
Entertainment, Inc. Yap-o-Matic is not affiliated with or endorsed by Blizzard Entertainment.
