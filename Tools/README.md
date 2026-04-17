# Video Conversion Helper

If Unity rejects an `.mp4`, convert it with the PowerShell helper in this folder.

Example:

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\Convert-VideoForUnity.ps1 -InputFile ".\Assets\StreamingAssets\PuzzleVideos\bad-video.mp4"
```

What it does:

- re-encodes video as H.264
- forces pixel format to `yuv420p`
- adds `faststart` metadata
- scales very large files down to at most 1920px wide
- encodes audio as AAC

Output files use the `_unity.mp4` suffix by default.
