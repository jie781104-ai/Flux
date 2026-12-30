param([switch]$Providers)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
& "$fx\csc.exe" /nologo /t:exe /out:dist\FluxWindowFixture.exe tests\LocalWorker.cs
if($LASTEXITCODE){throw 'fixture'}
foreach($name in 'Recovery','Ranked','FramePipe'){
 & "$fx\csc.exe" @flags /define:QA /t:exe "/out:dist\$name.exe" "/main:Flux.$name" @sources "tests\$name.cs"
 if($LASTEXITCODE){throw "compile $name"}
 if($Providers -and $name -eq 'Recovery'){& ".\dist\$name.exe" --providers}else{& ".\dist\$name.exe"}
 if($LASTEXITCODE){throw "test $name"}
}
