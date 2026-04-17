param(
    [Parameter(Mandatory = $true)]
    [string]$InputFile,

    [string]$OutputFile
)

if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
    Write-Error "ffmpeg was not found in PATH. Install ffmpeg first, then rerun this script."
    exit 1
}

$resolvedInput = Resolve-Path -LiteralPath $InputFile -ErrorAction Stop

if ([string]::IsNullOrWhiteSpace($OutputFile)) {
    $directory = Split-Path -Parent $resolvedInput
    $name = [System.IO.Path]::GetFileNameWithoutExtension($resolvedInput)
    $OutputFile = Join-Path $directory ($name + "_unity.mp4")
}

$ffmpegArgs = @(
    "-y"
    "-i", $resolvedInput
    "-c:v", "libx264"
    "-pix_fmt", "yuv420p"
    "-profile:v", "high"
    "-level", "4.2"
    "-movflags", "+faststart"
    "-vf", "scale='min(1920,iw)':-2:force_original_aspect_ratio=decrease"
    "-c:a", "aac"
    "-b:a", "192k"
    $OutputFile
)

Write-Host "Converting to Unity-friendly MP4..."
Write-Host "Input : $resolvedInput"
Write-Host "Output: $OutputFile"

& ffmpeg @ffmpegArgs

if ($LASTEXITCODE -ne 0) {
    Write-Error "ffmpeg conversion failed."
    exit $LASTEXITCODE
}

Write-Host "Done. Add the converted file to Assets\\StreamingAssets\\PuzzleVideos and click Refresh Folder in Unity."
