# Regenerate the AOT-safe RenderSample image payload after editing the source PNG.
Add-Type -AssemblyName System.Drawing

$assetDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'Source/Samples/Render/RenderSampleCore/Assets'
$source = Join-Path $assetDirectory 'image-demo.png'
$destination = Join-Path $assetDirectory 'image-demo.rgba.zlib'
$bitmap = [System.Drawing.Bitmap]::new($source)
try {
    if ($bitmap.Width -ne 240 -or $bitmap.Height -ne 240) {
        throw 'Update RenderSampleImageResource dimensions when changing the image size.'
    }
    $pixels = [byte[]]::new($bitmap.Width * $bitmap.Height * 4)
    for ($y = 0; $y -lt $bitmap.Height; $y++) {
        for ($x = 0; $x -lt $bitmap.Width; $x++) {
            $color = $bitmap.GetPixel($x, $y)
            $index = ($y * $bitmap.Width + $x) * 4
            $pixels[$index] = $color.R
            $pixels[$index + 1] = $color.G
            $pixels[$index + 2] = $color.B
            $pixels[$index + 3] = $color.A
        }
    }
    $output = [System.IO.File]::Create($destination)
    try {
        $compressed = [System.IO.Compression.ZLibStream]::new($output, [System.IO.Compression.CompressionLevel]::Optimal, $true)
        try { $compressed.Write($pixels, 0, $pixels.Length) }
        finally { $compressed.Dispose() }
    }
    finally { $output.Dispose() }
}
finally { $bitmap.Dispose() }
