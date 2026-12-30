param([switch]$Replay,[switch]$LocalOnly)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" @flags /t:exe /out:dist\Updates.exe /main:Flux.Updates @sources tests\Updates.cs
if($LASTEXITCODE -ne 0){throw 'Update test compilation failed'}
$options=@()
if($Replay){$options+='--local-replay'}
if($LocalOnly){$options+='--candidate'}
& .\dist\Updates.exe @options
if($LASTEXITCODE -ne 0){throw 'Update test failed'}
