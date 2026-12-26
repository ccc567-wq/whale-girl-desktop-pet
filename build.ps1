[CmdletBinding()]
param(
    [switch]$WithNetwork,
    [switch]$Test,
    [switch]$Offline
)
$ErrorActionPreference='Stop'
if($env:OS -ne 'Windows_NT' -or ![Environment]::Is64BitOperatingSystem){
    throw '桌面端需要 64 位 Windows。其他系统见 docs/平台兼容性.md。'
}
$framework=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $framework 'csc.exe'
if(!(Test-Path -LiteralPath $csc)){ throw '未找到 .NET Framework 4.x 的 C# 编译器。' }
$out=Join-Path $PSScriptRoot 'dist'
$build=Join-Path $PSScriptRoot 'build'
$assets=Join-Path $PSScriptRoot 'assets'
$ico=Join-Path $build 'whale.ico'
$pet=Join-Path $out '鲸鱼娘桌宠.exe'
$paper=Join-Path $out 'Wallpaper\每日壁纸.exe'
foreach($dir in $build,$out,(Split-Path $paper)){
    [void][IO.Directory]::CreateDirectory($dir)
}
Add-Type -AssemblyName System.Drawing
$original=[Drawing.Image]::FromFile((Join-Path $assets 'icon.png'))
$buf=[Drawing.Bitmap]::new(256,256)
$g=[Drawing.Graphics]::FromImage($buf)
$stream=[IO.MemoryStream]::new()
try {
    $g.InterpolationMode='HighQualityBicubic'
    $g.DrawImage($original,11,0,234,256)
    $buf.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $writer=[IO.BinaryWriter]::new([IO.File]::Create($ico))
    try {
        $writer.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
        $writer.Write([int]$stream.Length)
        $writer.Write([int]22)
        $writer.Write($stream.ToArray())
    } finally { $writer.Dispose() }
} finally {
    $stream.Dispose()
    $g.Dispose()
    $buf.Dispose()
    $original.Dispose()
}
$flags=@('/nologo','/platform:x64','/langversion:5','/utf8output','/target:winexe','/optimize+','/warnaserror+','/r:System.Drawing.dll',
    "/r:$framework\WPF\PresentationFramework.dll","/r:$framework\WPF\PresentationCore.dll",
    "/r:$framework\WPF\WindowsBase.dll","/r:$framework\System.Xaml.dll")
$source=@(Get-ChildItem -LiteralPath "$PSScriptRoot\src\Pet","$PSScriptRoot\src\GoalBoard" -Recurse -Filter *.cs -File | Sort-Object FullName | ForEach-Object FullName)
$images=foreach($id in 'swim','wave','jump','speaker','flurry','work','poses','fish','rice'){
    "/resource:$assets\$id.png,$id.png"
}
& $csc @flags /main:Whale /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Windows.Forms.dll "/win32icon:$ico" "/out:$pet" @images @source
if($LASTEXITCODE){throw '桌宠编译失败'}
$wall=@(Get-ChildItem -LiteralPath "$PSScriptRoot\src\Wallpaper" -Filter *.cs -File | Sort-Object Name | ForEach-Object FullName)
& $csc @flags /define:PANEL /r:System.Runtime.Serialization.dll "/out:$paper" @wall
if($LASTEXITCODE){throw '壁纸工具编译失败'}
Write-Output '桌宠、目标画板和每日壁纸编译成功。'
if($Test){
    $check=Join-Path $build 'Smoke.exe'
    & $csc @flags /target:exe /main:Smoke /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.Security.dll /r:System.Windows.Forms.dll /codepage:65001 "/out:$check" @images @source "$PSScriptRoot\tests\Smoke.cs"
    if($LASTEXITCODE){throw '测试程序编译失败'}
    & $check
    if($LASTEXITCODE){throw '桌宠测试失败'}
}
if(!$WithNetwork){return}

# 使用锁文件中两项依赖的 SDK 文件，不提交第三方二进制或本机 vendor 目录。
function Resolve-PackageFile($meta,$package,$version,$name,$hash) {
    $match=@($meta.packages | Where-Object { $_.name -eq $package -and $_.version -eq $version })
    if($match.Count -ne 1){throw "锁定依赖缺失 $package $version"}
    $path=Join-Path (Split-Path $match[0].manifest_path) $name
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash){throw "依赖文件校验失败 $package"}
    return $path
}
$target='x86_64-pc-windows-gnu'
$network=Join-Path $out 'Network'
$rustOut=Join-Path $build 'cargo'
# MinGW 的 dlltool 和 windres 在非 ASCII 目录可能无法读写目标文件。
if($env:WHALEPET_CARGO_TARGET){
    $rustOut=[IO.Path]::GetFullPath($env:WHALEPET_CARGO_TARGET)
} elseif($rustOut -match '[^\x20-\x7E]'){
    $rootHash=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($PSScriptRoot))).Replace('-','').Substring(0,16)
    $rustOut=Join-Path $env:LOCALAPPDATA "WhalePet\Build\$rootHash"
}
if($rustOut -match '[^\x20-\x7E]'){
    throw '请将 WHALEPET_CARGO_TARGET 设置为自己的可写英文路径。'
}
$locked=@('--locked')
if($Offline){$locked+='--offline'}
foreach($tool in 'cargo','rustc','windres','gcc'){[void](Get-Command $tool -CommandType Application)}
$originalEnv=@{}
foreach($key in 'WHALEPET_WEBVIEW_SDK','WHALEPET_IMPORT_LIB','WHALEPET_ICON'){
    $originalEnv[$key]=[Environment]::GetEnvironmentVariable($key,'Process')
}
Push-Location -LiteralPath "$PSScriptRoot\src\Network"
try {
    $metadata=& cargo metadata @locked --format-version 1 --filter-platform $target
    if($LASTEXITCODE){throw 'Cargo 无法取得锁定依赖。'}
    $meta=$metadata | ConvertFrom-Json
    $env:WHALEPET_WEBVIEW_SDK=Resolve-PackageFile $meta 'webview2-com-sys' '0.38.2' 'x64\WebView2Loader.dll' '8427B1FC58EC707813E5C0A51EB5D69397BB333250A7B891BE4D3B123F1E0F1C'
    $env:WHALEPET_IMPORT_LIB=Resolve-PackageFile $meta 'windows_x86_64_gnu' '0.52.6' 'lib\libwindows.0.52.0.a' '33F0F658B3D2108A4B7BA7809E2DCB5AD0431D9C474BE5ADC5EFA2944F24F665'
    $env:WHALEPET_ICON=$ico
    if($Test){
        & cargo test @locked --release --target $target --target-dir $rustOut
        if($LASTEXITCODE){throw '网络面板测试失败'}
    }
    & cargo build @locked --release --target $target --target-dir $rustOut
    if($LASTEXITCODE){throw '网络面板构建失败'}
    [void][IO.Directory]::CreateDirectory($network)
    Copy-Item -LiteralPath "$rustOut\$target\release\v2rayn-network-panel.exe" -Destination $network
    Write-Output '网络面板编译成功。'
} finally {
    Pop-Location
    foreach($key in $originalEnv.Keys){ [Environment]::SetEnvironmentVariable($key,$originalEnv[$key],'Process') }
}
