# Draws app.ico: a scalloped badge with signal bars, in the app's colours.
Add-Type -AssemblyName System.Drawing
$pngs = foreach ($s in 16, 20, 24, 32, 48, 64, 256) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'
    $pts = foreach ($i in 0..239) {
        $a = $i * [Math]::PI / 120; $q = $s / 2 * (0.94 + 0.06 * [Math]::Cos(9 * $a))
        New-Object Drawing.PointF ($s / 2 + $q * [Math]::Sin($a)), ($s / 2 - $q * [Math]::Cos($a))
    }
    $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0, 107, 85))), [Drawing.PointF[]]$pts)
    $bar = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(128, 248, 210))
    foreach ($i in 0..3) {
        $w = $s * 0.115; $h = $s * (0.16 + 0.115 * $i)
        $g.FillRectangle($bar, [single]($s * 0.23 + $i * $s * 0.145), [single]($s * 0.74 - $h), [single]$w, [single]$h)
    }
    $g.Dispose()
    $m = New-Object IO.MemoryStream
    $b.Save($m, [Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{ Size = $s; Data = $m.ToArray() }
}
$f = [IO.File]::Create("$PSScriptRoot\app.ico"); $w = New-Object IO.BinaryWriter $f
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$at = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
    $w.Write([byte]($p.Size % 256)); $w.Write([byte]($p.Size % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$p.Data.Length); $w.Write([uint32]$at); $at += $p.Data.Length
}
foreach ($p in $pngs) { $w.Write($p.Data) }
$w.Close()
