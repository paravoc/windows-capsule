# Run from a desktop session. Verification windows are off-screen, with transient settings.
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string] $Runtime = $(if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') { 'win-arm64' } else { 'win-x64' }),
    [string] $AppDirectory
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'WPF checks need Windows.' }
$root = Split-Path -Parent $PSScriptRoot
$reports = Join-Path $root "artifacts/checks/$Runtime/$([guid]::NewGuid().ToString('N'))"
Push-Location -LiteralPath $root
try {
    if (-not $AppDirectory -and -not (Test-Path -LiteralPath 'DynamicIsland.csproj') -and (Test-Path -LiteralPath 'DynamicIsland.exe')) {
        $AppDirectory = $root
    }
    if (-not $AppDirectory) {
        $AppDirectory = Join-Path $root "artifacts/windows/$Runtime"
        dotnet restore DynamicIsland.csproj --locked-mode
        if ($LASTEXITCODE) { throw 'Failed to restore locked packages.' }
        dotnet publish DynamicIsland.csproj -c Release -r $Runtime --self-contained false --no-restore -o $AppDirectory
        if ($LASTEXITCODE) { throw 'Publish failed.' }
    }

    $exe = (Get-Item -LiteralPath (Join-Path $AppDirectory 'DynamicIsland.exe')).FullName
    # A Windows checkout may convert LF to CRLF while the downloaded package
    # retains the publisher's line endings. Compare the full, strict UTF-8
    # contents ordinally, including BOM, spaces and final newline count.
    $utf8 = [System.Text.UTF8Encoding]::new($false, $true)
    function Read-CapsuleNotice([string]$Path) {
        $bytes = [System.IO.File]::ReadAllBytes((Get-Item -LiteralPath $Path -ErrorAction Stop).FullName)
        return $utf8.GetString($bytes).Replace("`r`n", "`n")
    }
    $notices = @('LICENSE', 'THIRD-PARTY-NOTICES.txt', 'PresentMon-LICENSE.txt')
    $notices += @(Get-ChildItem -LiteralPath 'licenses' -File -Filter '*.txt' | ForEach-Object { "licenses/$($_.Name)" })
    foreach ($name in $notices) {
        $distributed = Read-CapsuleNotice (Join-Path $AppDirectory $name)
        $expectedNotice = Read-CapsuleNotice $name
        if (-not [string]::Equals($distributed, $expectedNotice, [StringComparison]::Ordinal)) {
            throw "Unexpected notice: $name"
        }
    }
    $stream = [System.IO.BinaryReader]::new([System.IO.File]::OpenRead($exe))
    try {
        $stream.BaseStream.Position = 0x3c
        $stream.BaseStream.Position = $stream.ReadUInt32()
        $expected = if ($Runtime -eq 'win-arm64') { 0xaa64 } else { 0x8664 }
        if ($stream.ReadUInt32() -ne 0x4550 -or $stream.ReadUInt16() -ne $expected) {
            throw "Wrong executable architecture for $Runtime."
        }
    } finally { $stream.Dispose() }

    $total = 0
    foreach ($mode in @('--verify', '--verify-drag', '--verify-notes')) {
        $dir = Join-Path $reports $mode.Substring(2)
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $test = Start-Process -FilePath $exe -ArgumentList @($mode, ('"'+$dir+'"')) -WindowStyle Hidden -PassThru -Wait
        $log = Join-Path $dir "$mode.txt"
        if (-not (Test-Path -LiteralPath $log)) { throw "$mode exited without a report ($($test.ExitCode))" }
        $lines = Get-Content -LiteralPath $log -Encoding UTF8
        $passed = @($lines | Where-Object { $_ -like 'OK *' }).Count
        if ($test.ExitCode -ne 0 -or $passed -eq 0) {
            $lines | Select-Object -Last 10 | Write-Host
            throw "$mode failed, see $log"
        }
        Write-Host "$mode passed ($passed checks)"
        $total += $passed
    }
    Write-Host "Passed $total checks on $Runtime. Local reports: $reports"
} finally { Pop-Location }
