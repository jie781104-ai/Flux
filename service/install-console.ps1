$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'FluxConsole'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
foreach($file in 'console.mjs','replays.mjs','dashboard.html'){
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $folder
}
$node=(Get-Command node -CommandType Application).Source
$runner=Join-Path $folder 'node.exe'
if(!(Test-Path $runner)){Copy-Item -LiteralPath $node -Destination $runner}
& $runner (Join-Path $folder 'console.mjs') --check
if($LASTEXITCODE -ne 0){throw 'Dashboard validation failed'}
$path=Join-Path ([Environment]::GetFolderPath('Desktop')) 'Flux Dashboard.lnk'
$sh=New-Object -ComObject WScript.Shell
$link=$sh.CreateShortcut($path)
if((Test-Path $path) -and $link.TargetPath -ne $runner){throw 'Unrelated desktop shortcut already exists'}
$link.TargetPath=$runner
$link.Arguments='"'+(Join-Path $folder 'console.mjs')+'"'
$link.WorkingDirectory=$folder
$link.WindowStyle=7
$link.Description="Flux · 私有反馈和实战回放"
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\assets\Flux.ico') -Destination $folder
$link.IconLocation=(Join-Path $folder 'Flux.ico')+',0'
$link.Save()
Write-Output $path
