# Builds dist\ : PasteScreenshot.exe, Assets\*.png, PasteScreenshot.msix (identity-only package), uninstall.ps1
# Needs nothing but Windows: it uses the C# compiler that ships with the .NET Framework.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$obj  = Join-Path $root 'obj'
New-Item -ItemType Directory -Force "$dist\Assets", $obj | Out-Null

# ---------- Icon artwork ----------
function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    # rounded blue square
    $m = $s * 0.04; $w = $s - 2 * $m; $d = $s * 0.36
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $d, $d, 180, 90)
    $path.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90)
    $path.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s),
        ([System.Drawing.Color]::FromArgb(255, 72, 160, 255)), ([System.Drawing.Color]::FromArgb(255, 24, 90, 210))
    $g.FillPath($bg, $path)

    # white picture frame with sky, mountain and sun
    $fx = $s * 0.2; $fy = $s * 0.25; $fw = $s * 0.6; $fh = $s * 0.5
    $g.FillRectangle([System.Drawing.Brushes]::White, [single]$fx, [single]$fy, [single]$fw, [single]$fh)
    $in = [Math]::Max(1.0, $s * 0.05)
    $sky = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 214, 233, 255))
    $g.FillRectangle($sky, [single]($fx + $in), [single]($fy + $in), [single]($fw - 2 * $in), [single]($fh - 2 * $in))
    $mt = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 90, 210))
    $bottom = $fy + $fh - $in
    $pts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ($fx + $in), $bottom),
        (New-Object System.Drawing.PointF ($fx + $fw * 0.38), ($fy + $fh * 0.38)),
        (New-Object System.Drawing.PointF ($fx + $fw * 0.62), ($fy + $fh * 0.68)),
        (New-Object System.Drawing.PointF ($fx + $fw * 0.76), ($fy + $fh * 0.52)),
        (New-Object System.Drawing.PointF ($fx + $fw - $in), $bottom))
    $g.FillPolygon($mt, $pts)
    $sun = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 190, 0))
    $sr = $fw * 0.17
    $g.FillEllipse($sun, [single]($fx + $fw * 0.66), [single]($fy + $fh * 0.16), [single]$sr, [single]$sr)
    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

# .ico made of PNG images
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($sz in $sizes) { ,(Get-PngBytes (New-IconBitmap $sz)) }
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ico
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes("$obj\PasteScreenshot.ico", $ico.ToArray())

# package logos
@{ 'StoreLogo.png' = 50; 'Square44x44Logo.png' = 44; 'Square150x150Logo.png' = 150 }.GetEnumerator() | ForEach-Object {
    [System.IO.File]::WriteAllBytes("$dist\Assets\$($_.Key)", (Get-PngBytes (New-IconBitmap $_.Value)))
}

# ---------- Compile ----------
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /optimize+ /win32icon:"$obj\PasteScreenshot.ico" /out:"$dist\PasteScreenshot.exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.CSharp.dll "$root\src\PasteScreenshot.cs"
if ($LASTEXITCODE -ne 0) { throw "Compile failed" }

# ---------- Identity-only package (.msix = zip with manifest + block map + content types) ----------
Add-Type -TypeDefinition @'
using System; using System.IO; using System.Text; using System.Collections.Generic; using System.Security.Cryptography;
public static class MsixPacker {
    static uint[] crcTable;
    static uint Crc32(byte[] d) {
        if (crcTable == null) { crcTable = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; crcTable[n] = c; } }
        uint crc = 0xFFFFFFFF; foreach (byte b in d) crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8); return crc ^ 0xFFFFFFFF;
    }
    public static void Pack(string manifestPath, string outPath) {
        byte[] manifest = File.ReadAllBytes(manifestPath);
        const string mName = "AppxManifest.xml";
        var bm = new StringBuilder();
        bm.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\r\n");
        bm.Append("<BlockMap xmlns=\"http://schemas.microsoft.com/appx/2010/blockmap\" HashMethod=\"http://www.w3.org/2001/04/xmlenc#sha256\">");
        bm.AppendFormat("<File Name=\"{0}\" Size=\"{1}\" LfhSize=\"{2}\">", mName, manifest.Length, 30 + mName.Length);
        using (var sha = SHA256.Create())
            for (int off = 0; off < manifest.Length; off += 65536)
                bm.AppendFormat("<Block Hash=\"{0}\"/>", Convert.ToBase64String(sha.ComputeHash(manifest, off, Math.Min(65536, manifest.Length - off))));
        bm.Append("</File></BlockMap>");
        string ct = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/AppxManifest.xml\" ContentType=\"application/vnd.ms-appx.manifest+xml\"/>" +
            "<Override PartName=\"/AppxBlockMap.xml\" ContentType=\"application/vnd.ms-appx.blockmap+xml\"/></Types>";
        var files = new List<KeyValuePair<string, byte[]>> {
            new KeyValuePair<string, byte[]>(mName, manifest),
            new KeyValuePair<string, byte[]>("AppxBlockMap.xml", new UTF8Encoding(false).GetBytes(bm.ToString())),
            new KeyValuePair<string, byte[]>("[Content_Types].xml", new UTF8Encoding(false).GetBytes(ct)) };
        using (var fs = File.Create(outPath)) using (var w = new BinaryWriter(fs)) {
            var offsets = new List<uint>(); var crcs = new List<uint>();
            const ushort time = 0, date = 0x5A21; // 2025-01-01
            foreach (var f in files) {
                offsets.Add((uint)fs.Position); uint crc = Crc32(f.Value); crcs.Add(crc);
                byte[] n = Encoding.ASCII.GetBytes(f.Key);
                w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write(time); w.Write(date);
                w.Write(crc); w.Write((uint)f.Value.Length); w.Write((uint)f.Value.Length); w.Write((ushort)n.Length); w.Write((ushort)0);
                w.Write(n); w.Write(f.Value);
            }
            uint cdStart = (uint)fs.Position;
            for (int i = 0; i < files.Count; i++) {
                byte[] n = Encoding.ASCII.GetBytes(files[i].Key);
                w.Write(0x02014b50u); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write(time); w.Write(date);
                w.Write(crcs[i]); w.Write((uint)files[i].Value.Length); w.Write((uint)files[i].Value.Length); w.Write((ushort)n.Length);
                w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write(0u); w.Write(offsets[i]); w.Write(n);
            }
            uint cdSize = (uint)fs.Position - cdStart;
            w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)files.Count); w.Write((ushort)files.Count);
            w.Write(cdSize); w.Write(cdStart); w.Write((ushort)0);
        }
    }
}
'@
[MsixPacker]::Pack("$root\src\AppxManifest.xml", "$dist\PasteScreenshot.msix")
Copy-Item "$root\uninstall.ps1" $dist -Force
Get-ChildItem $dist -Recurse -File | Select-Object @{n='File';e={$_.FullName.Substring($dist.Length + 1)}}, Length

