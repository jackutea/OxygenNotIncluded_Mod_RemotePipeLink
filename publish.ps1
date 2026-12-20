param([string]$Game = (Split-Path -Parent $PSScriptRoot), [switch]$Install, [switch]$Test, [switch]$Broadcast, [switch]$Zip)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'OxygenNotIncluded_Data\Managed'
$compiler = Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$(dotnet --version)\Roslyn\bincore\csc.dll"
$package = Join-Path $PSScriptRoot 'package'
$base = @('mscorlib','System','System.Core')
$refs = $base + @('netstandard','com.rlabrecque.steamworks.net','Assembly-CSharp','Assembly-CSharp-firstpass','0Harmony','Unity.TextMeshPro','UnityEngine','UnityEngine.CoreModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.TextRenderingModule','UnityEngine.InputLegacyModule','UnityEngine.IMGUIModule','UnityEngine.AnimationModule','UnityEngine.ImageConversionModule','UnityEngine.Physics2DModule')
function Invoke-LinkCompiler([string]$Output, [array]$Names, [array]$Sources, [string]$Kind) {
    $libs = $Names | ForEach-Object { "/reference:$managed\$_.dll" }
    dotnet $compiler /nologo /noconfig /nostdlib+ /langversion:latest /optimize+ /deterministic+ "/target:$Kind" "/out:$Output" $libs $Sources
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
}
if ($Test -or $Broadcast) {
    & "$PSScriptRoot\tests\Placement.ps1" -Mod $package
    $exe = Join-Path ([IO.Path]::GetTempPath()) 'InterdimensionalLink.Tests.exe'
    $gameRefs = $managed
    $managed = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
    Invoke-LinkCompiler $exe $base @("$PSScriptRoot\src\Language.cs","$PSScriptRoot\src\Channel.cs","$PSScriptRoot\src\Lan.cs","$PSScriptRoot\src\Hub.cs","$PSScriptRoot\tests\Transport.cs") 'exe'
    $managed = $gameRefs
    if ($Broadcast) { & $exe --broadcast } else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw '协议测试失败' }
}
Invoke-LinkCompiler "$package\InterdimensionalLink.dll" $refs (Get-ChildItem "$PSScriptRoot\src" -Filter '*.cs').FullName 'library'
if ($Zip) {
    & "$PSScriptRoot\pack.ps1"
} else {
    & "$PSScriptRoot\tests\Version.ps1" -Mod $package
}
if ($Install) {
    $dest = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Klei\OxygenNotIncluded\mods\local\InterdimensionalLink'
    New-Item -Path $dest -ItemType Directory -Force | Out-Null
    Get-ChildItem -LiteralPath $package | Copy-Item -Destination $dest -Recurse -Force
    Write-Host "已安装到 $dest"
}
