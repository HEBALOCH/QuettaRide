[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$id = 'qr-test-' + [guid]::NewGuid().ToString('N')
$password = [guid]::NewGuid().ToString('N')
$dockerCli = (Get-Command docker.exe -CommandType Application -ErrorAction Stop).Source
function Invoke-Docker {
    & $dockerCli @args
    if ($LASTEXITCODE) { throw "Docker command failed ($($args[0]))." }
}
$previous = @{}
foreach($key in 'QR_TEST_POSTGRES','ConnectionStrings__QRDB','Development__Simulation','Development__UsePostgres','ASPNETCORE_ENVIRONMENT','DataDirectory'){
    $previous[$key]=[Environment]::GetEnvironmentVariable($key)
}
Push-Location $root
try {
    Invoke-Docker info --format '{{.ServerVersion}}' | Out-Null
    $cid = Invoke-Docker run --detach --name $id --publish '127.0.0.1::5432' --env "POSTGRES_PASSWORD=$password" --env POSTGRES_DB=QRDB postgis/postgis:17-3.5
    if($cid -notmatch '^[0-9a-f]{64}$'){throw 'Unexpected test container identity.'}
    $ready=$false
    for($i=0;$i -lt 60;$i++){
        & $dockerCli exec $cid pg_isready -q -h 127.0.0.1 -U postgres -d QRDB
        if($LASTEXITCODE -eq 0){$ready=$true;break}
        Start-Sleep -Seconds 1
    }
    if(!$ready){throw 'PostgreSQL did not become ready within 60 seconds.'}
    $binding = Invoke-Docker port $cid 5432/tcp
    if($binding -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'Test port is unavailable.'}
    $env:QR_TEST_POSTGRES="Host=127.0.0.1;Port=$($Matches[1]);Database=QRDB;Username=postgres;Password=$password"
    $env:ConnectionStrings__QRDB=$env:QR_TEST_POSTGRES
    $env:Development__Simulation='true'
    $env:Development__UsePostgres='true'
    $env:ASPNETCORE_ENVIRONMENT='Development'
    $env:DataDirectory=Join-Path $root ".local\$id"
    & dotnet build tests/QuettaRide.TestHost -m:1
    if($LASTEXITCODE){throw 'Test build failed.'}
    & dotnet src/QuettaRide.Api/bin/Debug/net10.0/QuettaRide.Api.dll --prepare
    if($LASTEXITCODE){throw 'QRDB migration failed.'}
    & python tests/journey.py --in-process
    if($LASTEXITCODE){throw 'PostGIS journey failed.'}
    Invoke-Docker exec $cid pg_dump -U postgres -d QRDB -Fc -f /tmp/qr.dump
    Invoke-Docker exec $cid createdb -U postgres --template=template0 QRDB_REHEARSAL
    Invoke-Docker exec $cid pg_restore -U postgres -d QRDB_REHEARSAL --exit-on-error --single-transaction /tmp/qr.dump
    $sql=@'
SELECT (SELECT count(*) FROM "Trip"),
       (SELECT count(*) FROM "Cash"),
       (SELECT count(*) FROM "CashCorrection"),
       (SELECT sum("Commission") FROM "Cash"),
       (SELECT count(*) FROM "Position" WHERE ST_DWithin("Geo",ST_SetSRID(ST_MakePoint(67.002,30.194),4326)::geography,4500)),
       (SELECT count(*) FROM "__EFMigrationsHistory"),
       (SELECT sum(COALESCE("Corrected","Collected")) FROM "Cash"),
       (SELECT sum("Amount") FROM "Settlement"),
       (SELECT count(*) FROM pg_indexes WHERE tablename='Position' AND indexname='IX_Position_Geo' AND indexdef LIKE '% USING gist %');
'@
    # Pass SQL on stdin so Windows PowerShell preserves quoted PostgreSQL identifiers.
    function Get-RecoveryTotals([string]$database) {
        $sql | & $dockerCli exec -i $cid psql -XAt -v ON_ERROR_STOP=1 -U postgres -d $database
        if ($LASTEXITCODE) { throw "PostgreSQL reconciliation failed for $database." }
    }
    $original=Get-RecoveryTotals 'QRDB'
    $restored=Get-RecoveryTotals 'QRDB_REHEARSAL'
    if($original -ne $restored){throw 'Restored counts or financial totals differ.'}
    if($restored -notmatch '^[1-9]\d*\|[1-9]\d*\|[1-9]\d*\|\d+\|[1-9]\d*\|[1-9]\d*\|\d+\|-?\d+\|1$'){
        throw 'The restored database did not contain the expected trip, financial or spatial fixture data.'
    }
    Write-Output "PASS PostgreSQL restore (trips|cash|corrections|commission|nearby|migrations|effective cash|settled|position index) $restored"
} finally {
    if($cid -match '^[0-9a-f]{64}$'){ & $dockerCli rm --force --volumes $cid | Out-Null }
    foreach($key in $previous.Keys){[Environment]::SetEnvironmentVariable($key,$previous[$key])}
    Pop-Location
}
