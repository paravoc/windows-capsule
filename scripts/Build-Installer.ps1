param(
    [Parameter(Mandatory)][string]$Compiler,
    [switch]$Verify
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compilerPath = (Resolve-Path -LiteralPath $Compiler).Path
$signature = Get-AuthenticodeSignature -LiteralPath $compilerPath
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike 'CN=Pyrsys B.V.,*') {
    throw 'Expected the signed Inno Setup compiler from Pyrsys B.V.'
}
$build = Join-Path $root "artifacts/installer/$([Guid]::NewGuid().ToString('N'))"
Push-Location -LiteralPath $root
try {
    $version = ([xml](Get-Content -LiteralPath DynamicIsland.csproj -Raw)).Project.PropertyGroup.Version
    dotnet restore DynamicIsland.csproj --locked-mode -p:SelfContained=true
    if ($LASTEXITCODE) { throw 'Restore failed' }
    foreach ($rid in @('win-x64','win-arm64')) {
        $dest = Join-Path $build $rid
        dotnet publish DynamicIsland.csproj -c Release -r $rid --self-contained true --no-restore -p:PublishSingleFile=false -o $dest
        if ($LASTEXITCODE) { throw "Publish failed for $rid" }
        foreach ($file in @('DynamicIsland.exe','coreclr.dll','PresentationFramework.dll','hostfxr.dll','LICENSE','THIRD-PARTY-NOTICES.txt','PresentMon-LICENSE.txt','tdjson.dll','libz.dll','QRCoder.dll','licenses/TDLib.txt','licenses/TDLib-native-packaging.txt','licenses/OpenSSL.txt','licenses/zlib.txt','licenses/QRCoder.txt')) {
            if (-not (Test-Path -LiteralPath "$dest/$file" -PathType Leaf)) { throw "Missing $rid/$file" }
        }
        $config = Get-Content -LiteralPath "$dest/DynamicIsland.runtimeconfig.json" -Raw | ConvertFrom-Json
        if ('Microsoft.WindowsDesktop.App' -notin $config.runtimeOptions.includedFrameworks.name) { throw "Missing desktop runtime for $rid" }
        $pe = [IO.BinaryReader]::new([IO.File]::OpenRead("$dest/DynamicIsland.exe"))
        try {
            $pe.BaseStream.Position = 60
            $pe.BaseStream.Position = $pe.ReadUInt32()
            $machine = if ($rid -eq 'win-arm64') { 0xaa64 } else { 0x8664 }
            if ($pe.ReadUInt32() -ne 0x4550 -or $pe.ReadUInt16() -ne $machine) { throw "Wrong executable for $rid" }
        } finally { $pe.Dispose() }
    }
    & $compilerPath /Q "/DBuildRoot=$build" "/DAppVersion=$version" "$root/installer/Capsule.iss"
    if ($LASTEXITCODE) { throw 'Installer compilation failed' }
    $setup = (Get-Item -LiteralPath "$build/release/Windows-Capsule-Setup.exe").FullName
    if ($Verify) {
        $rid = if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq 'Arm64') {'win-arm64'} else {'win-x64'}
        $installed = Join-Path $build 'test installation'
        $options = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS',('/DIR="' + $installed + '"'))
        $proc = Start-Process -FilePath $setup -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
        if ($proc.ExitCode) { throw "Test install failed $($proc.ExitCode)" }
        foreach ($file in Get-ChildItem -LiteralPath "$build/$rid" -Recurse -File) {
            $relative = [IO.Path]::GetRelativePath("$build/$rid",$file.FullName)
            if ((Get-FileHash -LiteralPath "$installed/$relative").Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                throw "Installed file does not match $relative"
            }
        }
        & "$PSScriptRoot/Test-Windows.ps1" -Runtime $rid -AppDirectory $installed
        $remove = Start-Process -FilePath "$installed/unins000.exe" -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -WindowStyle Hidden -PassThru -Wait
        if ($remove.ExitCode -or (Test-Path -LiteralPath "$installed/DynamicIsland.exe")) { throw 'Test uninstall failed' }
    }
    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  Windows-Capsule-Setup.exe" | Set-Content -LiteralPath "$setup.sha256" -Encoding ascii
    Write-Host "SHA256 $hash"
    Write-Host "Installer $setup"
    if ($env:GITHUB_OUTPUT) {
        "folder=$build\release" | Add-Content -LiteralPath $env:GITHUB_OUTPUT
        "version=$version" | Add-Content -LiteralPath $env:GITHUB_OUTPUT
    }
} finally { Pop-Location }
