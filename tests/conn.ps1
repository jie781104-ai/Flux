$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" @flags /define:TESTLINK /t:exe /out:dist\Connectivity.exe /main:Flux.Connectivity @sources tests\Connectivity.cs
if($LASTEXITCODE -ne 0){throw "Test compilation failed"}
& .\dist\Connectivity.exe
