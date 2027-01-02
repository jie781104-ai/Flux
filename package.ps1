param([switch]$UseCurrentBuild)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not $UseCurrentBuild) { & .\build.ps1 }
$folder = 'release-15.0.0'
$zip = 'Flux-Liquid-15.0.0-Windows-x64.zip'
if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath $zip)) {
    $suffix = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $folder = "release-15.0.0-$suffix"
    $zip = "Flux-Liquid-15.0.0-Windows-x64-$suffix.zip"
}
New-Item -ItemType Directory -Path $folder | Out-Null
$files = @('Flux.exe','PresentMon-2.6.1-x64.exe','Microsoft.Web.WebView2.Core.dll',
           'Microsoft.Web.WebView2.Wpf.dll','WebView2Loader.dll','WebView2-NOTICE.txt',
           'WebView2-LICENSE.txt','PresentMon-LICENSE.txt','glisse-LICENSE.txt',
           'react-dom-LICENSE.txt','react-LICENSE.txt','lucide-react-LICENSE.txt')
foreach ($filename in $files) {
    Copy-Item -LiteralPath "dist\$filename" -Destination $folder
}
Copy-Item -LiteralPath 'LICENSE' -Destination "$folder\Flux-LICENSE.txt"
$scheduler = Resolve-Path 'node_modules\.pnpm\scheduler@*\node_modules\scheduler\LICENSE'
if (@($scheduler).Count -ne 1) { throw "Check scheduler license location" }
Copy-Item -LiteralPath $scheduler.Path -Destination "$folder\scheduler-LICENSE.txt"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /t:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets\Flux.ico /win32manifest:assets\app.manifest /r:System.Windows.Forms.dll "/out:$folder\FluxPreview.exe" tools\StartPreview.cs
if ($LASTEXITCODE -ne 0) { throw "Preview launcher build failed" }
$guide = ((Get-Content -Raw -Encoding UTF8 -LiteralPath README.md) -split '## 构建')[0]
$guide = $guide -replace '(?m)^!\[.*\]\(.*\)\s*',''
$guide.Replace([char]96, [char]32).Replace("release\",'').Trim() | Set-Content -LiteralPath "$folder\使用说明.txt" -Encoding UTF8
Compress-Archive -LiteralPath $folder -DestinationPath $zip
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $zip).Path)
try {
    $items = Get-ChildItem -File -LiteralPath $folder
    if ($items.Count -ne $archive.Entries.Count) { throw "Unexpected number of files" }
    foreach ($entry in $archive.Entries) {
        $stream = $entry.Open()
        try {
            $check = (Get-FileHash -InputStream $stream).Hash
            if ($check -ne (Get-FileHash -LiteralPath "$folder\$($entry.Name)").Hash) { throw "Check failed $($entry.Name)" }
        } finally { $stream.Dispose() }
    }
    Write-Output "Verified all $($items.Count) files in $zip"
} finally { $archive.Dispose() }


