$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
. .\build.ps1
if(!(Test-Path preview)){New-Item -ItemType Directory preview|Out-Null}
# Isolate the settings, privileged game changes and network at the boundaries of this test build.
$sharing=[IO.File]::ReadAllText("$PWD\src\Sharing.cs")
$sharing=$sharing.Substring(0,$sharing.IndexOf('        try{using(var k=Registry.CurrentUser.OpenSubKey(ShareKey))', $sharing.IndexOf('int ReadPreference()')))+"        return Preference(fakeChoice,Receiver);}"+$sharing.Substring($sharing.IndexOf('    bool IsAutomatic()'))
$sharing=$sharing.Substring(0,$sharing.IndexOf('        using(var k=Registry.CurrentUser.CreateSubKey(ShareKey))', $sharing.IndexOf('void SavePreference(')))+'        fakeChoice=enabled?"1:"+Receiver:"";'+$sharing.Substring($sharing.IndexOf('        if(!enabled)'))
$sharing=$sharing.Replace('await Task.Run(()=>Submit(body))','sent.Add(body)')
if($sharing.Contains('Submit(body)') -or $sharing.Contains('SetValue("Auto"')){throw 'isolation failed'}
$ultimate=[IO.File]::ReadAllText("$PWD\src\Ultimate.cs")
$ultimate=$ultimate.Substring(0,$ultimate.IndexOf('eligibleSession=IsAutomatic();'))+'eligibleSession=IsAutomatic();}'+$ultimate.Substring($ultimate.IndexOf('    void TryWallpaper('))
[IO.File]::WriteAllText("$PWD\dist\FakeShare.cs",$sharing)
[IO.File]::WriteAllText("$PWD\dist\FakeUltimate.cs",$ultimate)
$liquid=[IO.File]::ReadAllText("$PWD\src\Liquid.cs").Replace('hostActive=W.IsActive','hostActive=activeFixture')
[IO.File]::WriteAllText("$PWD\dist\FakeLiquid.cs",$liquid)
$app=[IO.File]::ReadAllText("$PWD\src\App.cs").Replace('session.Restore()','FixtureRestore()')
[IO.File]::WriteAllText("$PWD\dist\FakeApp.cs",$app)
$qaSources=$sources|Where-Object {$_ -notmatch '(Sharing|Ultimate|Liquid|App)\.cs$'}
& "$fx\csc.exe" @flags /define:QA /t:exe /out:dist\Choices.exe /main:Flux.Desktop @qaSources dist\FakeApp.cs dist\FakeLiquid.cs dist\FakeShare.cs dist\FakeUltimate.cs tests\Choices.cs
if($LASTEXITCODE -ne 0){throw 'Choice compilation failed'}
& .\dist\Choices.exe
if($LASTEXITCODE -ne 0){throw 'Choice test failed'}
