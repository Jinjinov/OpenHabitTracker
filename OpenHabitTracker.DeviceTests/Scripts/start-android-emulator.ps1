# Starts an Android emulator for the MAUI Android launch configuration and waits until Android has booted,
# so the app can be deployed as soon as the script ends. Does nothing when an emulator is already running.
# The launch configuration targets emulator-5554, the adb serial of the first emulator, whatever its AVD.

param(
    # Any AVD that 'emulator -list-avds' lists; the first one when none is given.
    [string]$Avd
)

$ErrorActionPreference = 'Stop'

$Serial = 'emulator-5554'

$sdk = @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, 'C:\Program Files (x86)\Android\android-sdk') |
    Where-Object { $_ -and (Test-Path $_) } |
    Select-Object -First 1
if (-not $sdk) { throw 'No Android SDK found; set ANDROID_HOME to its folder' }

$exe = if ($IsWindows) { '.exe' } else { '' }
$emulator = Join-Path $sdk "emulator/emulator$exe"
$adb = Join-Path $sdk "platform-tools/adb$exe"

if (@(& $adb devices) -match "^$Serial\s+device") {
    Write-Host "$Serial is already running"
    return
}

if (-not $Avd) {
    # The list can start with INFO and WARNING lines from the emulator itself.
    $Avd = & $emulator -list-avds | Where-Object { $_ -and $_ -notmatch '^(INFO|WARNING)' } | Select-Object -First 1
    if (-not $Avd) { throw 'No AVD found; create one with Android Studio or avdmanager' }
}

# Started as its own process, so the emulator keeps running after the task's terminal closes.
$start = @{ FilePath = $emulator; ArgumentList = @('-avd', $Avd) }
if ($IsWindows) { $start.WindowStyle = 'Hidden' }
Start-Process @start

& $adb -s $Serial wait-for-device

# The device appears in adb long before Android has finished booting, and a deploy before that fails.
$deadline = (Get-Date).AddMinutes(5)
while ("$(& $adb -s $Serial shell getprop sys.boot_completed 2>$null)".Trim() -ne '1') {
    if ((Get-Date) -gt $deadline) { throw "$Avd did not finish booting within 5 minutes" }
    Start-Sleep -Seconds 2
}

Write-Host "$Avd is running as $Serial"
