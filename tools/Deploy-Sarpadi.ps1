[CmdletBinding()]
param(
    [string]$VpsAddress = '187.77.114.126',
    [string]$IdentityFile = (Join-Path $env:USERPROFILE '.ssh/sarpadi_github_actions')
)
$ErrorActionPreference = 'Stop'
if ($VpsAddress -notmatch '^[a-zA-Z0-9][a-zA-Z0-9.-]*$') { throw 'Invalid VPS address.' }
$repo = Split-Path $PSScriptRoot -Parent
$revision = git -C $repo rev-parse --verify HEAD
if ($LASTEXITCODE -or $revision -notmatch '^[0-9a-f]{40}$') { throw 'Commit the deployment before publishing.' }
$remote = "deploy@$VpsAddress"
$sshOptions = @('-o','BatchMode=yes','-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=12','-o','IdentitiesOnly=yes','-i',$IdentityFile)
$release = "quetta-ride/releases/$revision"
$staging = "quetta-ride/incoming/$([guid]::NewGuid().ToString('N'))"
$archive = Join-Path ([IO.Path]::GetTempPath()) ("quetta-ride-" + [guid]::NewGuid() + ".tar.gz")
try {
    & ssh @sshOptions $remote "set -eu; docker compose version; umask 077; mkdir -p '$staging' '$release'"
    if ($LASTEXITCODE) { throw 'Could not establish the VPS deployment connection.' }
    & git -C $repo archive --format=tar.gz "--output=$archive" $revision -- Dockerfile .dockerignore global.json Directory.Build.props src/QuettaRide.Api src/QuettaRide.Core deploy
    if ($LASTEXITCODE) { throw 'Git archive failed.' }
    & scp @sshOptions $archive "${remote}:$staging/source.tar.gz"
    if ($LASTEXITCODE) { throw 'VPS upload failed.' }
    & ssh @sshOptions $remote "set -eu; cd '$staging'; tar -xzf source.tar.gz; docker build -t 'quetta-ride-api:$revision' .; cp deploy/* ~/'$release'/; bash ~/'$release'/release.sh"
    if ($LASTEXITCODE) { throw 'Backend deployment failed. Inspect the release and database before retrying.' }
    try { $ready = (Invoke-WebRequest https://ride.sarpadi.com/health/ready -TimeoutSec 10).StatusCode -eq 200 } catch { $ready = $false }
    if (!$ready) {
        & ssh @sshOptions $remote "sudo -n bash '$release/enable-https.sh'"
        if ($LASTEXITCODE) { throw 'Backend passed loopback checks. Public HTTPS setup needs the ride DNS record and Nginx administrator access.' }
    }
    $info = Invoke-RestMethod https://ride.sarpadi.com/api/info -TimeoutSec 15
    $login = Invoke-WebRequest https://ride.sarpadi.com/admin/login -TimeoutSec 15
    $health = Invoke-WebRequest https://ride.sarpadi.com/health/ready -TimeoutSec 15
    if ($info.development -ne $false -or $login.Content -notmatch 'password' -or $health.StatusCode -ne 200) { throw 'Public release verification failed.' }
    Write-Output "Verified production API and admin login at https://ride.sarpadi.com for $revision"
} finally {
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
}
