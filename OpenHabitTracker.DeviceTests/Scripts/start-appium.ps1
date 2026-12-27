# Starts the Appium server the device tests connect to, on the default port 4723.
# adb_shell lets tests read dumpsys output (alarms, notification channels) through mobile: shell.
# chromedriver_autodownload fetches the Chromedriver that matches the emulator's WebView, which the WEBVIEW context needs.
# The log of the last start is kept in appium.log, because a lost connection leaves its cause only there.

$ErrorActionPreference = 'Stop'

. "$PSScriptRoot/appium-env.ps1"
. "$PSScriptRoot/work-folder.ps1"

New-Item -ItemType Directory -Force $DeviceTestsFolder | Out-Null

appium server --address 127.0.0.1 --port 4723 --log (Join-Path $DeviceTestsFolder 'appium.log') --allow-insecure 'uiautomator2:adb_shell,uiautomator2:chromedriver_autodownload'
