param([string]$Mod = (Join-Path (Split-Path -Parent $PSScriptRoot) 'package'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Read-KleiName([IO.BinaryReader]$Reader) {
    [Text.Encoding]::UTF8.GetString($Reader.ReadBytes($Reader.ReadInt32()))
}

# Resolve the actual symbol and frame that ONI plays for a building ghost.
function Test-Placement([string]$Name, [int]$Width, [int]$Height) {
$asset = Join-Path $Mod "anim\assets\$Name\$Name"
$anim = [IO.BinaryReader]::new([IO.File]::OpenRead("${asset}_anim.bytes"))
try {
    if ($anim.ReadUInt32() -ne 0x4d494e41 -or $anim.ReadInt32() -ne 5) { throw 'Expected ANIM v5' }
    $anim.BaseStream.Position = 16
    $clips = $anim.ReadInt32()
    $symbol = $null
    for ($i = 0; $i -lt $clips; $i++) {
        $name = Read-KleiName $anim
        $anim.BaseStream.Position += 8
        $frames = $anim.ReadInt32()
        for ($j = 0; $j -lt $frames; $j++) {
            $anim.BaseStream.Position += 16
            $parts = $anim.ReadInt32()
            if ($name -eq 'place') {
                if ($frames -ne 1 -or $parts -ne 1) { throw 'Expected one placement drawing' }
                $symbol = $anim.ReadInt32()
                $frame = $anim.ReadInt32()
                $anim.BaseStream.Position -= 8
            }
            $anim.BaseStream.Position += 60 * $parts
        }
    }
    if ($null -eq $symbol) { throw 'Missing placement animation' }
} finally { $anim.Dispose() }

$build = [IO.BinaryReader]::new([IO.File]::OpenRead("${asset}_build.bytes"))
try {
    if ($build.ReadUInt32() -ne 0x444c4942 -or $build.ReadInt32() -ne 10) { throw 'Expected BILD v10' }
    $count = $build.ReadInt32()
    $build.BaseStream.Position += 4
    $null = Read-KleiName $build
    $uv = $null
    for ($i = 0; $i -lt $count; $i++) {
        $hash = $build.ReadInt32()
        $build.BaseStream.Position += 12
        $n = $build.ReadInt32()
        for ($j = 0; $j -lt $n; $j++) {
            $index = $build.ReadInt32()
            $build.BaseStream.Position += 4
            $sheet = $build.ReadInt32()
            $bounds = 1..4 | ForEach-Object { $build.ReadSingle() }
            $rect = 1..4 | ForEach-Object { $build.ReadSingle() }
            if ($hash -eq $symbol -and $index -eq $frame) {
                if ($bounds[2] -ne $Width*200 -or $bounds[3] -ne $Height*200) { throw "Expected a $Width x $Height placement frame" }
                $uv = $rect
                $file = "${asset}_$sheet.png"
            }
        }
    }
    if (!$uv) { throw 'Missing placement symbol frame' }
} finally { $build.Dispose() }

$image = [Drawing.Bitmap]::new($file)
try {
    $x0 = [int]($uv[0] * $image.Width)
    $y0 = [int]($uv[1] * $image.Height)
    $x1 = [int]($uv[2] * $image.Width)
    $y1 = [int]($uv[3] * $image.Height)
    $opacity = 0
    for ($y = $y0; $y -lt $y1; $y++) {
        for ($x = $x0; $x -lt $x1; $x++) {
            $p = $image.GetPixel($x, $y)
            if (!$p.A) { continue }
            if ($p.R -ne 255 -or $p.G -ne 255 -or $p.B -ne 255) { throw "Non-white pixel at $x, $y" }
            $opacity += $p.A
        }
    }
    $coverage = $opacity / (255 * ($x1 - $x0) * ($y1 - $y0))
    if ($coverage -lt .05 -or $coverage -gt .55) { throw 'Expected transparent line art' }
    "PASS  $asset  place  $Width x $Height  white lines  coverage $($coverage.ToString('P1'))"
} finally { $image.Dispose() }
}

Test-Placement interdimensional_link 3 4
Test-Placement interdimensional_teleporter 2 3
