param([string]$Lang, [string]$OutDir, [string[]]$Shots, [int]$Port = 5880, [string]$Token = 'demo', [double]$Scale = 1.5, [int]$DebugPort = 9333)
# Captures d'écran de RetroScrap par Edge sans fenêtre, piloté par le protocole DevTools.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
# Un port différent par lancement permet de faire deux séries en même temps.
$profileDir = Join-Path $here "edge-profile-$Lang-$DebugPort"
New-Item -ItemType Directory -Force $OutDir | Out-Null

$proc = Start-Process $edge -PassThru -ArgumentList @('--headless=new', "--remote-debugging-port=$debugPort", "--user-data-dir=`"$profileDir`"",
    '--window-size=1360,850', '--hide-scrollbars', '--mute-audio', '--autoplay-policy=no-user-gesture-required', 'about:blank')
try {
    $targets = $null
    for ($i = 0; $i -lt 120 -and -not ($targets | Where-Object { $_.type -eq "page" }); $i++) {
        Start-Sleep -Milliseconds 250
        try { $targets = Invoke-RestMethod "http://127.0.0.1:$debugPort/json" } catch { }
    }
    $page = $targets | Where-Object { $_.type -eq 'page' } | Select-Object -First 1
    $ws = New-Object System.Net.WebSockets.ClientWebSocket
    $ws.ConnectAsync([Uri]$page.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
    $script:nextId = 0

    function Send-Cdp([string]$method, $params = @{}) {
        $script:nextId++
        $id = $script:nextId
        $json = @{ id = $id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($json)
        $ws.SendAsync([ArraySegment[byte]]::new($bytes), 'Text', $true, [Threading.CancellationToken]::None).Wait()
        while ($true) {
            $buffer = New-Object byte[] 1048576
            $ms = New-Object IO.MemoryStream
            do {
                $result = $ws.ReceiveAsync([ArraySegment[byte]]::new($buffer), [Threading.CancellationToken]::None).Result
                $ms.Write($buffer, 0, $result.Count)
            } while (-not $result.EndOfMessage)
            $message = [Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json
            if ($message.id -eq $id) {
                if ($message.error) { throw "$method : $($message.error.message)" }
                return $message.result
            }
        }
    }

    function Eval([string]$code) {
        $r = Send-Cdp 'Runtime.evaluate' @{ expression = $code; awaitPromise = $true; returnByValue = $true }
        if ($r.exceptionDetails) { throw "JS : $($r.exceptionDetails.exception.description)" }
        return $r.result.value
    }

    Send-Cdp 'Emulation.setDeviceMetricsOverride' @{ width = 1360; height = 850; deviceScaleFactor = $Scale; mobile = $false } | Out-Null
    Send-Cdp 'Page.enable' | Out-Null
    Send-Cdp 'Page.navigate' @{ url = "http://127.0.0.1:$Port/?t=$Token" } | Out-Null
    Start-Sleep -Seconds 3
    Eval "localStorage.setItem('lang', '$Lang'); 'ok'" | Out-Null
    Send-Cdp 'Page.reload' | Out-Null
    Start-Sleep -Seconds 4
    # Aucune console n'est ouverte au démarrage : on choisit celle de la démo.
    Eval "openConsole(S.state.profiles.find((p) => p.name === 'RG35XX Plus').id); 'ok'" | Out-Null
    Eval ([IO.File]::ReadAllText((Join-Path $here 'stage.js'))) | Out-Null

    foreach ($shot in ($Shots -join "," -split ",")) {
        $state = Eval "stage('$shot')"
        $png = Send-Cdp 'Page.captureScreenshot' @{ format = 'png' }
        $file = Join-Path $OutDir "$shot.png"
        [IO.File]::WriteAllBytes($file, [Convert]::FromBase64String($png.data))
        Write-Output "$shot -> $file ($state)"
    }
}
finally {
    if ($ws) { $ws.Dispose() }
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" | Where-Object { $_.CommandLine -like "*$profileDir*" } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}
