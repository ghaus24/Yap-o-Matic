# Changelog

What changed in each version of Yap-o-Matic (WoW Dictate before 0.15), newest first.

## 1.1.0 — 2026-12-23

- Settings has an *Updates* section on its *Advanced* page. It shows your version and whether there's a
  newer one, and **Check now** looks for one straight away.
- **Install** there installs a downloaded update at once, even while WoW runs. Yap-o-Matic restarts, which
  takes a few seconds. Updates that install by themselves still wait until WoW is closed.
- You can turn off *Update automatically*. Yap-o-Matic then only checks, downloads and installs when you
  click.

## 1.0.1 — 2026-12-23

- The log now says when a check for updates finds you have the latest version, so it shows that
  updating works.

## 1.0.0 — 2026-12-23

- Yap-o-Matic 1.0, its first public release. Its source code is on GitHub under the GPL-3.0 licence.
- The addon is 1.0.0 too. It works exactly like 0.46.6.

## 0.47.0 — 2026-12-15

- A new install downloads a compressed copy of the Whisper speech model: 0.9 GB instead of 1.6 GB, and
  about 1.9 GB of graphics memory while WoW runs instead of 2.6 GB. On 224 real game messages it was
  exactly as accurate and as fast as the full-size one.
- If you already have Yap-o-Matic, its first start after the update offers the smaller copy (0.8 GB,
  once) and deletes the old one when it's downloaded. Click **Later** to keep dictating with the old
  one; it asks again the next time it starts.

## 0.46.6 — 2026-12-06

- *Move HUD* shows the list of names for an unsure whisper with five sample names, the most it ever
  lists, so you can place it at its tallest.
- *Learn names from* explains itself more clearly.
- People who whispered you, invited you, dueled or traded with you, or left your group are remembered
  apart from chat (the last 50), so a busy Trade chat no longer pushes them out of the names a whisper
  can go to.

## 0.46.5 — 2026-12-06

- After switching between auto and confirm mode without reloading, your dictations remind you in chat,
  "/reload to apply auto mode.", at most once a minute. Until the reload
  the app still has the old mode, so in auto mode your talk key took two presses.

## 0.46.4 — 2026-12-06

- The list of names for an unsure whisper is much more compact: just the numbered names, in tighter
  rows, as wide as the longest name. The box above it already asks who, and the help line says what
  to do.

## 0.46.3 — 2026-12-06

- In the Modern theme, the list of names for an unsure whisper shows its title line again ("Who's it
  for? Say a number…"); the card was drawn over it.

## 0.46.2 — 2026-12-06

- *Move HUD*'s Done button is now Save.
- The list of names for an unsure whisper can be made wider or narrower: drag its bottom-right corner
  while moving the HUD. `/yom move reset` puts it back to its usual width.

## 0.46.1 — 2026-12-06

- The list of names for an unsure whisper follows the theme: in Modern it's a rounded dark card like
  the confirm box.
- In the addon options, *Box style* is now *Theme* and *Place the box* is now *Move HUD*.

## 0.46.0 — 2026-12-06

- *Place the box* (`/yom move`) also shows the list of names for an unsure whisper, with sample names.
  It follows the box, or drag it somewhere of its own. Left where it was, it opens above the box when
  the box is too low on the screen for it to fit underneath.
- The help line under the box says which keys do what right then: while the message waits, once you've
  pressed Enter to edit it, or while it asks who a whisper is for, and how many more parts follow.

## 0.45.1 — 2026-12-06

- The list of names for an unsure whisper only offers players Yap-o-Matic has seen. When nobody you
  know sounds close, nothing is sent and chat says so, instead of offering the name as heard, which
  WoW answered with "no player named ...".
- In confirm mode, pressing your talk key while that list waits no longer sends the whisper to the
  first name. It reminds you to say a number, and your next press listens for it.

## 0.45.0 — 2026-12-06

- The confirm box no longer takes your keyboard, so you keep playing while a message waits. Your talk
  key still sends it (twice drops it). To fix a word, press Enter: the box takes the keyboard, then Enter
  sends and Esc throws it away. What you were typing in chat comes straight back.
- When Yap-o-Matic isn't sure who a whisper is for, the box shows a numbered list of the closest names.
  Say a number ("two") to send it to that player, or "cancel" to throw it away; clicking a name works
  too. Players whose names sound exactly alike are asked about the same way, instead of the whisper
  failing with "could be X or Y". The option is now called *Ask who unsure whispers are for*.
- A message you dictate while another waits in the box now queues behind it instead of replacing it.
  In auto mode it's sent by itself once the one before it is answered.

## 0.44.4 — 2026-12-06

- A whisper no longer fails as "could be X or X" when a player is on your lists twice with different
  capitals, say a nickname you typed as "MoMana" for the game's "Momana". They count as one player.

## 0.44.3 — 2026-12-05

- A channel word run into the next word still works: "WhisperZipSlaw, what's up?" is a whisper to Zip
  Slaw, and "GuildAnyone up?" goes to guild. Words like "Guildmaster" are left alone.
- After a message the addon refused (no channel word, say), your talk key starts a new message straight
  away. It used to spend that press answering a confirm box that never opened.

## 0.44.2 — 2026-12-05

- Whisper names are found far more often when the speech engine mishears them. A name is compared by
  sound with whole names, first name and surname together, so it's found even when it comes out as
  several ordinary words ("you like money, don't you"), as one word, or with a digit ("Rage Cage 4
  Ripper"). It no longer whispers a one-word name nobody has: on 4 test whispers in a city it now gets
  all 4 right, where it got 1.
- When it isn't sure who a whisper is for, the message waits in the confirm box with the name it
  picked, even with *Confirm before sending* off: Enter sends it, Esc throws it away. *Check unsure
  whisper names in the box first*, in the addon's settings, turns this off.

## 0.44.1 — 2026-12-05

- `/yom debug test on`, for testing how well whisper names are matched: until you reload, each whisper
  is logged as meant for your target, with every name it was matched against.

## 0.44.0 — 2026-12-05

- With *Confirm before sending* on, your talk key answers the box: press it once to send the message,
  or twice quickly to throw it away. The app's cancel key throws it away too, and Enter and Esc still
  work. It works wherever the cursor is in game, even while you're typing in chat, and you carry on
  typing there afterwards.
- Turning *Confirm before sending* on or off offers a reload, so the app knows about it.
- A *Remove commas* option in the addon's Text settings, off at first: "Ok, so, on my way" becomes "Ok
  so on my way". Commas in numbers (1,000) stay, and channel words still work.
- The status label no longer shows your message after sending it. It goes as soon as the message
  reaches WoW, since chat shows it anyway.
- After placing the box with `/yom move`, the reload prompt just says "Reload to apply the new
  position."

## 0.43.1 — 2026-12-05

- Dictating while another addon's whisper window has the cursor (EnhanceQoL's, for one) no longer
  whispers the app's "/yap ..." line to that player. The message goes where you said, and the
  whisper window gets the cursor back with what you'd typed.

## 0.43.0 — 2026-12-03

- *Fix misheard game names* (beta), on the Speech engine page, off at first. Before a message is
  sent, it puts right a WoW name the speech engine got wrong: "are you in Mogor" becomes "are you in
  Mulgore", "I'm Endurotar" becomes "I'm in Durotar". On 168 test messages it made 8 more come out
  right in chat with either engine, and broke none. It knows zones and places best so far; items and
  spells are hardly tested. Only when you speak English. It adds a few hundredths of a second at most.

## 0.42.0 — 2026-12-02

- Parakeet cuts off fewer messages. It sometimes stopped writing after a pause ("Reply." for "Reply.
  No, you didn't.") or wrote nothing at all. It now weighs several readings of what you said, which
  got 123 of 168 test messages right where it got 119. A message takes about 60 ms longer.
- The library that runs Parakeet is updated (sherpa-onnx 2.0.3), which makes that possible.

## 0.41.0 — 2026-12-01

- A *Speech language* choice on the Speech engine page: English, German, French, Spanish, Italian,
  Portuguese, Russian or Polish. Whisper listens for the language you pick; Parakeet works it out by
  itself. A change takes effect from the next message.

## 0.40.1 — 2026-11-30

- The note that the addon needs the Yap-o-Matic app is now a box at the top of the addon's settings page,
  with the goblin, and WoW's AddOns list says so in the addon's description.

## 0.40.0 — 2026-11-30

- The addon's settings page says the addon needs the free Yap-o-Matic app, with its website, until the
  first dictation from the app arrives. For players who find the addon on its own.

## 0.39.0 — 2026-11-30

- Yap-o-Matic no longer replaces a newer copy of its addon, such as one your addon manager updated. If
  the addon in WoW is too old to work with the app, it says so.

## 0.38.0 — 2026-11-30

- Yap-o-Matic now updates itself. It checks for a new version every few hours, downloads it in the
  background and installs it while WoW isn't running (or the next time it starts), never while you play.
- A new installer, `YapOMatic-win-Setup.exe`. It installs into `%LOCALAPPDATA%\YapOMatic` and replaces
  an older install, keeping your settings. The speech files are now kept in `%APPDATA%\YapOMatic`, beside
  the settings; coming from an older install, they download once more.
- Uninstalling now removes the speech files (about 2 GB) along with the app. Your settings and debug
  recordings stay.

## 0.37.1 — 2026-11-30

- The Whisper speech model is now downloaded from one fixed version of its source, like the other
  downloads, so a change upstream can't affect new installs.

## 0.37.0 — 2026-11-29

- The status label and the confirm box use the same font, Noto Sans, which now comes with the addon. WoW
  picks up the new font file after a full restart of the game.
- The confirm box's width can be changed: in `/yom move` (or *Place the box*), drag the box's bottom-right
  corner, then click Done. `/yom move reset` puts the width back too.

## 0.36.11 — 2026-11-29

- The confirm box shows the chat it goes to without "To" in front, and says which keys do what in a small
  line under the text. It and the status label are a little taller (36), with a bigger goblin.

## 0.36.10 — 2026-11-29

- The status label is as wide as its text again; it keeps the confirm box's colour and height.
- The level bars while you talk are taller and react more: quiet speech moves them a good way, ordinary
  speech fills them.

## 0.36.9 — 2026-11-29

- The status label looks like the confirm box, so the box opening over it reads as one thing: the same
  width and height, the same colour, and no shadow or outline.

## 0.36.8 — 2026-11-29

- The status label is exactly as tall as the confirm box: the addon now tells the app how WoW scales its
  interface, instead of the app working it out from WoW's UI Scale setting, which came out different on
  WoW: Forever. Takes effect after a `/reload`.

## 0.36.7 — 2026-11-29

- The status label and the confirm box are placed in game now: type `/yom move` (or click *Place the box*
  in the addon's options), drag the box where you want it and click Done. The box opens there straight
  away, and the label follows after a reload, which it offers. `/yom move reset` puts both back at the top
  in the middle.
- The app's own label positions and *Drag to place* are gone; *Status on screen* is just on or off.
- The app no longer types a `/yap@` line before dictations.

## 0.36.6 — 2026-11-28

- The confirm box is one row, as tall as the status label: the goblin, where it goes, the text and the keys
  side by side, so it covers the label exactly as it opens. `/yom fix`'s box asks "What did you say?".

## 0.36.5 — 2026-11-28

- The confirm box really opens in the same place as the status label now. The app used to tell the addon
  through a file that WoW kept reading an old copy of; now it types a short `/yap@` line before a
  dictation whenever the label has moved, and the box follows straight away, without a `/reload`.
- The status label is placed and sized in WoW's window rather than the whole screen, so it lines up and
  matches WoW's size in a window that doesn't fill the screen too.

## 0.36.4 — 2026-11-28

- The status label and the confirm box are smaller, in WoW's own proportions: about the height of the
  chat box, with text the size of WoW's.
- With *Confirm before sending* on, the status label goes away as the confirm box opens, instead of
  covering it. Yap-o-Matic reads that setting from the addon's saved settings, so turning it on or off
  takes effect for the label after a `/reload`.

## 0.36.3 — 2026-11-28

- The status label is drawn at WoW's size, so it matches the confirm box, and it follows WoW's *UI Scale*
  setting. Yap-o-Matic reads it from WoW's settings file (`WTF\Config.wtf`), which the game saves when you
  log out, so a change shows at your next login. Without that file the label follows Windows' scaling.

## 0.36.2 — 2026-11-28

- The confirm box opens in the same place as the status label, not under it.

## 0.36.1 — 2026-11-28

- The confirm box's text is light on a dark field: dark on light was hard to read in game.
- The confirm box (and `/yom fix`'s) opens next to the status label, wherever you've put it: just under
  it, or just over it if the label is at the bottom. After moving the label, `/reload` in WoW moves the
  box too.

## 0.36.0 — 2026-11-28

- The status label over the game has a new look: a rounded dark pill with the goblin, a coloured dot
  and red level bars while you talk, and "Typing it up…" while it works. The old flat bar is still
  there: *Talking* → *Status look* → Classic.
- The addon's confirm box and `/yom fix` box are restyled to match: a rounded dark card with the
  goblin, the chat it goes to in that chat's colour, how many parts are left, and the keys to press.
  The old box is still there: Options → AddOns → Yap-o-Matic → *Box style* → Classic.

## 0.35.5 — 2026-11-28

- The guide's *Quick guide* is now four numbered steps (press the talk key, say where it goes then the
  message, stop talking or press again, and how to check messages before they're sent), followed by tips
  on the cancel words, why a channel word comes first by default, and "slash" for emotes and commands.

## 0.35.4 — 2026-11-28

- Yap-o-Matic is licensed under the GNU General Public License v3. The licence, and the credits for
  the speech engines and libraries it uses (`THIRD-PARTY-NOTICES.md`), are installed with the app.
- The addon lists its author as ghaus24.

## 0.35.3 — 2026-11-26

- The guide's last step has a short *Quick guide* in place of the table of channel words: start a message
  with where it goes, with two examples. It explains that requiring a channel or "slash" as the first word is
  the default, and why it's recommended, and where *Channel fallback* is if you'd rather not.

## 0.35.2 — 2026-11-25

- The guide's *Try it* step says the message shows up in WoW's Say chat, and to come back to the guide
  only if it doesn't, to see what went wrong. It used to send you back to the guide to see whether it
  worked.

## 0.35.1 — 2026-11-25

- The setup guide has the main window's look: no title bar (drag its header to move it), the goblin and
  sign at the top, the six steps shown in a row with the finished ones ticked, settings in boxes with green
  titles, and Skip, Back and a green Next along the bottom.
- In the guide, the talk key is picked with Change like in the main window, the microphone level is the
  same green bar, and Discord muting and *Start Yap-o-Matic when I sign in to Windows* are switches.

## 0.35.0 — 2026-11-25

- The main window has no title bar any more: the header with the goblin is the top of the window. Drag
  the header to move the window (dragging it to a screen edge snaps it as usual), drag its top edge to
  make it taller, and use the minimise and close buttons in its top right corner. Right-clicking the
  header, or Alt+Space, opens the window menu as before.

## 0.34.8 — 2026-11-25

- The main window's header shows the goblin with the Yap-o-Matic sign under it.

## 0.34.7 — 2026-11-25

- New goblin artwork for the app's icon, the goblin in the main window and the addon's icon in WoW's
  AddOns list. The tray goblin is unchanged.
- The setup guide's title bar is dark like the rest of it, without the small goblin, as in the main
  window.

## 0.34.6 — 2026-11-25

- The main window's title bar is the same dark colour as the header below it, and no longer shows the
  small goblin (the header has a big one). On Windows 10 it's Windows' own dark title bar.

## 0.34.5 — 2026-11-25

- Yap-o-Matic's windows are always dark, whatever Windows is set to. The light look is gone, and so are
  the `--light` and `--dark` options.

## 0.34.4 — 2026-11-25

- The open tab's green marker is a short bar over its name instead of a line across the whole tab.

## 0.34.3 — 2026-11-25

- *Send after you pause for* is now *Stop listening after a pause of*: it decides when Yap-o-Matic stops
  listening, and with checking before sending on nothing is sent until you press Enter. The talk key's
  explanation and the header while listening say the same.

## 0.34.2 — 2026-11-25

- The seconds boxes beside the timing sliders are plain boxes without arrows. Type a number and press
  Enter (or click away); Up and Down still step it. A number outside the slider's range goes to its
  nearest end.
- *Stop if I don't start talking within* and *Longest message* say their defaults too, like *Send
  after you pause for*.

## 0.34.1 — 2026-11-25

- The three timing sliders on *Talking* each have a box with the number of seconds. It follows the
  slider as you drag, and you can type a number or use its arrows instead; it stays within the
  slider's range.

## 0.34.0 — 2026-11-25

- The main window has a new look, like a game's options window. Across the top: the goblin, whether
  it's ready (in big letters), the key to press, and a coloured badge. Below that are tabs instead of
  the list on the left, and each page's settings sit in boxes with a green title. Along the bottom, a
  bar shows the state, the speech engine, whether your changes were saved, and the version.
- *Home* shows the checklist next to a few tips, and your last messages as a small table: the time,
  what you said and what happened. Click a line to copy it, as before.
- In dark mode it's near-black with the darker goblin green, and the goblin itself is a darker,
  moodier version. In light mode it's warm white with lime.

## 0.33.1 — 2026-11-25

- New goblin artwork: the lime one in the tray, the full-colour one for the app's icon, the main
  window and the addon's icon in WoW's AddOns list. The tray goblin's ears are tucked in a little so
  it fills the small icon; everywhere else it's drawn as is.
- The main window shows the goblin small, at the top left beside the name.

## 0.33.0 — 2026-11-24

- The tray goblin is the lime one with its face, a little bigger than before, in gray, lime,
  red or orange as before.
- The app's icon (desktop, Start, taskbar, its windows) and the addon's icon in WoW's AddOns list
  are the full-colour goblin, made to fill the space it has.
- The main window shows the goblin at the top of its sidebar, as big as fits.

## 0.32.2 — 2026-11-24

- The app's icon (desktop, Start, taskbar, its windows) and the addon's icon in WoW's AddOns list
  are now the lime goblin with a dark outline. The tray icon is unchanged.

## 0.32.1 — 2026-11-24

- Fixed: with the window opened while Yap-o-Matic was still starting, the *Game* page could keep
  saying an older addon is installed after the app had already updated it. *Game* and *Home* check
  again each time you open them.

## 0.32.0 — 2026-11-24

- The main window's settings sit where you'd look for them. *Talking* now has all three timings
  together, and a *While you talk* section with the beeps and the status label over the game (which
  was on *Game*). *Game* is only about the install. *Start Yap-o-Matic when I sign in to Windows*,
  the setup guide and the version moved to *Advanced*, which replaces *About*. *Speech* is now
  *Speech engine*.
- Discord's Toggle Mute option is gone: Push to Mute does the same job without leaving you muted
  the wrong way round when you mute yourself mid-message. If you used Toggle Mute, change your
  keybind in Discord to Push to Mute (Settings → System → Custom Keybinds); Yap-o-Matic switches
  over by itself.

## 0.31.8 — 2026-11-24

- The settings window no longer rounds or caps the timeouts you set by hand in the settings file (a
  longest message over 120 seconds, say) when you change something else. A timeout changes only
  when you move its slider.
- The log (`log.txt`) no longer grows forever. Past 1 MB it becomes `log.old.txt`, replacing the
  previous one, so only recent messages stay on disk.
- On a PC without a working sound output, the start and stop sounds no longer leave a little memory
  behind each time they fail to play.

## 0.31.7 — 2026-11-24

- The tray goblin is a little bigger: its ears are tucked in, so it fills the tray's square instead
  of leaving a gap above and below.

## 0.31.6 — 2026-11-24

- The setup guide no longer undoes changes made while it's open: moving the status overlay from the
  tray menu, or editing the settings file by hand.
- The setup guide opens even when the settings file has a mistake in it. Before, it didn't open at all.
- Changing a key in the settings or the guide and then switching to WoW without pressing one no longer
  leaves your hotkeys off until you go back to the window.
- In the addon, saving the `/yom lists` window no longer throws away what was added while it was open
  (`/yom learn`, `/yom word`). Save now writes only the lists you edited.
- The Custom channel fallback can be the name of a channel you've joined, without `CHANNEL:` in front
  (`MyAlts`, a channel you made yourself). A name that is no chat and no channel of yours now says so,
  instead of every message failing with WoW's own error.

## 0.31.5 — 2026-11-24

- Dictating with chat closed works again. Since 0.31.3 it often did nothing except open chat empty on
  your last channel, and it could turn your nameplates on or off. WoW never got the key Yap-o-Matic
  pressed to open chat (Ctrl+Alt+Shift+F22): it ignores F13 to F24 when they're pressed for it. The key
  is now **Ctrl+Alt+Shift+F7**. After updating, type `/reload` once (the addon reminds you) so the app
  sees the new key; until then it opens chat with Enter.
- `/yom openkey low` is the same as the default now, since F7 is the only key. `/yom openkey off` still
  goes back to Enter.
- `/yom openkey` now also says when something else has taken the open-chat key since you logged in.

## 0.31.3 — 2026-11-22

- You can dictate while you're typing in chat. Before, the half-typed line was sent to its channel and
  the dictation was lost, or an open empty chat box was closed and the dictation went nowhere. Now what
  you've typed is set aside, the message goes out, and chat opens again with your text, on the same
  channel or whisper. If the message waits in the confirm box, your text comes back when that box closes.
- To do this Yap-o-Matic opens chat with Ctrl+Alt+Shift+F22 instead of Enter. That key opens chat only
  when it's closed, and no keyboard has F22. It starts after your first `/reload` (or logging out)
  with the new addon, and the addon asks for that `/reload` in chat when it's needed; until then chat
  opens with Enter as before.
- `/yom openkey` says which key is in use. If chat doesn't open when you dictate, `/yom openkey low`
  uses Ctrl+Alt+Shift+F7 instead, and `/yom openkey off` goes back to Enter (then `/reload`).
- If you set Discord muting to F22, Yap-o-Matic keeps opening chat with Enter, so Discord never sees
  that key.

## 0.31.2 — 2026-11-22

- "Reply, …" still knows who whispered you after a /reload. A fresh login still starts with nobody.

## 0.31.1 — 2026-11-22

- "Reply, …" now answers a Battle.net friend who whispered you, as /r does. Before, it said nobody
  had whispered you.

## 0.31.0 — 2026-11-22

- Yap-o-Matic has its own icon: a goblin in a headset. The tray shows it in green when ready, red
  while listening and turning speech into text, orange when something is wrong, and gray while it
  sleeps. The app, its windows, its shortcuts and the addon in WoW's AddOns list use it too.
- Closing the Yap-o-Matic window while you're dictating no longer turns the tray icon to "ready"
  while it's still listening.
- The setup guide's microphone test no longer types the test phrase into WoW when you click Next
  before it shows what it heard. Going back a page while a real message is being turned into text
  no longer drops that message.
- Picking another speech engine in the settings and then the first one again now keeps the first one.
  Before, the other one stayed saved and ran after the window closed.
- Picking the throw-away key as the talk key (or the other way round) no longer saves it anyway. Then the
  throw-away key stopped working, with a wrong "used by another program" warning.

## 0.30.2 — 2026-11-22

- The cancel key now stops a message that is already being turned into text. Before, pressing it
  while the dot was yellow often sent the message anyway.
- A dictation long enough to need several chat lines is no longer typed into another window when
  something else takes the focus from WoW partway through (a click on Discord, a pop-up). Yap-o-Matic
  stops typing, nothing is sent, and "Recent" in the tray menu has the text.

## 0.30.1 — 2026-11-20

- Dictating no longer sometimes sends whatever you had copied instead of what you said. When the game
  ran slowly or stuttered (often right after the speech was turned into text), Yap-o-Matic put your
  clipboard back before WoW had pasted the message, so WoW pasted your clipboard. It now waits until
  the game has caught up. The message goes out as fast as before.

## 0.30.0 — 2026-11-18

- A dictation longer than one chat message (255 characters) now sends only its first message on
  every chat. The rest waits in the confirm box, and each Enter you press sends the next part. Before,
  party, raid, guild and whispers got every part at once, so one dictation could post several
  messages without you pressing a key.

## 0.29.1 — 2026-11-17

- Debug recordings made with Whisper now also save how sure Whisper was of each word. This is for
  measuring whether a later fix should only touch the words it was unsure of. Nothing you see or
  send changes, and it costs no time.

## 0.29.0 — 2026-11-17

- Parakeet, the speech engine for PCs without an NVIDIA graphics card, makes far fewer mistakes: on
  real game chat about 1 word in 7 comes out wrong, down from more than 1 in 3. It used to cut off the
  last word ("Slash R" for "Slash roll"), add a "Mm." at the end, and drop whatever came after a pause
  behind the channel word ("Reply. No, you didn't" came out as "Reply."). Those now happen much less.
- Parakeet no longer takes your player names and channel words as spelling hints. They made it worse
  overall, turning ordinary words into names ("out for a stroll" into "Officer"). Names still reach
  chat through the addon's name matching.

## 0.28.0 — 2026-11-17

- Dictation now ends after 1.5 seconds of silence instead of 2, so each message goes out about half a
  second sooner. This only changes the default for new installs: an existing settings file keeps the
  value it has, so set **Send after you pause for** to 1.5 in the app's Settings to get it. If it cuts you off
  mid-sentence, raise it again there. The setting's note now says what the default is.

## 0.27.0 — 2026-11-17

- The lists (channel words, corrections, slang, player names, nicknames ...) moved off the options page
  into their own window: pick a list on the left, edit it on the right. Open it with the list buttons on
  the options page, which show how many entries each list has, or type `/yom lists`.
- The list window checks each line as you type and says what's wrong, for example a nickname without
  "= First Surname", or a channel word that goes to a chat that doesn't exist. Lines like that used to
  be dropped silently on save; now Save waits until they're fixed.
- The options page is much shorter now that it only holds settings.

## 0.26.0 — 2026-11-16

- The addon options page is sorted into three sections, **Sending**, **Text** and **Names**, with each
  setting next to the lists it goes with.
- Scrolling the options page no longer stops when the pointer is over one of the text boxes: a box
  only takes the mouse wheel while it has more text to scroll in that direction.
- Text boxes with more text than fits show a thin scroll bar.

## 0.25.0 — 2026-11-16

- New addon option **Remove quote marks**, on by default: the "quotes" speech recognition puts around
  words for no reason are dropped and the words kept, so chat doesn't look like a bot wrote it. Only
  double quotes; apostrophes (don't, Thrall's) are kept.
- The *Lowercase the first letter* checkbox is now a **Letter case** dropdown: as heard, lowercase the
  first letter, or **all lowercase**. All lowercase writes player names small too but keeps your Slang
  list's spelling (LFM, DPS). Misheard names are still fixed first, and who a whisper goes to isn't
  affected. If you had the checkbox on, you get *Lowercase the first letter*.

## 0.24.0 — 2026-11-16

- Whisper now always weighs 5 readings of what you said (beam 5): on 103 real game messages that
  halved its mistakes, from 8 % of words to 4 %, and weighing 8 did no better. The Speech page offers
  just Whisper and Parakeet; the *beam 8* and plain Whisper choices are gone, and a settings file that
  still names one runs beam 5.
- Debug background engines (`DebugShadowEngine`) now load only the other engine, Parakeet beside
  Whisper or Whisper beside Parakeet, instead of all four choices.

## 0.23.0 — 2026-11-16

- Yap-o-Matic now sleeps while WoW: Forever isn't running: the speech engine isn't loaded and the
  hotkey is free for other programs. It wakes up by itself when the game starts (the engine loads in a
  few seconds, well before you're logged in) and goes back to sleep a minute after the game closes.
  With *Start Yap-o-Matic when I sign in to Windows* on, it's effectively started with WoW. Opening the
  main window or the setup guide wakes it too; if the game isn't found, it stays awake as before.

## 0.22.1 — 2026-11-15

- Fixed: the tray menu's bottom (Exit) could be hidden under the taskbar. It now always opens fully
  above the taskbar, or beside or below it when the taskbar is on another edge of the screen.

## 0.22.0 — 2026-11-15

- The settings window is now Yap-o-Matic's main window (double-click the tray dot), redone for players
  who aren't technical. Its Home page says whether it's ready and how to talk, checks your microphone,
  WoW, Discord and speech engine (click one to fix it), and lists your recent messages (click one to copy
  it). A page each for Talking, Discord, Game, Speech, Advanced and About, in the style of Windows 11's
  Settings, light or dark with Windows.
- Changes save and apply as you make them: no Save or Cancel. Your hotkeys keep working while the window
  is open, except while you're changing one.
- Timings are sliders that say what they mean, on and off settings are switches, the talk key is drawn as
  keys, and setting up Discord's mute is three numbered steps with a countdown on the "press it for me"
  button.
- The tray menu's *Settings…* is now *Open Yap-o-Matic*.
- Start with `--light` or `--dark` to see the other look whatever Windows says.

## 0.21.0 — 2026-11-15

- Double-click the tray dot to open Settings. It's bold in the right-click menu, as the default.
- The settings window, setup guide and tray menu are dark when Windows is set to dark apps, and light
  when it isn't. The green and red status messages and the links get lighter shades on dark, so they
  stay readable.

## 0.20.1 — 2026-11-15

- Changes to the developer tools only.

## 0.20.0 — 2026-11-15

- Changes to the developer tools only.

## 0.19.4 — 2026-11-15

- Fixed: a whisper to someone whose known name has no surname could lose the first word of the
  message. "Whisper Thrall, hi there" sent only "there": the name and the next word together were
  close enough to the name to count as it. Two words are now only taken as a name when the known
  name has two parts.

## 0.19.3 — 2026-11-15

- Changes to the developer tools only.

## 0.19.2 — 2026-11-15

- Changes to the developer tools only.

## 0.19.1 — 2026-11-15

- Changes to the developer tools only.

## 0.19.0 — 2026-11-14

- Changes to the developer tools only.

## 0.18.12 — 2026-11-14

- Changes to the developer tools only.

## 0.18.11 — 2026-11-14

- Changes to the developer tools only.

## 0.18.10 — 2026-11-14

- Changes to the developer tools only.

## 0.18.9 — 2026-11-14

- Changes to the developer tools only.

## 0.18.8 — 2026-11-14

- `/yom names` also lists the invite, duel, trade and group events the addon listens for: how many
  of each it has seen since login or `/reload` and the last name each gave, or that this client
  doesn't have that event. A name already known from a likelier source, such as an inviter who is
  now in your group, is listed under that source instead.

## 0.18.7 — 2026-11-13

- Changes to the developer tools only.

## 0.18.6 — 2026-11-13

- Whisper names and names in messages also match players who just interacted with you: whoever
  invited you to a group or guild, challenged you to a duel, asked to trade or opened a trade with
  you, and anyone who just left your group. They rank right after recent whisperers, ahead of
  friends and guild, and are remembered whichever chats you learn names from. `/reload` forgets them.

## 0.18.5 — 2026-11-13

- Changes to the developer tools only.

## 0.18.4 — 2026-11-13

- Changes to the developer tools only.

## 0.18.3 — 2026-11-13

- Changes to the developer tools only.

## 0.18.2 — 2026-11-13

- Changes to the developer tools only.

## 0.18.1 — 2026-11-13

- Changes to the developer tools only.

## 0.18.0 — 2026-11-13

- A misheard channel word is now matched by how it sounds, not only how it's spelled: letters that
  sound alike (d/t, i/y, b/p, c/k/g and so on) barely count against it. "Pardi, …" goes to party.
- With Channel fallback set to **None**, the match is looser still, because the first word has to be
  a channel word: "Cardi, I'm in Durotar" goes to party. With Last or Custom it stays strict, so
  "Wait, what?" isn't sent to raid.
- Debug and the debug log mark these matches: `Cardi -> party (by sound)`.

## 0.17.3 — 2026-11-13

- The hover description of **Learn corrections** now explains it from your side: what a correction is,
  the two ways to make one, what each choice does, and where the remembered ones can be changed.

## 0.17.2 — 2026-11-12

- Changes to the developer tools only.

## 0.17.1 — 2026-11-12

- Debug recordings are no longer deleted after 30 days or beyond the newest 500: they stay until you
  delete them yourself. The `DebugKeepClips` and `DebugKeepDays` settings are gone; if they're in your
  settings file they're removed without a notice.

## 0.17.0 — 2026-11-12

- The addon can learn the words it keeps getting wrong. Correct a message in the confirm box, or type
  `/yom fix` after one that came out wrong and say what you meant, and it works out which words were
  misheard ("suck you buzz" = "succubus"). `/yom learn` saves the correction it offers, and from then
  on those words come out right. `/yom unlearn` takes the last one back.
- New option **Learn corrections** (or `/yom learn ask | twice | auto`): ask each time (the default),
  save a correction the second time you make it, or save every one at once.
- `/yom fix` now works without the debug log turned on.
- More slang and spelled-out abbreviations are fixed out of the box: OOM, AoE, BiS, PST, LFW, LF3M
  and others. Settings you already have get the new entries added once; your own entries are kept.
- The addon's debug log keeps the last 500 dictations instead of 50.

## 0.16.2 — 2026-11-11

- Updating from WoW Dictate (or from 0.15–0.16.1 installed over it) now also moves the program out of its
  old `WoW Dictate` folder into one called `Yap-o-Matic`. If you had *Start when I sign in to Windows*
  ticked, start Yap-o-Matic once by hand after this update so it can point Windows at the new place.

## 0.16.1 — 2026-11-11

- Windows notifications (and Task Manager) now say "Yap-o-Matic" instead of "YapOMatic".
- The installer file is now named `Yap-o-Matic-x.y.z.exe`.

## 0.16.0 — 2026-11-11

- The chat commands are renamed to match: `/dictate` is now `/yom` (or `/yapomatic`), so for example
  `/dictate debug on` becomes `/yom debug on`. `/yap` on its own opens the settings too. The old
  commands no longer work.
- If you also use the Yapbook addon, it wants `/yap` as well, and dictation may stop arriving while
  both are turned on.

## 0.15.0 — 2026-11-11

- WoW Dictate is now called **Yap-o-Matic**. Everything works as before, under the new name: the app,
  the addon (Options > AddOns > Yap-o-Matic) and the installer.
- Updating keeps everything: close WoW Dictate, run the new installer, and your settings, the
  downloaded speech files and the addon's options carry over. Restart WoW afterwards so it sees the
  renamed addon.
- `/dictate` still works, and `/yapomatic` and `/yom` now do the same (changed in 0.16.0).

## 0.14.3 — 2026-11-10

- The controller notes (the chat box had to be closed after a dictation, and where the keyboard was
  afterwards) no longer print in chat with `/dictate debug on`. They're saved in the addon's debug log
  instead, with `/dictate debug log on`.

## 0.14.2 — 2026-11-10

- For tracking down the controller problem: with `/dictate debug on`, the addon now also says in chat,
  half a second after each dictation, where the keyboard is (which box has it, whether the chat box is
  open, and whether a controller addon is loaded). Nothing changes with debug off.

## 0.14.1 — 2026-11-10

- On a controller the chat box could stay open after a dictation, so you had to press Escape to keep
  playing. The addon's check for that now looks for the chat box in more ways, closes it even when it
  isn't the one holding the keyboard, and checks a second time a moment later. With `/dictate debug on`
  it says in chat when it had to close one.

## 0.14.0 — 2026-11-10

- **Whisper is now only for PCs with an NVIDIA graphics card.** On a processor it took 3 to 12 seconds
  per message and often got the channel word wrong ("Killed" for "Guild"), so it isn't offered there
  any more. A PC without an NVIDIA card uses **Parakeet**, downloaded on the first start (it used to
  get a small Whisper model, and Parakeet only if you found the Download button).
- Updating on a PC without an NVIDIA card: the next start asks to download Parakeet (0.7 GB) if it
  isn't there yet, and deletes the small Whisper model (0.5 GB) that is no longer used.
- The "Use the NVIDIA GPU for Whisper" checkbox is gone. To keep the graphics card free for the game,
  pick Parakeet. A settings file that had it unticked now says Parakeet.
- If Whisper can't start on the graphics card, WoW Dictate says so and uses Parakeet, instead of
  quietly running Whisper on the processor.

## 0.13.1 — 2026-11-10

- Changing the GPU checkbox in Settings now asks whether to restart WoW Dictate, and restarts it for you
  on Yes. Before, a balloon told you to exit and start it again yourself.

## 0.13.0 — 2026-11-10

- Changing the **Speech engine** no longer needs a restart. Pick one, click Save, and the app switches by
  itself: the engine in use keeps working until the new one is ready, and a balloon says when it has
  taken over. Between the Whisper choices it's immediate; to or from Parakeet takes a couple of seconds.
  Finishing the Parakeet download switches the same way. The GPU checkbox still needs a restart.

## 0.12.0 — 2026-11-10

- Debug recordings with `DebugShadowEngine` now run every speech engine choice you didn't pick on each
  recording, not just one: Whisper, Whisper beam 5, Whisper beam 8 and Parakeet. Each result is saved with
  the recording, and the developer tool scores them all. The Whisper choices share one loaded model,
  so this takes no more memory than before.

## 0.11.0 — 2026-11-10

- Two new speech engine choices in Settings: **Whisper, beam 5** and **Whisper, beam 8**. Whisper then
  weighs several readings of what you said before choosing one, which fixed a misheard game word in
  testing ("succubus"), for a few hundredths of a second more per message. Restart after switching.

## 0.10.5 — 2026-11-10

- Debug recordings get their right answers (confirm-box edits, `/dictate fix`) as soon as you `/reload`
  or log out. Before, they were only picked up when the next dictation started, so the last ones of a
  session looked unlabelled.

## 0.10.4 — 2026-11-09

- Whisper is now the default speech engine on a PC with an NVIDIA graphics card; Parakeet stays the
  default without one. On real game dictation Whisper was clearly more accurate, and Parakeet often
  dropped everything after a pause ("Party." with the message missing). A settings file from an older
  version keeps its engine: pick Whisper in Settings to switch.

## 0.10.3 — 2026-11-09

- Fixed: edits to the settings file could disappear. Clicking **Save** in the Settings window wrote back
  the settings as they were when the window opened, over changes made in the file meanwhile (its "More
  settings in the file…" link opens it right there). Save now changes only what the window shows.
- Setting names WoW Dictate doesn't know (a typo) are no longer deleted when the file is rewritten; a
  balloon names them. Names are read in any letter case.
- A settings file with a mistake is copied to `config.invalid.json` before anything overwrites it.

## 0.10.2 — 2026-11-09

- The old developer-mode names (`DevMode` and the rest, `/dictate dev`) are no longer read; they were never
  used anywhere.

## 0.10.1 — 2026-11-09

- Developer mode is now **debug recordings**, next to the existing chat debug: `"DebugRecordings": true`
  (and `DebugShadowEngine`, `DebugKeepClips`, `DebugKeepDays`) in the settings file, `/dictate debug log on`
  in WoW, and **Debug** in the tray menu.

## 0.10.0 — 2026-11-09

- Developer mode: `"DevShadowEngine": true` loads the other speech engine as well and runs it on each
  recording after the message is sent, so Whisper and Parakeet are compared on everything you say.
  The developer tool shows how both did and where they disagreed.

## 0.9.1 — 2026-11-09

- Developer mode: the addon's log also notes how it decided the channel, the closest known names to a
  whisper name, tied names, names fixed in the message and how many names it knew. The developer tool
  uses it to say why each whisper went right or wrong: misheard, matched to someone else, or not known.

## 0.9.0 — 2026-11-09

- Hidden developer mode for measuring speech recognition on real use: `"DevMode": true` in the settings
  file saves each dictation's audio and what became of it. In WoW, `/dictate dev on` logs what each
  dictation turned into, and `/dictate fix` lets you type what you actually said. The developer tool
  scores the engines on those recordings. Off unless you turn it on.

## 0.8.1 — 2026-11-09

- The addon now saves only your friends (including Battle.net friends) and guild at logout. Group, target,
  whisper and chat names from the last session were out of date by the time the app read them, and pushed
  friends out of the speech engine's hints. In game, names are still matched against everyone as before.

## 0.8.0 — 2026-11-09

- At logout and `/reload` the addon saves the names it knew (friends, group, people who whispered you,
  guild, people in chat) for each character. The speech engine now listens for your friends, group and
  whisperers too, not only your Player names list.

## 0.7.0 — 2026-11-09

- New **Speech engine** setting with a second engine, **Parakeet**. It runs on the processor, so it's fast
  without an NVIDIA card and leaves the graphics card to WoW. It also gets more player names right. Download
  it (0.7 GB) in Settings, then restart. Parakeet is the default once it's downloaded; until then Whisper runs.
- Parakeet takes up to 100 names and words from your addon lists as hints (Whisper takes 25).

## 0.6.2 — 2026-11-09

- Clearer hints in the addon options: plain wording, and the grey line under each box says what to type.

## 0.6.1 — 2026-11-09

- Channel fallback in the addon options is now a dropdown. The target box only appears when Custom is picked.

## 0.6.0 — 2026-11-09

- The tray menu's **Recent** list replaces "Copy last". It shows your last 10 dictations: what was heard, and
  whether it was typed into WoW or why not (cancelled, nothing heard, WoW not in front, …). Click one to copy it.

## 0.5.0 — 2026-11-09

- A slightly misheard channel word still works: "Gild, …" goes to guild, "Replied, …" is a reply.
- New addon option **Channel fallback**: what happens when you don't say a channel word. None (send nothing),
  Last (your last channel) or Custom (a target you pick). New installs use None; existing installs keep Last.
- With None, any first word can be a misheard channel word, even without a pause after it.

## 0.4.2 — 2026-11-09

- The version now shows in the tray icon's tooltip and the Settings window title.
- "Replying, …" counts as a reply. Whisper sometimes hears "Reply," that way.
