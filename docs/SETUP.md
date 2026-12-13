# Notification Hub

One window on your Windows PC that collects notifications from your iPhone
(iMessage, Snapchat, Discord, email and everything else) and from your PC apps,
sorted by app, and kept even after Windows clears them.

## How it works

The left side shows the time in New York and the weather in Mamaroneck, NY.

Your iPhone sends its notifications to your PC through Microsoft **Phone Link**
(over Bluetooth). Windows keeps them in its notification list, and Notification Hub
reads that list every few seconds, works out which app each one came from, and
shows them in one feed.

## Setup (about 10 minutes, one time)

### 1. Link your iPhone with Phone Link
1. On your PC, open **Phone Link** (search for it in the Start menu; if it's missing,
   install it from the Microsoft Store).
2. Choose **iPhone** and follow the steps: scan the QR code with your iPhone camera,
   and accept the Bluetooth pairing on both devices.
3. On your iPhone, go to **Settings > Bluetooth**, tap the **(i)** next to your PC and turn on
   **Show Notifications**, **Sync Contacts** and **Share System Notifications**.
4. In Phone Link on the PC, open **Settings > Features > Notifications** and make sure
   notification banners are turned on.

Test it: send yourself a message. A Phone Link popup should appear on your PC.

### 2. Allow notification access on Windows
1. **Settings > System > Notifications**: make sure notifications are on and **Phone Link** is on.
2. **Settings > Privacy & security > Notifications**: turn on
   **Let apps access your notifications** (Windows 11; on Windows 10 it's
   **Privacy > Notifications**).

### 3. Install Notification Hub
1. Unzip `NotificationHub.zip` and double-click **NotificationHub.exe**.
2. Windows may show **"Windows protected your PC"** because the app isn't signed.
   Click **More info**, then **Run anyway**.
3. Click **Yes** when it asks to install. It adds itself to the Start menu and desktop,
   starts with Windows, and shows up in **Settings > Apps** (so you can uninstall it there).
   No admin rights are needed. You can delete the downloaded file afterwards.
4. If Windows asks whether the app may access your notifications, click **Yes**.

Closing the window keeps the hub running in the **system tray** (the bell near the clock),
so it never misses a notification. Click the bell to open it again; right-click it to
quit or turn off **Start with Windows**.

To update, download the new version and run it: it offers to update the installed copy.

## If nothing shows up
- Click **Manage Notifications…** at the bottom. If it says it can't read notifications,
  change the dropdown to **Notification database** (this reads Windows' notification list
  directly and needs no permission).
- Make sure a Phone Link popup actually appears on the PC when your phone gets a
  notification. If it doesn't, the problem is the Phone Link pairing (step 1).
- Phone Link only works while your iPhone is nearby with Bluetooth on.

## A notification shows in the wrong app
Right-click it, choose **Copy details**, and send that text to Claude so the app
detection can be improved.

## Limits (from Apple / Phone Link, not this app)
- With an iPhone you get notifications, but not full message history, group chats
  or photos.
- Notifications only arrive while the phone is connected over Bluetooth.

## Your data
Everything stays on your PC. History is saved in
`%LOCALAPPDATA%\NotificationHub\history.json`. Delete that file to wipe it.

## Building it yourself (optional)
Install the [.NET 8 SDK](https://dotnet.microsoft.com/download), then in this folder:

```
dotnet run --project src/NotificationHub
```

To make a single .exe:

```
dotnet publish src/NotificationHub -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
