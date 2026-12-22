using namespace System.IO
using namespace System.Security.Cryptography

#Requires -Version 7.2
[CmdletBinding(DefaultParameterSetName = 'Sign')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Initialize')][switch]$Initialize,
    [Parameter(Mandatory, ParameterSetName = 'Sign')][ValidateNotNullOrEmpty()][string]$Setup
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'The signing key requires Windows CNG.' }
$root = Split-Path -Parent $PSScriptRoot
$utf8 = [System.Text.UTF8Encoding]::new($false, $true)
$keyName = 'paravoc.windows-capsule.update.v1'
$provider = [CngProvider]::MicrosoftSoftwareKeyStorageProvider
$userKey = [CngKeyOpenOptions]::UserKey

# Only the explicit initialization step can create a key. Never replace a lost key
# during a release, since existing clients still trust its public counterpart.
if ([CngKey]::Exists($keyName, $provider, $userKey)) {
    $key = [CngKey]::Open($keyName, $provider, $userKey)
} elseif ($Initialize) {
    $options = [CngKeyCreationParameters]::new()
    $options.Provider = $provider
    $options.KeyCreationOptions = [CngKeyCreationOptions]::None
    $options.ExportPolicy = [CngExportPolicies]::None
    $options.KeyUsage = [CngKeyUsages]::Signing
    $key = [CngKey]::Create([CngAlgorithm]::ECDsaP256, $keyName, $options)
} else {
    throw 'Signing key not found. Use the Windows account and machine that initialized this release key.'
}

$signer = $null
$stream = $null
try {
    if ($key.IsMachineKey -or $key.IsEphemeral -or
        $key.Algorithm -ne [CngAlgorithm]::ECDsaP256 -or
        $key.ExportPolicy -ne [CngExportPolicies]::None -or
        $key.KeyUsage -ne [CngKeyUsages]::Signing) {
        throw 'Expected a non-exportable, per-user ECDSA P-256 signing key.'
    }
    $signer = [ECDsaCng]::new($key)
    $public = [Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
    if ($Initialize) {
        Write-Output $public
        return
    }

    $source = [File]::ReadAllText("$root/Core/UpdateManifest.cs", $utf8)
    $constants = [regex]::Matches($source, '\bconst\s+string\s+PublicKey\s*=\s*"([^"]+)"\s*;')
    if ($constants.Count -ne 1 -or $constants[0].Groups[1].Value -cne $public) {
        throw 'The release key does not match the public key in Core/UpdateManifest.cs.'
    }

    $version = ([xml][File]::ReadAllText("$root/DynamicIsland.csproj", $utf8)).Project.PropertyGroup.Version
    if ($version -isnot [string] -or $version -notmatch '^(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}$') {
        throw 'Expected a single project version with three numeric components.'
    }
    $file = Get-Item -LiteralPath $Setup
    if ($file -isnot [FileInfo] -or $file.Extension -ne '.exe') { throw 'Expected an installer EXE.' }
    $stream = [File]::Open($file.FullName, [FileMode]::Open, [FileAccess]::Read, [FileShare]::Read)
    $info = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($file.FullName)
    if ($info.FileVersion.Trim() -cne "$version.0" -or $info.ProductVersion.Trim() -cne $version) {
        throw 'The installer version does not match the project version.'
    }
    $size = $stream.Length
    $sha256 = [Convert]::ToHexString([SHA256]::HashData($stream)).ToLowerInvariant()
    $expected = [File]::ReadAllText("$root/installer/release.sha256", $utf8).TrimEnd()
    if ($expected -notmatch "^$sha256  [^\\/\r\n]+\.exe$") {
        throw 'The installer does not match the reviewed installer/release.sha256.'
    }

    $terms = [File]::ReadAllText("$root/installer/Terms.txt", $utf8).ReplaceLineEndings("`n").TrimEnd()
    if (-not $terms) { throw 'The installer terms are empty.' }
    $termsSha256 = [Convert]::ToHexString([SHA256]::HashData($utf8.GetBytes($terms))).ToLowerInvariant()
    $sizeText = $size.ToString([Globalization.CultureInfo]::InvariantCulture)
    $data = $utf8.GetBytes("paravoc/windows-capsule/v1`n$version`n$sizeText`n$sha256`n$termsSha256`n")
    $format = [DSASignatureFormat]::IeeeP1363FixedFieldConcatenation
    $signature = $signer.SignData($data, [HashAlgorithmName]::SHA256, $format)
    if ($signature.Length -ne 64 -or -not $signer.VerifyData($data, $signature, [HashAlgorithmName]::SHA256, $format)) {
        throw 'Update signature verification failed.'
    }

    $manifest = [ordered]@{
        version = $version
        size = $size
        sha256 = $sha256
        termsSha256 = $termsSha256
        signature = [Convert]::ToBase64String($signature)
    }
    [File]::WriteAllText("$root/installer/update.json", ($manifest | ConvertTo-Json) + "`n", $utf8)
} finally {
    if ($null -ne $stream) { $stream.Dispose() }
    if ($null -ne $signer) { $signer.Dispose() }
    $key.Dispose()
}
