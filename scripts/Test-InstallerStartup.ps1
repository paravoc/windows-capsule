# Run on a fresh Windows runner after verifying the installer checksum.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Setup,
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = $(if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'win-arm64' } else { 'win-x64' })
)

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_OS -ne 'Windows' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This test requires a disposable GitHub-hosted Windows runner.'
}

$setupFile = (Get-Item -LiteralPath $Setup).FullName
$folder = "$env:LOCALAPPDATA\Programs\WindowsCapsule"
$exe = "$folder\DynamicIsland.exe"
$programs = [Environment]::GetFolderPath('Programs')
$shortcutNames = @('Прилив', 'Островок')
$shortcutPaths = @($shortcutNames | ForEach-Object { Join-Path $programs "$_.lnk" })
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$valueName = 'DynamicIsland.Personal'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\paravoc.windows-capsule_is1'
$expectedCommand = '"' + $exe + '"'
$options = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART')

function Get-CapsuleStartupCommand {
    if (Test-Path -LiteralPath $runKey) {
        (Get-Item -LiteralPath $runKey).GetValue($valueName, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    }
}

function Assert-CapsuleStartup($Expected, [string]$Stage) {
    if ((Get-CapsuleStartupCommand) -ne $Expected) {
        throw "Unexpected startup registration after $Stage"
    }
    Write-Host "Startup registration verified after $Stage"
}

function Install-Capsule {
    $p = Start-Process -FilePath $setupFile -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode) { throw "Install failed ($($p.ExitCode))" }
    $installedShortcuts = @($shortcutPaths | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($installedShortcuts.Count -ne 1) { throw 'Expected one Start menu shortcut' }
    $shortcut = $installedShortcuts[0]
    foreach ($path in @($exe, $shortcut, "$folder\coreclr.dll", "$folder\PresentationFramework.dll", "$folder\Terms.txt")) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
    }
    # WScript.Shell loses Cyrillic file names on English Windows.
    $shell = New-Object -ComObject Shell.Application
    $entry = $shell.NameSpace($programs).ParseName([IO.Path]::GetFileName($shortcut))
    if ($entry.ExtendedProperty('System.Link.TargetParsingPath') -ne $exe) { throw 'Incorrect Start menu shortcut' }
    if (Get-Process -Name DynamicIsland -ErrorAction SilentlyContinue) { throw 'Silent install started the desktop app' }
}

function Uninstall-Capsule {
    $p = Start-Process -FilePath "$folder\unins000.exe" -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode -or (Test-Path -LiteralPath $exe) -or ((Test-Path -LiteralPath $shortcutPaths) -contains $true) -or (Test-Path -LiteralPath $uninstallKey)) {
        throw "Uninstall failed ($($p.ExitCode))"
    }
}

if ((Test-Path -LiteralPath $folder) -or ((Test-Path -LiteralPath $shortcutPaths) -contains $true) -or (Test-Path -LiteralPath $uninstallKey) -or
    ($null -ne (Get-CapsuleStartupCommand)) -or (Get-Process -Name DynamicIsland -ErrorAction SilentlyContinue)) {
    throw 'Expected a clean Windows profile without a previous installation or startup entry.'
}

Install-Capsule
Assert-CapsuleStartup $expectedCommand 'first install'
& "$PSScriptRoot/Test-Windows.ps1" -Runtime $Runtime -AppDirectory $folder
Install-Capsule
Assert-CapsuleStartup $expectedCommand 'reinstall with startup enabled'
Uninstall-Capsule
Assert-CapsuleStartup $null 'uninstall of the registered copy'

Install-Capsule
Assert-CapsuleStartup $expectedCommand 'fresh install after removal'
# Match the in-app switch in Core/StartupService.cs.
Remove-ItemProperty -LiteralPath $runKey -Name $valueName
Install-Capsule
Assert-CapsuleStartup $null 'reinstall with startup disabled'

# Simulate switching to a portable copy. No file exists at this test path.
$portable = '"' + $env:RUNNER_TEMP + '\' + [guid]::NewGuid().ToString('N') + '\DynamicIsland.exe"'
try {
    New-ItemProperty -LiteralPath $runKey -Name $valueName -PropertyType String -Value $portable | Out-Null
    Uninstall-Capsule
    Assert-CapsuleStartup $portable 'uninstall with another copy registered'
    Install-Capsule
    Assert-CapsuleStartup $expectedCommand 'switch from a portable copy'
    Uninstall-Capsule
    Assert-CapsuleStartup $null 'removal after migration'
} finally {
    if ((Get-CapsuleStartupCommand) -eq $portable) {
        Remove-ItemProperty -LiteralPath $runKey -Name $valueName
    }
}
