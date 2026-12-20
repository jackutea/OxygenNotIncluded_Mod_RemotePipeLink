# Packaging is independent of compilation so manual-only updates reuse the tested DLL.
$ErrorActionPreference = 'Stop'
$package = Join-Path $PSScriptRoot 'package'
$file = Join-Path $PSScriptRoot 'InterdimensionalLink.zip'
$manualText = Get-Content -LiteralPath "$PSScriptRoot/使用说明.md" -Raw -Encoding utf8
if ([string]::IsNullOrWhiteSpace($manualText)) { throw '使用说明.md 不能为空' }
$guide = $manualText.Trim() -replace '(?m)^#{1,2} ', '' -replace '\x60', ''
$files = Get-ChildItem -LiteralPath $package -File -Recurse
foreach ($required in 'mod.yaml','mod_info.yaml','InterdimensionalLink.dll') {
    if (!(Test-Path -LiteralPath "$package/$required" -PathType Leaf)) { throw "缺少 $required" }
}
if ($files.Extension -contains '.zip') { throw '请先移除 package 内的嵌套 ZIP' }
& "$PSScriptRoot/tests/Version.ps1" -Mod $package

$temp = "$file.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create, [Text.Encoding]::UTF8)
    try {
        $manual = $archive.CreateEntry('使用说明.txt')
        $writer = [IO.StreamWriter]::new($manual.Open(), [Text.UTF8Encoding]::new($true))
        try { $writer.WriteLine($guide) } finally { $writer.Dispose() }
        foreach ($entry in $files) {
            $rel = [IO.Path]::GetRelativePath($package, $entry.FullName).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $entry.FullName, "InterdimensionalLink/$rel")
        }
    } finally { $archive.Dispose() }
    [IO.File]::Move($temp, $file, $true)
    Write-Host "已打包 $file"
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
