# Genera el icono del programa (logo B). Uso: powershell -STA -File icono.ps1 <salida.ico> <lamina.png>
param($ico,$lamina)
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$ns='xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"'
$carpeta='<Path Fill="#2369BE" Data="M8,60 A26,26 0 0 1 34,34 L90,34 A22,22 0 0 1 107,42 L121,58 L222,58 A26,26 0 0 1 248,84 L248,130 L8,130 Z"/><Rectangle Canvas.Left="8" Canvas.Top="80" Width="240" Height="148" RadiusX="26" RadiusY="26" Fill="#2F86EB"/>'
function Flechas($g){"<Path Stroke='White' StrokeThickness='$g' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M62,130 L190,130 M162,103 L190,130'/><Path Stroke='#E0C4FA' StrokeThickness='$g' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M194,180 L66,180 M94,207 L66,180'/>"}
function Png($x,$w,$h){
  $e=[Windows.Markup.XamlReader]::Parse($x);$e.Measure([Windows.Size]::new($w,$h));$e.Arrange([Windows.Rect]::new(0,0,$w,$h));$e.UpdateLayout()
  $b=[Windows.Media.Imaging.RenderTargetBitmap]::new($w,$h,96,96,[Windows.Media.PixelFormats]::Pbgra32);$b.Render($e)
  $p=[Windows.Media.Imaging.PngBitmapEncoder]::new();$p.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b));$m=[IO.MemoryStream]::new();$p.Save($m);,$m.ToArray()}
$tam=16,20,24,32,48,64,128,256;$png=@()
foreach($t in $tam){$g=if($t -le 24){24}else{18};$png+=,(Png "<Viewbox $ns Width='$t' Height='$t'><Canvas Width='256' Height='256'>$carpeta$(Flechas $g)</Canvas></Viewbox>" $t $t)}
$s=[IO.MemoryStream]::new();$o=[IO.BinaryWriter]::new($s);$o.Write([uint16]0);$o.Write([uint16]1);$o.Write([uint16]$tam.Count);$pos=6+16*$tam.Count
for($i=0;$i -lt $tam.Count;$i++){$d=[byte]($tam[$i]%256);$o.Write($d);$o.Write($d);$o.Write([uint16]0);$o.Write([uint16]1);$o.Write([uint16]32);$o.Write([uint32]$png[$i].Length);$o.Write([uint32]$pos);$pos+=$png[$i].Length}
foreach($x in $png){$o.Write([byte[]]$x)};[IO.File]::WriteAllBytes($ico,$s.ToArray())
if($lamina){[IO.File]::WriteAllBytes($lamina,[byte[]]$png[-1])}
