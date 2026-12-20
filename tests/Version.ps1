param([Parameter(Mandatory)][string]$Mod)
$ErrorActionPreference = 'Stop'
$expected = (Get-Content -LiteralPath "$PSScriptRoot/../VERSION" -Raw).Trim()
$manifest = Get-Content -LiteralPath "$Mod/mod_info.yaml" -Raw
$actual = [Reflection.AssemblyName]::GetAssemblyName((Resolve-Path -LiteralPath "$Mod/InterdimensionalLink.dll").Path).Version.ToString()
if ($expected -ne $actual -or $manifest -notmatch '(?m)^version:\s*"([0-9.]+)"\s*$' -or $Matches[1] -ne $expected) {
    throw "请统一 VERSION ($expected)、mod_info.yaml 和 DLL ($actual) 的版本号"
}
Write-Host "版本校验通过 $expected"
