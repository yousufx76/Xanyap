# Xanyap

Voice messages for Discord on a PC, without the WhatsApp detour.

## Install

Run `build.ps1` to create `Xanyap Setup.exe`, open it and click **Install**. **Start with Windows** is already ticked; untick it if you don't want that. That one file is all you need to share. It needs 64-bit Windows 10 or 11, and no admin rights. Windows may show a SmartScreen warning because the installer is unsigned.

Xanyap then sits next to the clock, behind the **^** arrow. To remove it, use Windows Settings > Apps.

## Use

1. Click the tray icon or press **Ctrl+Alt+V**.
2. Click **Record**, talk, then click **Done**. **Pause** and **Resume** if you need a break.
3. Click **Play** to check it. Not happy? Click **Delete** and record a new one.
4. Drag the card from the popup into Discord, or press **Ctrl+V** in the chat.

- The gear opens voice settings: microphone, volume with a live level bar, and an automatic boost for quiet voices (on by default).
- Recordings are temporary. They are permanently deleted 5 minutes after recording, or when you exit the app. Click **Deletes after** in the popup to choose 1, 5, 10, 30 or 60 minutes.
- Send the message in Discord before the time runs out. Messages already sent are not affected.
- **✕** puts the popup away next to the clock, so the icon and Ctrl+Alt+V keep working. To exit completely, right-click the icon and choose **Exit**.
- Free Discord allows 10 MB per file, roughly 14 minutes of voice.

To rebuild after changing the code, run `build.ps1`.
