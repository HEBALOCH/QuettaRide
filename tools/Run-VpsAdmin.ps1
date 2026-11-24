#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$IdentityFile = (Join-Path $env:USERPROFILE '.ssh/sarpadi_github_actions')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$knownHosts = Join-Path $repo 'deploy/vps-known-hosts'
$identity = (Resolve-Path -LiteralPath $IdentityFile).Path
$target = 'deploy@187.77.114.126'
$options = @('-T','-o','BatchMode=yes','-o','StrictHostKeyChecking=yes','-o',"UserKnownHostsFile=`"$knownHosts`"",
    '-o','ConnectTimeout=8','-o','IdentitiesOnly=yes','-i',$identity)
# The database has no published host port. Resolve its current container address per launch.
$lookup = 'set -eu; id=$(docker ps -q --filter label=com.docker.compose.project=quettaride --filter label=com.docker.compose.service=db); test -n "$id"; docker inspect -f ''{{(index .NetworkSettings.Networks "quettaride_default").IPAddress}}'' "$id"'
$address = & ssh @options $target $lookup
if ($LASTEXITCODE -ne 0 -or "$address" -notmatch '^\d{1,3}(\.\d{1,3}){3}$') { throw 'Could not resolve the live QRDB container over SSH.' }
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = (Get-Command ssh).Source
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardInput = $true
$start.CreateNoWindow = $true
# Output is read through a private pipe only after SSH has bound the local port.
$bootstrap = 'set -eu; cd ~/quetta-ride; api=$(docker ps -q --filter label=com.docker.compose.project=quettaride --filter label=com.docker.compose.service=api); test -n "$api"; login=$(docker exec "$api" printenv StaffLogin__PasswordOnlyUsername || true); p=$(sed -n "s/^DB_APP_PASSWORD=//p" .env); test -n "$p"; printf "%s\n%s\n" "$p" "$login"; cat >/dev/null'
foreach ($arg in ($options + @('-o','ExitOnForwardFailure=yes','-o','ServerAliveInterval=30','-L',"127.0.0.1:55432:${address}:5432",$target,$bootstrap))) { $start.ArgumentList.Add($arg) }
$tunnel = [Diagnostics.Process]::Start($start)
$previous = $env:PGPASSWORD
$previousLogin = $env:StaffLogin__PasswordOnlyUsername
try {
    $password = $tunnel.StandardOutput.ReadLine()
    if ([string]::IsNullOrEmpty($password) -or $tunnel.HasExited) { throw 'The QRDB tunnel or database credential is unavailable.' }
    $env:PGPASSWORD = $password
    $env:StaffLogin__PasswordOnlyUsername = $tunnel.StandardOutput.ReadLine()
    Write-Host 'Local admin: https://localhost:7291/admin/login (live QRDB)'
    & dotnet run --project (Join-Path $repo 'src/QuettaRide.Api') --launch-profile LocalVpsAdmin
    if ($LASTEXITCODE) { throw 'The local admin application stopped with an error.' }
} finally {
    $env:PGPASSWORD = $previous
    $env:StaffLogin__PasswordOnlyUsername = $previousLogin
    $password = $null
    $tunnel.StandardInput.Close()
    if (!$tunnel.WaitForExit(2000)) { $tunnel.Kill() }
    $tunnel.Dispose()
}
