#requires -Version 7.0
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$version=[regex]::Match((Get-Content Updates.cs -Raw),'CurrentVersion="(\d+\.\d+\.\d+)"').Groups[1].Value
if(!$version){throw 'Missing CurrentVersion'}
$work=Join-Path $PSScriptRoot 'installer\build'
$payload=Join-Path $work 'payload'
New-Item -ItemType Directory -Force $payload|Out-Null
function Get-VerifiedFile($url,$path,$hash){
    if(!(Test-Path -LiteralPath $path)){
        Invoke-WebRequest $url -OutFile $path -TimeoutSec 150
    }
    if((Get-FileHash -LiteralPath $path).Hash -ne $hash){throw "Invalid SHA256 for $path"}
}
Get-VerifiedFile 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' "$work\tools.zip" 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4'
Get-VerifiedFile 'https://raw.githubusercontent.com/jrsoftware/issrc/main/Files/Languages/ChineseSimplified.isl' "$work\ChineseSimplified.isl" 'E0B0B350E2245F3C5E65586DFE43D574F6E7F06F2261149ABA284954B3FC9A8D'
Get-VerifiedFile 'https://github.com/moonlight-stream/moonlight-qt/releases/download/v6.2.0/MoonlightPortable-x64-6.2.0.zip' "$work\moonlight.zip" '6F91D268B41ED5CA8066D9D7578DC403B8DB190991FF48F00B1700465F8F7EBF'
Get-VerifiedFile 'https://raw.githubusercontent.com/moonlight-stream/moonlight-qt/v6.2.0/LICENSE' "$work\Moonlight-LICENSE.txt" '589ED823E9A84C56FEB95AC58E7CF384626B9CBF4FDA2A907BC36E103DE1BAD2'
$stage=Join-Path $work ('stage-'+[guid]::NewGuid().ToString('N'))
Expand-Archive "$work\moonlight.zip" "$stage\Moonlight"
Expand-Archive "$work\tools.zip" "$stage\compiler"
Copy-Item "$work\Moonlight-LICENSE.txt" $stage
$logo=[Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path installer\yaoying.png)))
(Get-Content installer\android.html -Raw).Replace('base64,LOGO','base64,'+$logo)|Set-Content "$stage\Yaoying-Android.html" -Encoding utf8
Copy-Item "$stage\Yaoying-Android.html" $work
(Get-Content installer\guide.txt -Raw).Replace('@VERSION@',$version)|Set-Content "$stage\使用指南.txt" -Encoding utf8BOM
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:installer\MyRemote.ico /resource:installer\yaoying.png,yaoying.png "/out:$stage\遥映.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll Remote.cs Network.cs Clipboard.cs Paste.cs Displays.cs Sessions.cs Adaptive.cs RateLink.cs WindowGuard.cs Link.cs Extras.cs Theme.cs Scene.cs Updates.cs
if($LASTEXITCODE){throw 'C# compile failed'}
$p=Start-Process "$stage\遥映.exe" -ArgumentList '--self-test --preview' -WindowStyle Hidden -Wait -PassThru
if($p.ExitCode){throw "Test failed $($p.ExitCode)"}
Copy-Item "$stage\遥映.exe" $payload
Copy-Item "$stage\preview.png" "$work\preview.png"
& "$stage\compiler\tools\ISCC.exe" /Q "/DMyVersion=$version" "/DStage=$stage" installer\MyRemote.iss
if($LASTEXITCODE){throw 'Installer build failed'}
$file=Get-Item "MyRemote-$version-Setup-x64.exe"
@{version=$version;size=$file.Length;sha256=(Get-FileHash $file).Hash}|ConvertTo-Json |Set-Content "$work\update.json" -Encoding utf8
Get-Content "$work\update.json"
