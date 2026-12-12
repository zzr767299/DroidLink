# Render the editable WPF drawing to a multi-resolution Windows icon.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\DroidLink.App\Assets'
$image = [Windows.Markup.XamlReader]::Parse((Get-Content -LiteralPath (Join-Path $assets 'DroidLink.xaml') -Raw))
$sizes = @(16,20,24,32,40,48,64,96,128,256)
$offset = 6 + $sizes.Count * 16
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$images = [Collections.Generic.List[byte[]]]::new()
foreach ($size in $sizes) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $drawing = $visual.RenderOpen()
    $drawing.DrawImage($image, [Windows.Rect]::new(0,0,$size,$size))
    $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = [IO.MemoryStream]::new()
    $encoder.Save($buffer)
    $images.Add($buffer.ToArray())
    $writer.Write([byte]($size % 256))
    $writer.Write([byte]($size % 256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([int]$buffer.Length)
    $writer.Write([int]$offset)
    $offset += $buffer.Length
    $buffer.Dispose()
}
foreach ($bytes in $images) { $writer.Write($bytes) }
[IO.File]::WriteAllBytes((Join-Path $assets 'DroidLink.ico'), $stream.ToArray())
$writer.Dispose()
$stream.Dispose()
