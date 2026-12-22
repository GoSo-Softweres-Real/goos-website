# GoOS Phone Link & Remote Desktop (GoOS 2.6.0)

GoOS Phone Link connects an Android phone to GoOS over your local Wi-Fi network. It powers the Phone Link page, Settings > Connect to Desktop (Remote Desktop), and QR login on the lock screen.

## What you need

- Windows 10/11 PC running GoOS 2.6.0+
- Android 8.0+ phone with `GoOS-PhoneLink.apk` installed (download from the GoOS website or the latest GitHub release)
- Phone and PC on the same Wi-Fi network
- If Windows Firewall prompts when GoOS starts, allow `GoOS.exe` on private networks

## Pairing (QR over Wi-Fi)

1. Open GoOS and go to **Start > Phone Link** (pinned tile, Apps, or Settings > Phone Link), or **Settings > Connect to Desktop**.
2. A QR code and 6-digit pair code are shown. Tap **New Code / QR** at any time to rotate them.
3. Open **GoOS Phone Link** on Android and tap **Scan QR** (or type the PC IP and pair code manually).
4. After scanning, the phone pairs and shows its battery, Wi-Fi, Bluetooth and network status on GoOS.

## QR login / unlock

- Lock GoOS (Start > Lock or Settings > Security & Lock > Lock Now). The lock screen shows a pairing QR.
- On the phone, scan the lock-screen QR in GoOS Phone Link (or use an already paired phone) and tap **Unlock GoOS**.
- The phone sends an authenticated unlock request over the local network. You can still unlock normally with your GoOS PIN/password.

## Phone Link features

| Feature | How it works |
| --- | --- |
| Screen share | Tap **Share Screen** on the phone and approve Android's MediaProjection prompt. GoOS shows live frames under Phone Link > Phone preview. |
| File sharing | Tap **Share File** on the phone (or GoOS sends a pick request). Files up to 32 MB are saved in `<GoOS folder>\PhoneLink\Files`. |
| Phone wallpaper preview | Tap **Share Wallpaper** on the phone or GoOS; the phone wallpaper appears in the Phone Link preview. |
| Battery, Wi-Fi, Bluetooth, network | Sent automatically with the phone heartbeat while GoOS Phone Link is running. |
| Meta Messenger messages | Enable **Notification access** for GoOS Phone Link on Android (Message Access button opens settings). Messenger notifications are forwarded to the Phone Link Messages list. |
| Google Meet calls | GoOS can open Meet in a GoOS frame and ask the phone to open `meet.google.com/new`; the phone's Meet button does the same. |
| Meta Messenger shortcut | Opens the Messenger app on the phone (or messenger.com in a browser). |

## Remote Desktop (Connect to Desktop)

1. Pair the phone as above.
2. Tap **Remote Desktop** in the Android app.
3. The phone polls live JPEG screen frames from GoOS and displays them fit to the screen.
4. Touch controls: **tap** = left click, **double tap** = double click, **press and hold** = right click, **drag** = move pointer.
5. Toolbar: **R-Click**, **Scroll up/down**, **Keys** (Esc, Tab, Enter, Backspace, Del, Space, Win, Alt, arrow keys), **Close**.

Remote Desktop is intentionally limited to your local network: the GoOS listener binds to all local interfaces on port 47806 (or the next free port up to 47817) and requires the per-pair random token.

## Security notes

- Pairing requires the current 6-digit code shown in GoOS, which can be rotated at any time.
- After pairing, requests must include the random session token; **Disconnect / Unpair** on GoOS invalidates it.
- Traffic is plain HTTP on your LAN only; use this on trusted Wi-Fi networks. Do not port-forward port 47806 to the internet.
- Screen capture and remote control only happen while the phone is paired and actively requesting frames/sending input.

## Limitations

- Screen sharing needs Android's screen-capture permission every session and shows an ongoing notification. Some apps may block capture.
- Messenger forwarding reads notification text only; it does not read Messenger chats and requires Notification access permission.
- Google Meet is opened as a web link/app; there is no in-app calling account integration.
- The GoOS Phone Link APK is built by the **Build GoDroid and GoOS Phone Link APKs** GitHub Actions workflow. The GoOS server endpoints, pairing, file/message/wallpaper/screen upload, remote frame and input APIs are exercised by local tests; phone-side runtime behavior still depends on the Android device and its permission prompts.
