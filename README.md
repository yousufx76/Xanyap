<img src="logo.png" width="120" alt="Xanyap's logo, an unimpressed chat bubble">

# Xanyap: voice messages for Discord on PC

**We need to talk. On Discord. From your PC.**

Discord only lets phones send voice messages. So you record on your phone, send the file to yourself, download it, and upload it to Discord. For every. Single. Voice message.

Xanyap is a free Windows app that ends this. Record, click once, and it's in the chat. It's a [XANIN XZ](https://xaninxz.com/) project, and it will judge you a little.

**[Website](https://apps.xaninxz.com/xanyap/)** · **[Download Xanyap for Windows](https://github.com/yousufx76/Xanyap/releases/latest/download/Xanyap-Setup.exe)** · **[Old version, 1.1](https://github.com/yousufx76/Xanyap/releases/tag/v1.1)**

## New in 1.2

- **Put in chat**: one click puts your voice in the Discord chat you have open.
- Three settings behind the gear, all off until you turn them on: put it in the chat by itself, press Enter to send it, and delete the file once it's sent.
- **Open folder** moved from the popup to settings.

## Install it

1. Download the setup file and open it. Browser complains? Choose **Keep**.
2. Blue Windows warning? Click **More info**, then **Run anyway**. Xanyap isn't signed, because signing costs money and this is free.
3. Click **Install**. Leave **Start with Windows** ticked. You'd forget otherwise.
4. Look next to the clock, behind the **^** arrow. The unimpressed face is yours now.

It needs 64-bit Windows 10 or 11. It does not need your phone.

Downloaded the code as a zip instead? Bold. The app is in there too: `public/Xanyap-Setup.exe`.

## Send a voice message on Discord from your PC

1. Press **Ctrl+Alt+V**, or click the face next to the clock.
2. Click **Record**, say something worth hearing, click **Done**.
3. Click **Play**. Regret it. Click **Delete**. Record again.
4. Open the chat in Discord, click **Put in chat**, then press Enter. Dragging it or pressing **Ctrl+V** works too.

Too much work? Turn on the settings under **After recording** and it does all of step 4 itself. Check which chat is open first. It won't.

## Things you will ask anyway

- **"Will it look like a normal Discord voice message?"** No. It arrives as an audio file with a play button. Only Discord's mobile app can send the bubble with the little waves.
- **"Does it change Discord or need my login?"** No. **Put in chat** brings Discord to the front and pastes the file, the way you would. It presses Enter only if you turn that on. With deleting after sending on, it also checks whether you pressed Enter in Discord. No other key, and nothing you type.
- **"Where do my recordings go?"** Nowhere, unless you send them. They delete themselves after 5 minutes, a time you pick, or once they're sent if you turn that on. Messages you already sent are fine.
- **"My voice is too low."** Quiet voices are boosted automatically. There's also a volume slider behind the gear.
- **"I closed it and it's still there."** ✕ only hides it. Right-click the icon and choose **Exit**. It won't be hurt.
- **"How long can I talk?"** Free Discord allows 10 MB, roughly 14 minutes. Please don't.
- **"How do I remove it?"** Windows Settings > Apps. Your phone missed you anyway.

## For people who actually read code

- `src/` is the app and its installer, in C#. `build.ps1` builds both with the compiler that ships with Windows.
- `public/` holds the ready-made setup file. The website lives at https://apps.xaninxz.com/xanyap/, and `vercel.json` sends the old address there.

A [XANIN XZ](https://xaninxz.com/) project, built by Master Kaizo. Not affiliated with Discord.
