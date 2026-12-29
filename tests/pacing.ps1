$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" @flags /define:NINE /define:QA /t:exe /out:dist\Pacing.exe /main:Flux.Pacing @sources tests\Pacing.cs
if($LASTEXITCODE -ne 0){throw 'Build failed'}
& .\dist\Pacing.exe
if($LASTEXITCODE -ne 0){throw 'Pacing check failed'}
