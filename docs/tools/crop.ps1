param([string]$Dir = (Join-Path $PSScriptRoot '..\screenshots\en'))
# Gros plans pour le README, découpés dans les captures complètes (coordonnées en pixels, captures de 2040×1275).
Add-Type -AssemblyName System.Drawing

$crops = @(
    @{ From = 'main.png';     To = 'crop-media.png';    X = 880;  Y = 286;  W = 1130; H = 375 },
    @{ From = 'main.png';     To = 'crop-icons.png';    X = 370;  Y = 298;  W = 475;  H = 510 },
    @{ From = 'auto.png';     To = 'crop-auto.png';     X = 400;  Y = 48;   W = 1240; H = 1180 },
    @{ From = 'autorun.png';  To = 'crop-autorun.png';  X = 400;  Y = 48;   W = 1240; H = 1180 },
    @{ From = 'systems.png';  To = 'crop-systems.png';  X = 0;    Y = 95;   W = 365;  H = 690 },
    @{ From = 'delete.png';   To = 'crop-delete.png';   X = 676;  Y = 399;  W = 690;  H = 478 },
    @{ From = 'video.png';    To = 'crop-video.png';    X = 880;  Y = 265;  W = 1130; H = 245 },
    @{ From = 'upload.png';   To = 'crop-progress.png'; X = 1440; Y = 1104; W = 576;  H = 146 },
    @{ From = 'settings.png'; To = 'crop-settings.png'; X = 375;  Y = 241;  W = 1290; H = 793 },
    @{ From = 'files.png';    To = 'crop-files.png';    X = 270;  Y = 68;   W = 1500; H = 1140 },
    @{ From = 'ffmpeg.png';   To = 'crop-ffmpeg.png';   X = 400;  Y = 708;  W = 1240; H = 168 },
    @{ From = 'saves.png';    To = 'crop-saves.png';    X = 405;  Y = 128;  W = 1230; H = 1020 },
    @{ From = 'find.png';     To = 'crop-find.png';     X = 405;  Y = 128;  W = 1230; H = 1020 },
    @{ From = 'check.png';    To = 'crop-check.png';    X = 380;  Y = 118;  W = 1280; H = 1040 }
)

foreach ($c in $crops) {
    if (-not (Test-Path (Join-Path $Dir $c.From))) { continue }
    $source = [System.Drawing.Image]::FromFile((Join-Path $Dir $c.From))
    try {
        $target = New-Object System.Drawing.Bitmap $c.W, $c.H
        $g = [System.Drawing.Graphics]::FromImage($target)
        $g.DrawImage($source, (New-Object System.Drawing.Rectangle 0, 0, $c.W, $c.H), (New-Object System.Drawing.Rectangle $c.X, $c.Y, $c.W, $c.H), [System.Drawing.GraphicsUnit]::Pixel)
        $g.Dispose()
        $target.Save((Join-Path $Dir $c.To), [System.Drawing.Imaging.ImageFormat]::Png)
        $target.Dispose()
        Write-Output "$($c.To)"
    }
    finally { $source.Dispose() }
}
