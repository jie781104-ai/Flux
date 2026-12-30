param([int]$Rollout=100,[switch]$Paused,[switch]$Init,[switch]$LocalOnly)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
if($Rollout -lt 0 -or $Rollout -gt 100){throw 'Rollout 0-100'}
$p=[Security.Cryptography.CspParameters]::new(24)
$p.KeyContainerName='Flux.Update.Release.v1'
$p.Flags=[Security.Cryptography.CspProviderFlags]::UseNonExportableKey
if(!$Init){$p.Flags=[Security.Cryptography.CspProviderFlags]::UseExistingKey}
$key=[Security.Cryptography.RSACryptoServiceProvider]::new(3072,$p)
$key.PersistKeyInCsp=$true
try{
 $pub=$key.ToXmlString($false)
 if($Init){$pub;return}
 if(!([IO.File]::ReadAllText("$PWD\src\SignedUpdate.cs").Contains($pub))){throw 'Signing identity mismatch'}
 $f=Get-Item delivery\site\Flux-Setup.exe
 $v=([Version]$f.VersionInfo.FileVersion).ToString(3)
 $body=[ordered]@{channel='jie781104-ai/Flux';version=$v;size=$f.Length;hash=(Get-FileHash $f).Hash;rollout=$Rollout;paused=$Paused.IsPresent;issued=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()}
 $bytes=[Text.Encoding]::UTF8.GetBytes(($body|ConvertTo-Json -Compress))
 $sig=$key.SignData($bytes,'SHA256')
 $envelope=[ordered]@{payload=[Convert]::ToBase64String($bytes);signature=[Convert]::ToBase64String($sig)}
 $output=if($LocalOnly){"$PWD\dist\candidate.json"}else{"$PWD\docs\stable.json"}
 [IO.File]::WriteAllText($output,($envelope|ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
}finally{$key.Dispose()}
