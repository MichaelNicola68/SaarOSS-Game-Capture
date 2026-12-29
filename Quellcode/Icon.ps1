Add-Type -AssemblyName System.Drawing
$b=[Drawing.Bitmap]::new(128,128)
$g=[Drawing.Graphics]::FromImage($b)
$g.SmoothingMode="AntiAlias"
$brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#101D2F'))
$g.FillEllipse($brush,2,2,124,124)
$p=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#50E7C3'),10)
$p.StartCap=$p.EndCap="Round"
$g.DrawArc($p,18,18,92,92,40,265)
$g.FillEllipse([Drawing.Brushes]::Salmon,94,14,24,24)
$g.FillPolygon([Drawing.Brushes]::White,[Drawing.Point[]]@([Drawing.Point]::new(51,39),[Drawing.Point]::new(51,89),[Drawing.Point]::new(89,64)))
$icon=[Drawing.Icon]::FromHandle($b.GetHicon())
$out=[IO.File]::Create((Join-Path $PSScriptRoot 'Capture.ico'))
$icon.Save($out)
$out.Dispose()
$icon.Dispose()
$g.Dispose()
$b.Dispose()
