[CmdletBinding()]
param(
    [ValidateSet('Customer','Partner','Both')][string]$App = 'Both',
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force $output | Out-Null
$apps = if ($App -eq 'Both') { @('Customer','Partner') } else { @($App) }
$debugKey = Join-Path $env:USERPROFILE '.android\debug.keystore'
$signing = @()
if (Test-Path -LiteralPath $debugKey) {
    # This is the standard Android debug key. Release signing is a separate owner operation.
    $signing = @('-p:AndroidKeyStore=true',"-p:AndroidSigningKeyStore=$debugKey",
        '-p:AndroidSigningKeyAlias=androiddebugkey','-p:AndroidSigningKeyPass=android','-p:AndroidSigningStorePass=android')
}
Push-Location $root
try {
    foreach ($name in $apps) {
        $project = "src\QuettaRide.$name"
        $restore = @('restore',$project)
        if ($Offline) { $restore += @('--source',(Join-Path $env:USERPROFILE '.nuget\packages'),'-p:NuGetAudit=false') }
        & dotnet @restore
        if ($LASTEXITCODE) { throw "$name dependency restore failed." }
        & dotnet build $project -c Debug --no-restore -m:1 -v:minimal @signing
        if ($LASTEXITCODE) { throw "$name Android build failed." }
        $apk = Join-Path $project ("bin\Debug\net10.0-android\pk.quettaride."+$name.ToLowerInvariant()+"-Signed.apk")
        Copy-Item -LiteralPath $apk -Destination (Join-Path $output "QuettaRide-$name.apk")
    }
} finally { Pop-Location }
