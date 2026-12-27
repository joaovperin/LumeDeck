$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$bitmap=New-Object System.Drawing.Bitmap 128,128
$graphics=[Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode='AntiAlias'
$shape=New-Object Drawing.Drawing2D.GraphicsPath
foreach($arc in @(@(0,0,180),@(71,0,270),@(71,71,0),@(0,71,90))) { $shape.AddArc($arc[0],$arc[1],56,56,$arc[2],90) }
$shape.CloseFigure()
$gradient=New-Object Drawing.Drawing2D.LinearGradientBrush ([Drawing.Point]::new(8,0)),([Drawing.Point]::new(110,120)),([Drawing.Color]::FromArgb(186,166,255)),([Drawing.Color]::FromArgb(105,81,220))
$graphics.FillPath($gradient,$shape)
$graphics.FillPolygon([Drawing.Brushes]::White,[Drawing.Point[]]@([Drawing.Point]::new(28,31),[Drawing.Point]::new(51,31),[Drawing.Point]::new(51,77),[Drawing.Point]::new(101,77),[Drawing.Point]::new(85,99),[Drawing.Point]::new(28,99)))
$mint=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(142,255,220))
$graphics.FillPolygon($mint,[Drawing.Point[]]@([Drawing.Point]::new(65,65),[Drawing.Point]::new(65,43),[Drawing.Point]::new(99,19),[Drawing.Point]::new(99,42)))
$graphics.Dispose()
$bitmap.Save("$PSScriptRoot\Logo.png",[Drawing.Imaging.ImageFormat]::Png)
$bytes=[IO.File]::ReadAllBytes("$PSScriptRoot\Logo.png")
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\Logo.ico"))
$writer.Write([byte[]](0,0,1,0,1,0,128,128,0,0,1,0,32,0))
$writer.Write([int]$bytes.Length)
$writer.Write([int]22)
$writer.Write($bytes)
$writer.Close()
$bitmap.Dispose()
$shape.Dispose()
$gradient.Dispose()
$mint.Dispose()
