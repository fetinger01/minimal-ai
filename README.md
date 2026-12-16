# Minimal AI

A window onto the web assistants you already use, with one row of tabs. No title bar, no menus,
no settings, no account with Minimal. The row ends in five small buttons: reload, always on top,
usage, new window and close. Under the row, the window is the assistant's own page.

Version 0.3.4, for Windows 10 and 11. Minimal AI is a working name.

It opens Claude, ChatGPT, Grok, Hark and Perplexity. Each tab is an assistant plus an account,
and every account keeps its own sign-in, so two accounts of the same assistant stay signed in
side by side: a personal Claude seat in one tab and a work seat in the next.

Minimal AI is not an assistant. It is not made by, or affiliated with, Anthropic, OpenAI, xAI,
Hark or Perplexity. Their names and marks belong to them and appear here only to say which
service a tab opens. You sign in on each assistant's own page, under that assistant's terms.

## Controls

| Action | Input |
|---|---|
| New tab | `Ctrl+T`, or click `+`. A small list drops down; click an assistant or press its number |
| Same assistant, another account | click the small `+` at the end of its line, or hold `Shift` while choosing, or `Ctrl+Shift+T` from a tab |
| Forget an account | click the small `×` at the end of its line twice, or `Delete` twice |
| Switch tab | click it, turn the mouse wheel over the row, `Ctrl+Tab` / `Ctrl+Shift+Tab`, `Ctrl+1` to `Ctrl+8`, `Ctrl+9` for the last |
| Close tab | the `×` on the tab, `Ctrl+W`, or middle-click. Closing a window's last tab closes the window, unless it is the only window |
| New window | the button before the close mark, or `Ctrl+N` |
| Tab into its own window | drag the tab down or up out of the row. It keeps its page as it is and follows the mouse until you let go |
| Reload | the first button, `Ctrl+R` or `F5` |
| Always on top | the pin button (filled when on), or "Always on top" in the window menu |
| Usage | the clay-red bars. Opens the assistant's own usage page for the account in the current tab |
| Move window | drag an empty part of the row, or drag the tab when it is the window's only one |
| Resize | drag any edge or corner |
| Maximize / restore | double-click an empty part of the row, `Win`+arrows |
| Minimize, window menu | right-click an empty part of the row, `Alt+Space`, `Win`+`Down` |
| Close | the `×` at the far right of the row, or `Alt+F4`. The last window to close comes back next time, with its tabs |

Everything inside a tab (scrolling, zoom, find, copy, the right-click menu with back and forward,
downloads, the microphone prompt) is the web engine's own and works as it does in Microsoft Edge.

The list of assistants is frosted glass: the page behind it shows through, blurred. That needs
Windows 10 version 1803 or later; its corners are rounded on Windows 11.

Each line of the list carries the assistant's own small mark, between the number and the name.
Minimal AI draws the five marks itself, as plain shapes, so they are sharp at any size.

Rest the pointer on a button and its name appears under it.

## Usage

The usage button shows nothing of its own. It opens the page where the assistant itself reports
your usage, in a tab on the same account: Claude's Settings, Usage page, Perplexity's Usage page,
and for ChatGPT the Codex usage page (ChatGPT has no page for chat limits). Grok keeps usage
inside its Settings with no address of its own, and Hark has no usage page, so the button is
faint on those tabs. Pressing it again on an open usage tab reloads the numbers.

## Windows

There can be several windows. Each has its own tabs and its own always-on-top setting, and all of
them share the same accounts. A window that is closed while others stay open is gone, the way a
browser window is; the last window to close is the one that comes back next time. Windows closed
within ten seconds before that last one were closed to quit, so they come back too, and an empty
window never takes the place of one that closed with tabs open. The same goes for tabs: when a
window closes with no tab left open, within ten seconds of the last one closing, the tabs closed
in that run come back with it. Tabs of an account that was forgotten never come back.

## Accounts

An assistant starts with one account. Adding another shows it in the list as `Claude 2`, and so
on. Each account has its own storage for cookies and sign-ins inside the web engine. Tabs on the
same account share a sign-in; tabs on different accounts never see each other's.

Forgetting an account closes its tabs and deletes its storage from this PC. It does not touch the
account itself.

## What it keeps, and where

Everything of yours is in `%LOCALAPPDATA%\MinimalAI`:

- `session.json`: where each window was, which tabs were open, which accounts exist.
- `Engine\`: the web engine's storage, one profile per account. Sign-ins live here.

Minimal AI makes no network connection of its own, and it does not read, copy or send cookies,
passwords or anything on a page. It puts no script into any page. From a page it takes only what a
browser shows on a tab: the title and the address. To remove every trace of your use, delete that
folder.

The traffic is the pages you open, and what Microsoft's web engine sends by itself:

- Minimal AI includes Microsoft Defender SmartScreen, which is part of the engine and is left on.
  To warn about unsafe sites it collects and sends your information to Microsoft, as the
  [Microsoft Privacy Statement](https://aka.ms/privacy) describes.
- The engine sends Microsoft the diagnostic data it requires, and the optional kind when Windows
  allows it (Settings, Privacy & security, Diagnostics & feedback).
- Crash reports of the engine are not sent: Minimal AI tells the engine to keep them on this PC.

Microsoft's own account of this is
[Data and privacy in WebView2](https://learn.microsoft.com/microsoft-edge/webview2/concepts/data-privacy).

One file lives elsewhere. `MinimalAi.exe` carries the engine's small loader, `WebView2Loader.dll`,
and .NET unpacks it into a folder under `%TEMP%\.net` when the program starts. It is Microsoft's
code and holds nothing of yours, and it can be deleted while Minimal AI is closed.

## Known limits

- The desktop-only features of each assistant's own app (local files, computer control) are not
  here. Anything the assistant runs in the cloud from its web page is.
- Google may refuse "Continue with Google" inside any app that is not a full browser. If it does,
  sign in with email instead.
- Releases are not code-signed yet, so the browser and Windows SmartScreen warn about the download.

## Install

Download `MinimalAi-Setup-x64.exe` from the [newest release](https://github.com/fetinger01/minimal-ai/releases/latest),
or `MinimalAi-Setup-arm64.exe` for an Arm PC. It installs for your user account without admin
rights and adds a Start menu entry. If the Microsoft .NET Desktop Runtime 10 is missing, it
downloads Microsoft's installer for it and runs it. The portable zips hold `MinimalAi.exe` and the
two license texts.

The pages are drawn by the Microsoft Edge WebView2 Runtime, which is part of Windows 11 and
already on most Windows 10 PCs.

Uninstalling removes the program. The remembered tabs and the sign-ins stay in
`%LOCALAPPDATA%\MinimalAI` until you delete that folder.

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1 -Arch x64 -Version 0.0.0-dev
```

Needs the .NET 10 SDK and Inno Setup 6, and writes the installer and the portable zip to
`dist\release`. Add `-Stage Publish` to get `MinimalAi.exe` alone in `dist\publish\x64`.
`scripts\test-install.ps1` installs, opens and uninstalls a built installer, and CI runs it on
every push. `python make-icon.py` redraws `app.ico`.

## How it is made

Nine small C# files and one package, `Microsoft.Web.WebView2`, the bridge to the web engine that
ships inside Windows.

- `src/Program.cs`: starts the app once.
- `src/Hub.cs`: what the windows share: the session, the web engine, the list of windows.
- `src/Assistants.cs`: the list of assistants and their usage pages. Adding one is one line.
- `src/ShellWindow.cs`: one window: its tabs, the accounts, the keys.
- `src/TabRow.cs`: the row of tabs and buttons, and how every mark is drawn.
- `src/Chooser.cs`: the list that drops from the plus, and its frosted glass.
- `src/Marks.cs`: the small mark drawn beside each assistant's name in the list.
- `src/Session.cs`: what is remembered between launches.
- `src/Ties.cs`: cuts the two ties between a page and the window it was made in, so that a page
  that closes itself, or the closing of its first window, does not take a window or a tab with it.
  `tests/ties/` is a small Windows program that proves it against the real engine.

## License

MIT, see `LICENSE`. `THIRD-PARTY-NOTICES.md` lists the Microsoft code inside the program and says
whose the five marks in the list are.
