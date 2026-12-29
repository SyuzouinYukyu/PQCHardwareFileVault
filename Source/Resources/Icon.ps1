# Editable WPF vector paths in a 256 unit view box. No network or designer runtime.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
Set-Location $PSScriptRoot
function New-GradientBrush($colors){
 $brush=[Windows.Media.LinearGradientBrush]::new()
 $brush.StartPoint=[Windows.Point]::new(0.2,0)
 $brush.EndPoint=[Windows.Point]::new(0.8,1)
 for($i=0;$i -lt $colors.Count;$i++){
  $brush.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString($colors[$i]),$i/($colors.Count-1)))
 }
 return $brush
}
function Write-VectorShape($data,$fill,$stroke=$null,$width=1){
 $pen=$null
 if($stroke){$pen=[Windows.Media.Pen]::new($stroke,$width);$pen.StartLineCap='Round';$pen.EndLineCap='Round';$pen.LineJoin='Round'}
 $dc.DrawGeometry($fill,$pen,[Windows.Media.Geometry]::Parse($data))
}
function New-VaultImage([int]$n) {
 $visual=[Windows.Media.DrawingVisual]::new()
 $dc=$visual.RenderOpen()
 $dc.PushTransform([Windows.Media.ScaleTransform]::new($n/256,$n/256))
 $metal=New-GradientBrush @('#ecffff','#51dfff','#1568d5','#84f6ff','#174899')
 $deep=New-GradientBrush @('#114792','#061e48','#040d26')
 $aqua=New-GradientBrush @('#eeffff','#51ffff','#14baf7')
 $rim='M128,6 Q132,6 139,9 L232,44 Q241,47 241,57 L241,109 C241,175 196,217 136,248 Q128,252 120,248 C60,217 15,175 15,109 L15,57 Q15,47 24,44 L117,9 Q124,6 128,6 Z'
 Write-VectorShape $rim $metal '#041b43' 5
 Write-VectorShape 'M128 22 L226 59 V109 C226 165 188 202 128 234 C68 202 30 165 30 109 V59 Z' $deep '#86eaff' 2
 if($n -ge 40){
 Write-VectorShape 'M128 32 L216 65 V109 C216 159 180 195 128 222 C76 195 40 159 40 109 V65 Z' $null '#2362a2' 2
 Write-VectorShape 'M128 23 L225 59 V83 L32 135 Q30 126 30 108 V59 Z' '#124dccff'
 foreach($x in 0,1){
 if($x){$dc.PushTransform([Windows.Media.ScaleTransform]::new(-1,1,128,0))}
 Write-VectorShape 'M36 119 H66 L76 109 M44 145 H66 L81 130 M65 170 H80 L94 156' $null '#3eaff2' 4
 foreach($pt in @('76,109','81,130','94,156')){$dc.DrawEllipse([Windows.Media.Brushes]::Cyan,$null,[Windows.Point]::Parse($pt),4,4)}
 if($x){$dc.Pop()}
 }
 }
 if($n -ge 32){
 Write-VectorShape 'M58 96 C70 34 185 34 198 96 M79 91 C94 53 163 53 178 92 M96 97 C105 74 151 74 160 97' $null $aqua 8
 Write-VectorShape 'M105 176 L102 184 M151 176 L154 184 M128 185 V201' $null '#38dffe' 6
 } else {
 Write-VectorShape 'M61 94 C79 31 177 31 195 94' $null $aqua 16
 }
 $dc.PushTransform([Windows.Media.ScaleTransform]::new($(if($n -lt 32){1.32}else{1}),$(if($n -lt 32){1.27}else{1}),128,130))
 Write-VectorShape 'M115 142 A24 24 0 1 1 141 142 L151 171 H105 Z' $aqua '#021532' 5
 $dc.Pop();$dc.Pop();$dc.Close()
 $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $bitmap.Render($visual)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
 $stream=[IO.MemoryStream]::new();$encoder.Save($stream);return ,$stream.ToArray()
}
$stem=Join-Path $PSScriptRoot 'PQC_Hardware_File_Vault'
[IO.File]::WriteAllBytes("$stem.png",(New-VaultImage 1536))
$sizes=16,20,24,32,40,48,64,96,128,256
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$stem.ico"))
try {
 $writer.Write([int]65536);$writer.Write([int16]$sizes.Count)
 $offset=6+16*$sizes.Count
 $images=@{}
 foreach($n in $sizes){
  $images[$n]=New-VaultImage $n
  $writer.Write([int](($n%256)*257));$writer.Write([int16]1);$writer.Write([int16]32)
  $writer.Write([int]$images[$n].Length);$writer.Write([int]$offset);$offset+=$images[$n].Length
 }
 foreach($n in $sizes){$writer.Write([byte[]]$images[$n])}
} finally {$writer.Dispose()}
