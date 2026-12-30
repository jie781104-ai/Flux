param([switch]$Replay)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" @flags /t:exe /out:dist\Updates.exe /main:Flux.Updates @sources tests\Updates.cs
if($LASTEXITCODE -ne 0){throw 'Update test compilation failed'}
if($Replay){& .\dist\Updates.exe --local-replay}else{& .\dist\Updates.exe}
if($LASTEXITCODE -ne 0){throw 'Update test failed'}
