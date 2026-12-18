# Keeps Windows from going to sleep while a script builds and installs the builds under test, which a sleep stops halfway.
# Windows ties the request to the thread that makes it, the script's own, so it lasts until Stop-KeepAwake on the same thread.
# Only the system is held, never the display, which the Windows ScreenTests read.

if (-not ('OpenHabitTracker.DeviceTests.Power' -as [type])) {
    Add-Type -Namespace OpenHabitTracker.DeviceTests -Name Power -MemberDefinition '[DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);'
}

function Start-KeepAwake {
    if (-not $IsWindows) { return }

    # ES_CONTINUOUS | ES_SYSTEM_REQUIRED, in decimal: PowerShell reads 0x80000001 as a negative Int32.
    if ([OpenHabitTracker.DeviceTests.Power]::SetThreadExecutionState(2147483649) -eq 0) { throw 'Windows refused to keep the system awake' }
}

function Stop-KeepAwake {
    if (-not $IsWindows) { return }

    # ES_CONTINUOUS alone clears the request.
    [void][OpenHabitTracker.DeviceTests.Power]::SetThreadExecutionState(2147483648)
}
