<img src="logo.png" width="120" alt="Xanyap's logo, an unimpressed chat bubble">

# Xanyap

**We need to talk.**

You record a voice message on WhatsApp. You send it. You download it. Then you upload it to Discord. For every. Single. Voice message.

Master Kaizo saw this and built you an app.

## Get it

**[Download Xanyap Setup.exe](https://github.com/yousufx76/Xanyap/raw/main/public/Xanyap-Setup.exe)** and open it. That's the whole guide, but we both know you'll need the rest:

1. Browser complains? Choose **Keep**.
2. Blue Windows warning? Click **More info**, then **Run anyway**. Master Kaizo didn't pay for a signature.
3. Click **Install**. Leave **Start with Windows** ticked. You'd forget otherwise.
4. Look next to the clock, behind the **^** arrow. The unimpressed face is yours now.

Downloaded the code as a zip instead? Bold. The app is in there too: `public/Xanyap-Setup.exe`.

It needs 64-bit Windows 10 or 11. It does not need WhatsApp.

## Use it

1. Press **Ctrl+Alt+V**, or click the face next to the clock.
2. Click **Record**, say something worth hearing, click **Done**.
3. Click **Play**. Regret it. Click **Delete**. Record again.
4. Drag it into Discord, or press **Ctrl+V** in the chat.

Things you will ask anyway:

- **"My voice is too low."** Quiet voices are boosted automatically. There's also a volume slider behind the gear.
- **"Where did my recording go?"** It deleted itself after 5 minutes. You can change the time. Messages you already sent are fine.
- **"I closed it and it's still there."** ✕ only hides it. Right-click the icon and choose **Exit**. It won't be hurt.
- **"How long can I talk?"** Free Discord allows 10 MB, roughly 14 minutes. Please don't.
- **"How do I remove it?"** Windows Settings > Apps. WhatsApp missed you anyway.

## For people who actually read code

- `src/` is the app and its installer, in C#. `build.ps1` builds both with the compiler that ships with Windows.
- `public/` is the website. Import this repo into Vercel and deploy. `vercel.json` handles the settings.

Built by Master Kaizo, for one specific person. Not affiliated with Discord or WhatsApp.
