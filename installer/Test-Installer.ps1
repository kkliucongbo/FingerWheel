param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$Portable,
    [Parameter(Mandatory)][string]$Version
)

$ErrorActionPreference = 'Stop'
$app = Join-Path $env:ProgramFiles 'FingerWheel'
$exe = Join-Path $app '指尖轮盘.exe'
$sidecar = Join-Path $app 'settings.json'
$profile = Join-Path $env:LOCALAPPDATA 'FingerWheel'
$settings = Join-Path $profile 'Installed\settings.json'
$commonPrograms = [Environment]::GetFolderPath('CommonPrograms')
$startFolder = Join-Path $commonPrograms '指尖轮盘'
$shortcut = Join-Path $startFolder '指尖轮盘.lnk'
$uninstallShortcut = Join-Path $startFolder '卸载指尖轮盘.lnk'
$legacyShortcut = Join-Path $commonPrograms '指尖轮盘.lnk'
$uninstallKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\kkliucongbo.FingerWheel_is1'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$startupCommand = '"' + $exe + '"'

if ($env:GITHUB_ACTIONS -ne 'true' -or (Test-Path $app) -or (Test-Path $profile) -or
    (Test-Path $startFolder) -or (Test-Path $legacyShortcut) -or (Test-Path $uninstallKey) -or
    (Get-ItemProperty -LiteralPath $runKey -Name FingerWheel -ErrorAction SilentlyContinue)) {
    throw 'Installer verification requires a clean, disposable Windows runner.'
}

$Installer = (Resolve-Path -LiteralPath $Installer).Path
$expectedHash = (Get-FileHash -LiteralPath $Portable).Hash

function Invoke-Package([string]$File, [string]$Stage) {
    $log = Join-Path $env:RUNNER_TEMP "FingerWheel-$Stage.log"
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + $log + '"'))
    $process = Start-Process -FilePath $File -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath $log -Tail 40
        throw "$Stage exited with code $($process.ExitCode)."
    }
}

function Assert-Shortcut([string]$Path, [string]$ExpectedTarget) {
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "The Start menu shortcut '$Path' is missing."
    }
    $shell = New-Object -ComObject Shell.Application
    $link = $shell.NameSpace((Split-Path $Path)).ParseName((Split-Path $Path -Leaf))
    $target = $link.ExtendedProperty('System.Link.TargetParsingPath')
    if (-not $target -or (Get-Item -LiteralPath $target -ErrorAction SilentlyContinue).FullName -ne $ExpectedTarget) {
        throw "The Start menu shortcut '$Path' targets '$target', expected '$ExpectedTarget'."
    }
}

function Assert-Installed {
    if ((Get-FileHash -LiteralPath $exe).Hash -ne $expectedHash) {
        throw 'The installed EXE does not match the portable build.'
    }
    $record = Get-ItemProperty -LiteralPath $uninstallKey
    if ($record.DisplayVersion -ne $Version) {
        throw 'The expected uninstall entry is missing.'
    }
    Assert-Shortcut $shortcut $exe
    Assert-Shortcut $uninstallShortcut $record.UninstallString.Trim('"')
}

function Assert-SettingsPreserved {
    if ((Get-FileHash -LiteralPath $sidecar).Hash -ne $sidecarHash -or
        (Get-FileHash -LiteralPath $settings).Hash -ne $profileHash) {
        throw 'An existing settings file changed.'
    }
}

function Invoke-Uninstall {
    $record = Get-ItemProperty -LiteralPath $uninstallKey
    Invoke-Package $record.UninstallString.Trim('"') 'uninstall'
    if ((Test-Path $exe) -or (Test-Path $startFolder) -or (Test-Path $uninstallKey)) {
        throw 'Uninstall left the executable or its Windows integration behind.'
    }
}

Invoke-Package $Installer 'fresh-install'
Assert-Installed
if ((Test-Path $sidecar) -or (Test-Path $settings)) {
    throw 'The installer should let the application create settings at first run.'
}
Invoke-Uninstall
Write-Host 'Fresh installation and uninstall passed.'

# Simulate the v1.9.12 start menu layout with a shortcut outside the program group.
Invoke-Package $Installer 'prepare-start-menu-upgrade'
Copy-Item -LiteralPath $shortcut -Destination $legacyShortcut
Set-ItemProperty -LiteralPath $uninstallKey -Name DisplayVersion -Value '1.9.12'
Invoke-Package $Installer 'upgrade-start-menu'
Assert-Installed
if (Test-Path -LiteralPath $legacyShortcut) {
    throw 'Upgrade left the old standalone Start menu shortcut.'
}
Invoke-Uninstall
Write-Host 'The v1.9.12 shortcut was moved into the program group on upgrade.'

# Simulate an older copy placed manually in Program Files, with no uninstall entry.
New-Item -ItemType Directory -Force -Path $app,(Split-Path $settings) | Out-Null
Copy-Item -LiteralPath $Portable -Destination $exe
Add-Content -LiteralPath $exe -AsByteStream -Value ([byte[]](1, 2, 3))
Set-Content -LiteralPath $sidecar -Value '{"old":"sidecar"}'
Set-Content -LiteralPath $settings -Value '{"old":"user profile"}'
$sidecarHash = (Get-FileHash -LiteralPath $sidecar).Hash
$profileHash = (Get-FileHash -LiteralPath $settings).Hash
if (-not (Test-Path $runKey)) { New-Item -Path $runKey | Out-Null }
New-ItemProperty -LiteralPath $runKey -Name FingerWheel -Value $startupCommand | Out-Null

Invoke-Package $Installer 'upgrade-manual-copy'
Assert-Installed
Assert-SettingsPreserved
if ((Get-ItemPropertyValue -LiteralPath $runKey -Name FingerWheel) -ne $startupCommand) {
    throw 'Upgrade altered the existing startup entry.'
}

Invoke-Uninstall
Assert-SettingsPreserved
if (Get-ItemProperty -LiteralPath $runKey -Name FingerWheel -ErrorAction SilentlyContinue) {
    throw 'Uninstall left a startup entry pointing at the removed executable.'
}
Write-Host 'Manual-copy upgrade passed. Upgrade and uninstall preserved both settings files.'
