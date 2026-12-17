# Draws src/MacroPad/app.ico: a pad with a knob and six keys.
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src\MacroPad\app.ico'
$sizes = 16, 24, 32, 48, 256
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'
    $k = $s / 32.0
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 32, 32, 40))), [single](5 * $k), [single](1 * $k), [single](22 * $k), [single](30 * $k))
    $g.FillEllipse([Drawing.Brushes]::White, [single](12 * $k), [single](3 * $k), [single](8 * $k), [single](8 * $k))
    $key = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 170, 90, 255))
    foreach ($y in 13, 19, 25) { foreach ($x in 8, 17) { $g.FillRectangle($key, [single]($x * $k), [single]($y * $k), [single](7 * $k), [single](4 * $k)) } }
    $g.Dispose()
    $m = New-Object IO.MemoryStream
    $b.Save($m, [Drawing.Imaging.ImageFormat]::Png)
    , $m.ToArray()
}
$f = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $f
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $d = [byte]($sizes[$i] % 256)
    $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$at)
    $at += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
[IO.File]::WriteAllBytes($out, $f.ToArray())
"$out $($f.Length) bytes"
