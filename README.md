# DeskClock

Clocks that sit on the Windows 11 desktop. Native WinUI 3, built for ARM64 (Snapdragon PCs).

Four styles, shown one at a time or together:

- **Bare**: large thin numbers and the date, straight on the wallpaper
- **Glass card**: dark frosted card with seconds, the date and this week's days
- **Calendar**: light frosted card with the time and this month's calendar
- **Two time zones**: your time beside a second city

Drag a clock to move it. Right-click a clock, or the DeskClock icon near the taskbar clock, for the menu.
The clocks sit on the desktop behind open windows and come forward when you show the desktop (Win+D).

## Install

Download `DeskClock-ARM64.exe` from the latest release and run it. Windows may say "Windows protected your PC"
because the file isn't signed: click **More info**, then **Run anyway**. No administrator rights are needed.

## Build

GitHub Actions builds the app on every push (`.github/workflows/build.yml`): `dotnet publish` for `win-arm64`,
an Inno Setup installer, then an install, self-test and screenshots on a real ARM64 Windows machine.
