[CmdletBinding(DefaultParameterSetName='Select')]
param(
    [Parameter(ParameterSetName='Select')][string]$Serial,
    [Parameter(Mandatory,ParameterSetName='Usb')][switch]$UsbOnly,
    [Parameter(ParameterSetName='Usb')][switch]$TestLaunch,
    [Parameter(ParameterSetName='Usb')][switch]$TestCustomerFlow
)

$ErrorActionPreference = 'Stop'
$python = $null
if ($TestCustomerFlow) {
    $TestLaunch = $true
    $python = Get-Command python.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$python) { throw 'The Customer screen test requires Python 3.10 or later on the PC.' }
}
$artifacts = Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts'
$packages = foreach ($name in 'Customer', 'Partner') {
    $file = Join-Path $artifacts "QuettaRide-$name.apk"
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "Missing $file. Run tools\Build-Android.ps1 first."
    }
    $file
}

$adb = (Get-Command adb.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (!$adb) {
    $roots = $env:ANDROID_HOME, $env:ANDROID_SDK_ROOT,
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
        (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Android\android-sdk')
    $adb = $roots | Where-Object { $_ } |
        ForEach-Object { Join-Path $_ 'platform-tools\adb.exe' } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (!$adb) { throw 'Android SDK platform-tools is required.' }

function Test-LocalApi {
    try {
        $live = Invoke-RestMethod 'http://127.0.0.1:5288/health/live' -TimeoutSec 2
        if ($live.service -ne 'Quetta Ride') { return $false }
        $info = Invoke-RestMethod 'http://127.0.0.1:5288/api/info' -TimeoutSec 2
        $ready = Invoke-WebRequest 'http://127.0.0.1:5288/health/ready' -UseBasicParsing -TimeoutSec 2
        return ($info.development -eq $true -and $ready.StatusCode -eq 200)
    } catch { return $false }
}

function Start-PhoneTestApi {
    if (Test-LocalApi) { return }
    $root = Split-Path $PSScriptRoot -Parent
    $project = Join-Path $root 'src\QuettaRide.Api'
    & dotnet build $project --nologo -v:quiet
    if ($LASTEXITCODE) { throw 'The local API build failed.' }
    $api = Start-Process -FilePath (Get-Command dotnet.exe).Source -WorkingDirectory $project -WindowStyle Hidden -PassThru -ArgumentList 'run --no-build --no-restore --launch-profile Local'
    $deadline = (Get-Date).AddSeconds(45)
    do {
        if (Test-LocalApi) {
            Write-Host "Development API ready on port 5288 (process $($api.Id))."
            return
        }
        if ($api.HasExited) { break }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $deadline)
    if (!$api.HasExited) { $api.Kill() }
    throw 'Quetta Ride development API did not become ready on port 5288. Check whether that port is already in use.'
}

function Test-PhoneScreen([string]$package) {
    $component = & $adb -s $Serial shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER $package |
        Where-Object { $_.Trim().StartsWith("$package/") } | Select-Object -Last 1
    if (!$component) { throw "Android could not find a launcher for $package." }
    $launch = & $adb -s $Serial shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n $component.Trim()
    if ($LASTEXITCODE -or !($launch -match '^\s*Status: ok\s*$')) { throw "$package failed to open: $launch" }
    $dump = '/data/local/tmp/quetta-ride-' + [guid]::NewGuid().ToString('N') + '.xml'
    try {
        $deadline = (Get-Date).AddSeconds(35)
        do {
            $null = & $adb -s $Serial shell uiautomator dump --compressed $dump
            if (!$LASTEXITCODE) {
                $raw = & $adb -s $Serial exec-out cat $dump
                if (!$LASTEXITCODE -and ($raw -join '') -match '<hierarchy') {
                    $screen = [xml]($raw -join '')
                    $controls = $screen.SelectNodes("//node[@package='$package' and @enabled='true' and @clickable='true']")
                    if ($controls.Count -ge 2) {
                        $message = "PASS $package displayed an interactive screen on the phone."
                        Write-Host $message
                        Add-Content -LiteralPath $resultPath -Value $message
                        return
                    }
                }
            }
            Start-Sleep -Milliseconds 700
        } while ((Get-Date) -lt $deadline)
        throw "$package did not display its controls. Unlock the phone and check for an Android permission dialog."
    } finally {
        $null = & $adb -s $Serial shell rm -f $dump
    }
}

if ($UsbOnly) {
    & $adb start-server
    if ($LASTEXITCODE) { throw 'ADB could not start on this PC. Run the installer in your Windows PowerShell session.' }
    Write-Host 'Waiting for your USB phone. Unlock the phone and approve USB debugging. Press Ctrl+C to cancel.'
    & $adb -d wait-for-device
    if ($LASTEXITCODE) { throw 'Could not select one USB phone. Check the cable and disconnect any other USB debugging devices.' }
    $Serial = & $adb -d get-serialno
    if ($LASTEXITCODE -or !$Serial -or $Serial -eq 'unknown') { throw 'Could not identify the USB phone.' }
} else {
    $listing = & $adb devices
    if ($LASTEXITCODE) { throw 'ADB could not list devices. Check that its daemon can start on this PC.' }
    $ready = @($listing | ForEach-Object { if ($_ -match '^(\S+)\s+device\s*$') { $Matches[1] } })
    if ($Serial) {
        if ($ready -cnotcontains $Serial) { throw "Device $Serial is unavailable. Connect it and approve USB debugging." }
    } else {
        if (!$ready.Count) { throw 'Connect an Android phone and allow USB debugging, or start an emulator.' }
        if ($ready.Count -gt 1) { throw "Multiple Android devices are ready. Run with -Serial and one of: $($ready -join ', ')." }
        $Serial = $ready[0]
    }
}

if ($TestLaunch) { Start-PhoneTestApi }
& $adb -s $Serial reverse tcp:5288 tcp:5288
if ($LASTEXITCODE) { throw "Could not forward API port 5288 for $Serial." }
foreach ($file in $packages) {
    & $adb -s $Serial install -r $file
    if ($LASTEXITCODE) { throw "Install failed for $file on $Serial." }
}
Write-Output "Both apps are installed on $Serial. Keep the local API running on port 5288."
if ($TestLaunch) {
    $resultPath = Join-Path $artifacts ('phone-test-' + [guid]::NewGuid().ToString('N') + '.log')
    Set-Content -LiteralPath $resultPath -Value "$(Get-Date -Format o) Both APKs installed via USB."
    $request = @'
if command -v curl >/dev/null 2>&1; then
    curl --noproxy '*' -siS --max-time 8 http://127.0.0.1:5288/health/live
else
    { printf 'GET /health/live HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n'; sleep 2; } | toybox timeout 8 toybox nc 127.0.0.1 5288
fi
'@
    $probe = (& $adb -s $Serial shell $request.Replace("`r", '') 2>&1 | Out-String).Trim()
    $probeExit = $LASTEXITCODE
    $connected = ($probe -match '(?m)^HTTP/1\.[01] 200\b') -and ($probe -match '"service"\s*:\s*"Quetta Ride"')
    $connectionResult = if ($connected) {
        'PASS Phone reached Quetta Ride through USB.'
    } else {
        $firstLine = ($probe -split '\r?\n' | Select-Object -First 1)
        if (!$firstLine) { $firstLine = 'No HTTP response received.' }
        "Could not verify phone-to-API connectivity (probe exit $probeExit). $firstLine"
    }
    Write-Host $connectionResult
    Add-Content -LiteralPath $resultPath -Value $connectionResult
    Test-PhoneScreen 'pk.quettaride.partner'
    Test-PhoneScreen 'pk.quettaride.customer'
    if ($TestCustomerFlow) {
        $uiTest = Join-Path (Split-Path $PSScriptRoot -Parent) 'tests\phone_customer.py'
        & $python.Source -u $uiTest --adb $adb --serial $Serial | ForEach-Object {
            Write-Host $_
            Add-Content -LiteralPath $resultPath -Value $_
        }
        if ($LASTEXITCODE) { throw "Customer screen test failed. See $resultPath." }
        return
    }
    if (!$connected) { throw $connectionResult }
}
