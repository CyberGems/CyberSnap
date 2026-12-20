param(
    [ValidateSet('enabled', 'disabled')][string]$Scenario,
    [ValidateSet('Install', 'Logon')][string]$Phase = 'Install'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$testRoot = $PSScriptRoot
$output = Join-Path $testRoot $Scenario
New-Item -ItemType Directory -Path $output -Force | Out-Null
Start-Transcript -Path "$output\worker.log" -Append | Out-Null
$failures = [Collections.Generic.List[string]]::new()
$checks = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[object]]::new()
$installedExe = $null
$settingsDirectory = $null
$awaitLogon = $false
if ($Phase -eq 'Logon') {
    $state = Get-Content "$output\installed-state.json" -Raw | ConvertFrom-Json
    foreach ($check in $state.Checks) { $checks.Add($check) }
    foreach ($failure in $state.Failures) { $failures.Add($failure) }
    foreach ($process in $state.Processes) { $processes.Add($process) }
}
function Assert-Test([bool]$Condition, [string]$Message) {
    if ($Condition) { $checks.Add($Message); Write-Output "PASS: $Message" }
    else { $failures.Add($Message); Write-Output "FAIL: $Message" }
}
function Get-StartupCommand {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
    try { if ($key) { $key.GetValue('CyberSnap') } } finally { if ($key) { $key.Dispose() } }
}
function Invoke-InstallerProcess([string]$Path, [string]$Arguments, [bool]$ExpectSuccess = $true) {
    $manifest = [InstallerTestSession]::Manifest($Path)
    $manifest | Set-Content "$output\$([IO.Path]::GetFileName($Path)).manifest.xml"
    Assert-Test ($manifest -match 'requestedExecutionLevel\s+level="asInvoker"') "Executable manifest requests asInvoker: $([IO.Path]::GetFileName($Path))"
    $process = Start-Process -FilePath $Path -ArgumentList $Arguments -WindowStyle Hidden -PassThru
    $elevated = [InstallerTestSession]::IsElevated($process)
    $processes.Add([ordered]@{ Path = $Path; PID = $process.Id; Elevated = $elevated })
    Assert-Test (-not $elevated) "Process uses a non-elevated token: $([IO.Path]::GetFileName($Path))"
    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    $consentSeen = $false
    while (-not $process.WaitForExit(200)) {
        if (Get-Process consent -ErrorAction SilentlyContinue) { $consentSeen = $true }
        if ([DateTime]::UtcNow -ge $deadline) { $process.Kill(); throw "Process timed out: $Path" }
    }
    Assert-Test (-not $consentSeen) "No consent.exe process appeared: $([IO.Path]::GetFileName($Path))"
    Assert-Test (($process.ExitCode -eq 0) -eq $ExpectSuccess) "Process exit matches expected success ($ExpectSuccess): $([IO.Path]::GetFileName($Path)) ($($process.ExitCode))"
}
function Stop-TestApp {
    if ($installedExe) {
        Get-Process CyberSnap -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $installedExe } | Stop-Process -Force
        Start-Sleep -Seconds 2
    }
}
function Save-StartupDiagnostics([Diagnostics.Process]$App) {
    Get-CimInstance Win32_Process -Filter "Name='CyberSnap.exe'" |
        Select-Object ProcessId, ParentProcessId, ExecutablePath, CommandLine |
        ConvertTo-Json | Set-Content "$output\app-processes.json"
    Get-ChildItem Env: | Where-Object { $_.Name -match '^(USERPROFILE|APPDATA|LOCALAPPDATA|TEMP|TMP|DOTNET.*)$' } |
        ConvertTo-Json | Set-Content "$output\profile-environment.json"
    $App.Modules | Select-Object ModuleName, FileName | ConvertTo-Json | Set-Content "$output\app-modules.json"
    $diagnostics = Start-Process "$testRoot\diagnostics\dotnet-stack.exe" -ArgumentList "report -p $($App.Id)" -PassThru -NoNewWindow `
        -RedirectStandardOutput "$output\managed-stacks.txt" -RedirectStandardError "$output\managed-stacks-errors.txt"
    if (-not $diagnostics.WaitForExit(30000)) { $diagnostics.Kill() }
}
try {
    Add-Type -Path "$testRoot\WindowsSession.cs"
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    Assert-Test (-not ([Security.Principal.WindowsPrincipal]$identity).IsInRole('Administrators')) 'Test account is not an administrator'
    Assert-Test (-not [InstallerTestSession]::IsElevated([Diagnostics.Process]::GetCurrentProcess())) 'Test worker is not elevated'
    $local = [Environment]::GetFolderPath('LocalApplicationData')
    $roaming = [Environment]::GetFolderPath('ApplicationData')
    Assert-Test ($local -like "C:\Users\CyberSnapTest*\AppData\Local") 'LocalAppData belongs to the disposable account'
    $installDir = Join-Path $local 'Programs\CyberSnap'
    $installedExe = Join-Path $installDir 'CyberSnap.exe'
    $settingsDirectory = Join-Path $roaming 'CyberSnap'
    if ($Phase -eq 'Install') {
    Assert-Test (-not (Test-Path -LiteralPath $settingsDirectory)) 'App profile is initially empty'
    # Only bypass onboarding and update notifications. Deliberately leave StartWithWindows unset.
    New-Item -ItemType Directory -Path $settingsDirectory | Out-Null
    $language = if ($Scenario -eq 'enabled') { 'en' } else { 'es' }
    @{ HasCompletedSetup = $true; HasSeenTrayPinTip = $true; AutoCheckForUpdates = $false; MuteSounds = $true; InterfaceLanguage = $language } |
        ConvertTo-Json | Set-Content "$settingsDirectory\settings.json" -Encoding UTF8
    # Enabled selects the startup task explicitly. Disabled passes no /TASKS so the
    # fresh-install defaults are exercised: startup must be unchecked by default.
    $taskArgument = if ($Scenario -eq 'enabled') { ' /TASKS="startup,desktopicon,editordesktopicon"' } else { '' }
    $installerLanguage = if ($Scenario -eq 'enabled') { 'english' } else { 'spanish' }
    Invoke-InstallerProcess "$testRoot\Setup.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LANG=$installerLanguage$taskArgument /LOG=`"$output\install.log`""
    Assert-Test (Test-Path -LiteralPath $installedExe) 'Executable is installed at the default per-user location'
    Assert-Test (Test-Path -LiteralPath "$installDir\ffmpeg.exe") 'FFmpeg is installed beside the application'
    $installLog = Get-Content "$output\install.log" -Raw
    Assert-Test ($installLog -match 'Administrative install mode: No') 'Inno confirms non-administrative installation'
    $startupCommand = Get-StartupCommand
    if ($Scenario -eq 'enabled') {
        Assert-Test ($startupCommand -eq "`"$installedExe`"") 'Startup command points to the installed executable with correct quoting'
    } else {
        Assert-Test ([string]::IsNullOrEmpty($startupCommand)) 'Fresh install defaults the startup task off and leaves no Run entry'
    }
    $association = Get-ItemProperty 'HKCU:\Software\Classes\CyberSnap.Project\shell\open\command'
    Assert-Test ($association.'(default)' -eq "`"$installedExe`" `"%1`"") 'Project file association is per-user and correctly quoted'
    $programs = [Environment]::GetFolderPath('Programs')
    $desktop = [Environment]::GetFolderPath('DesktopDirectory')
    foreach ($directory in @($programs, $desktop)) {
        foreach ($name in @('CyberSnap', 'CyberSnap Editor')) {
            Assert-Test (Test-Path -LiteralPath "$directory\$name.lnk") "Shortcut exists: $directory\$name.lnk"
        }
    }
    # Inno currently starts the app even in silent mode. End it before exercising Run.
    Stop-TestApp
    if ($failures.Count) { throw 'Installation checks failed before the logon test.' }
    [ordered]@{ Checks = @($checks); Failures = @($failures); Processes = @($processes); SessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId } |
        ConvertTo-Json -Depth 6 | Set-Content "$output\installed-state.json" -Encoding UTF8
    $awaitLogon = $true
    return
    }

    $sessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId
    Assert-Test ($sessionId -ne $state.SessionId) 'Verification runs in a new Windows logon session'
    $startupCommand = Get-StartupCommand
    $app = $null
    if ($Scenario -eq 'enabled') {
        $deadline = [DateTime]::UtcNow.AddSeconds(90)
        do {
            Start-Sleep -Milliseconds 500
            $app = Get-Process CyberSnap -ErrorAction SilentlyContinue |
                Where-Object { $_.SessionId -eq $sessionId -and $_.Path -eq $installedExe } | Select-Object -First 1
        } while (-not $app -and [DateTime]::UtcNow -lt $deadline)
        if (-not $app) { throw 'Windows did not start CyberSnap automatically after logon.' }
        Assert-Test ($app.Id -ne $PID) 'Windows starts CyberSnap automatically, without a test launch command'
        Get-CimInstance Win32_Process -Filter "ProcessId=$($app.Id)" |
            Select-Object ProcessId, ParentProcessId, SessionId, CommandLine | ConvertTo-Json | Set-Content "$output\autorun-process.json"
    } else {
        Start-Sleep -Seconds 30
        $automaticApps = @(Get-Process CyberSnap -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $sessionId })
        Assert-Test ($automaticApps.Count -eq 0) 'Windows does not start CyberSnap when the startup task is unselected'
        $app = Start-Process -FilePath $installedExe -PassThru
    }
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    $windows = @()
    do {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
        if ($app.HasExited) { throw "Installed application exited early ($($app.ExitCode))." }
        $windows = @([InstallerTestSession]::VisibleWindows($app.Id))
    } while ($windows -notcontains 'CyberSnap Quick Panel' -and [DateTime]::UtcNow -lt $deadline)
    $windows | ConvertTo-Json | Set-Content "$output\windows.json"
    if ($windows -notcontains 'CyberSnap Quick Panel') { Save-StartupDiagnostics $app }
    Assert-Test ($windows -contains 'CyberSnap Quick Panel') 'Installed app shows its Quick Panel after launching the startup command'
    Assert-Test (-not [InstallerTestSession]::IsElevated($app)) 'Installed app runs without elevation'
    Start-Sleep -Seconds 5
    Assert-Test (-not $app.HasExited) 'Installed app remains running after startup'
    $startupAfterLaunch = Get-StartupCommand
    Assert-Test (($Scenario -eq 'enabled' -and $startupAfterLaunch -eq "`"$installedExe`"") -or
        ($Scenario -eq 'disabled' -and [string]::IsNullOrEmpty($startupAfterLaunch))) 'App preserves the installer startup selection'
    $uninstallEntries = @(Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' |
        Get-ItemProperty | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -match '^CyberSnap(?:\s|$)' })
    $uninstallEntries | Select-Object PSChildName, UninstallString, DisplayIcon | ConvertTo-Json | Set-Content "$output\uninstall-entries.json"
    Assert-Test ($uninstallEntries.Count -eq 1) 'Windows lists CyberSnap exactly once in installed applications'
    Assert-Test ($uninstallEntries.Count -eq 1 -and $uninstallEntries[0].PSObject.Properties['DisplayIcon'] -and
        $uninstallEntries[0].DisplayIcon -eq "$installedExe,0") 'Installed apps uses the icon from the installed CyberSnap executable'
    $uninstaller = Join-Path $installDir 'unins000.exe'
    $blockedLog = Join-Path $output 'uninstall-running.log'
    Invoke-InstallerProcess $uninstaller "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$blockedLog`"" -ExpectSuccess $false
    Assert-Test ((Get-Content -LiteralPath $blockedLog -Raw) -match 'CyberSnap is running. Close it before uninstalling.') 'Silent uninstall stops because CyberSnap is running'
    $app.Refresh()
    Assert-Test (-not $app.HasExited -and (Test-Path -LiteralPath $installedExe) -and $uninstallEntries.Count -eq 1 -and
        (Test-Path -LiteralPath $uninstallEntries[0].PSPath) -and
        (Test-Path -LiteralPath 'HKCU:\Software\Classes\CyberSnap.Project') -and
        (Get-StartupCommand) -eq $startupAfterLaunch) 'A blocked uninstall leaves the running app and its Windows registration intact'
    Stop-TestApp
    $settingsFile = "$settingsDirectory\settings.json"
    $settings = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
    Assert-Test ($settings.StartWithWindows -eq ($Scenario -eq 'enabled')) 'Installer startup choice is saved in application settings'
    $pendingKey = Get-ItemProperty 'HKCU:\Software\CyberGems\CyberSnap\Installer' -ErrorAction SilentlyContinue
    Assert-Test (-not ($pendingKey -and $pendingKey.PSObject.Properties['StartWithWindows'])) 'Installer preference is consumed after it is saved'
    # The OS Run value is the source of truth. A stale saved boolean must be
    # reconciled from the registry on startup instead of rewriting the registration.
    $settings.StartWithWindows = $Scenario -ne 'enabled'
    $settings | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $settingsFile -Encoding UTF8
    $app = Start-Process -FilePath $installedExe -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
        if ($app.HasExited) { throw 'Application exited while checking startup reconciliation.' }
        $windows = @([InstallerTestSession]::VisibleWindows($app.Id))
    } while ($windows -notcontains 'CyberSnap Quick Panel' -and [DateTime]::UtcNow -lt $deadline)
    Assert-Test ($windows -contains 'CyberSnap Quick Panel') 'App restarts for startup reconciliation'
    $reconciledCommand = Get-StartupCommand
    Assert-Test ($reconciledCommand -eq $startupAfterLaunch) 'App leaves the OS startup registration untouched when the saved boolean is stale'
    Stop-TestApp
    $reconciledSettings = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
    Assert-Test ($reconciledSettings.StartWithWindows -eq ($Scenario -eq 'enabled')) 'App reconciles the saved startup boolean from the OS registration'

    # An update over an existing installation preserves the user's current
    # registration even with the startup task unselected by default.
    Invoke-InstallerProcess "$testRoot\Setup.exe" "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LANG=$installerLanguage /LOG=`"$output\update.log`""
    Start-Sleep -Seconds 3
    Stop-TestApp
    $updatedCommand = Get-StartupCommand
    Assert-Test ($updatedCommand -eq $startupAfterLaunch) 'Update preserves the existing startup registration'
    $pendingAfterUpdate = Get-ItemProperty 'HKCU:\Software\CyberGems\CyberSnap\Installer' -ErrorAction SilentlyContinue
    Assert-Test (-not ($pendingAfterUpdate -and $pendingAfterUpdate.PSObject.Properties['StartWithWindows'])) 'Update does not write a new installer startup preference'
    $updatedSettings = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
    Assert-Test ($updatedSettings.StartWithWindows -eq ($Scenario -eq 'enabled')) 'Update preserves the saved startup choice'
}
catch { $failures.Add($_.ToString()); Write-Output $_.ToString() }
finally {
    if (-not $awaitLogon) {
    try {
        Stop-TestApp
        if ($installedExe) {
            $uninstaller = Join-Path (Split-Path -Parent $installedExe) 'unins000.exe'
            if (Test-Path -LiteralPath $uninstaller) {
                Invoke-InstallerProcess $uninstaller "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$output\uninstall.log`""
                Start-Sleep -Seconds 3
                Assert-Test (-not (Test-Path -LiteralPath $installedExe)) 'Uninstaller removes the installed executable'
                Assert-Test (-not (Test-Path -LiteralPath (Split-Path -Parent $installedExe))) 'Uninstaller removes the installation directory'
                Assert-Test (Test-Path -LiteralPath (Join-Path $settingsDirectory 'settings.json')) 'Uninstaller preserves the user settings file'
                Assert-Test ([string]::IsNullOrEmpty((Get-StartupCommand))) 'Uninstaller removes the startup entry'
                Assert-Test (-not (Test-Path 'HKCU:\Software\Classes\CyberSnap.Project')) 'Uninstaller removes the project association'
                $remaining = @(Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' |
                    Get-ItemProperty | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -match '^CyberSnap(?:\s|$)' })
                Assert-Test ($remaining.Count -eq 0) 'Uninstaller leaves no CyberSnap installed-app entry'
                foreach ($directory in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('DesktopDirectory'))) {
                    foreach ($name in @('CyberSnap', 'CyberSnap Editor')) {
                        Assert-Test (-not (Test-Path -LiteralPath "$directory\$name.lnk")) "Uninstaller removes shortcut: $directory\$name.lnk"
                    }
                }
            } else { $failures.Add('Inno uninstaller was not installed.') }
        }
    }
    catch { $failures.Add("Uninstall verification: $_") }
    if ($settingsDirectory -and (Test-Path -LiteralPath "$settingsDirectory\logs")) {
        Copy-Item -LiteralPath "$settingsDirectory\logs" -Destination "$output\app-logs" -Recurse
    }
    [ordered]@{ Scenario = $Scenario; Phase = $Phase; SessionId = [Diagnostics.Process]::GetCurrentProcess().SessionId; Passed = ($failures.Count -eq 0); Checks = @($checks); Failures = @($failures); Processes = @($processes) } |
        ConvertTo-Json -Depth 6 | Set-Content "$output\result.json" -Encoding UTF8
    }
    Stop-Transcript | Out-Null
}
if ($failures.Count) { exit 1 }
