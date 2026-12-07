# redact_screenshot.ps1
# Captures the screen, runs Windows' built-in on-device OCR (nothing leaves
# the PC for this step) to find text that LOOKS sensitive, and paints solid
# black boxes over those regions before saving. Best-effort, not perfect -
# always glance at the result before sharing it anywhere.

param([string]$OutPath)

Add-Type -AssemblyName System.Windows.Forms, System.Drawing

# ---- 1. Capture the screen ------------------------------------------------
$bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)

$tempPath = Join-Path $env:TEMP "eclipse_raw_capture.png"
$bmp.Save($tempPath, [System.Drawing.Imaging.ImageFormat]::Png)

# ---- 2. Set up WinRT async plumbing (needed to call Windows' OCR API) ----
$ocrSucceeded = $false
try {
    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
        $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
        $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
    })[0]

    function Await($WinRtTask, $ResultType) {
        $asTask = $asTaskGeneric.MakeGenericMethod($ResultType)
        $netTask = $asTask.Invoke($null, @($WinRtTask))
        $netTask.Wait(-1) | Out-Null
        return $netTask.Result
    }

    [Windows.Storage.StorageFile,Windows.Storage.StorageFile,ContentType=WindowsRuntime] | Out-Null
    [Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams.IRandomAccessStream,ContentType=WindowsRuntime] | Out-Null
    [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging.BitmapDecoder,ContentType=WindowsRuntime] | Out-Null
    [Windows.Graphics.Imaging.SoftwareBitmap,Windows.Graphics.Imaging.SoftwareBitmap,ContentType=WindowsRuntime] | Out-Null
    [Windows.Media.Ocr.OcrEngine,Windows.Media.Ocr.OcrEngine,ContentType=WindowsRuntime] | Out-Null
    [Windows.Media.Ocr.OcrResult,Windows.Media.Ocr.OcrResult,ContentType=WindowsRuntime] | Out-Null

    $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($tempPath)) ([Windows.Storage.StorageFile])
    $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $softwareBitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])

    $ocrEngine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
    if ($ocrEngine) {
        $ocrResult = Await ($ocrEngine.RecognizeAsync($softwareBitmap)) ([Windows.Media.Ocr.OcrResult])
        $ocrSucceeded = $true
    }
} catch {
    $ocrSucceeded = $false
}

# ---- 3. Flag likely-sensitive lines and black them out --------------------
if ($ocrSucceeded -and $ocrResult) {
    $sensitivePatterns = @(
        '\bpass(word)?\b\s*[:\-]?\s*\S+',
        '\bsecret\b',
        '\bapi[_\s]?key\b',
        '\btoken\b',
        '●{4,}', '\*{4,}',
        '\bsk-[A-Za-z0-9]{10,}',
        '\bghp_[A-Za-z0-9]{10,}',
        '\d{4}[\s-]\d{4}[\s-]\d{4}[\s-]\d{4}',
        '[A-Za-z0-9+/]{28,}={0,2}'
    )

    $brush = [System.Drawing.Brushes]::Black
    foreach ($line in $ocrResult.Lines) {
        $lineText = $line.Text
        $isSensitive = $false
        foreach ($pattern in $sensitivePatterns) {
            if ($lineText -match $pattern) { $isSensitive = $true; break }
        }
        if ($isSensitive) {
            foreach ($word in $line.Words) {
                $r = $word.BoundingRect
                $pad = 3
                $g.FillRectangle(
                    $brush,
                    [float]($r.X - $pad), [float]($r.Y - $pad),
                    [float]($r.Width + $pad * 2), [float]($r.Height + $pad * 2)
                )
            }
        }
    }
    $g.Flush()
}

# ---- 4. Save the final (possibly redacted) image --------------------------
$bmp.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
Remove-Item $tempPath -ErrorAction SilentlyContinue

if ($ocrSucceeded) {
    Write-Output "REDACTED_OK"
} else {
    Write-Output "OCR_UNAVAILABLE"
}
