param(
    [switch]$Escape,   # force unicode-escape chinese before compiling
    [switch]$KeepTemp
)

$ErrorActionPreference = 'Stop'
$root   = $PSScriptRoot
$srcDir = Join-Path $root 'src'
$outDir = Join-Path $root 'dist'
$outExe = Join-Path $outDir 'MemoryGuard.exe'

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Xml

$refs = @(
    'System.dll'
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Windows.Forms.dll'
    'System.Xml.dll'
    'mscorlib.dll'
)

$files = Get-ChildItem $srcDir -Filter '*.cs' | Sort-Object Name
if ($files.Count -eq 0) { Write-Output 'FAIL: no .cs files'; exit 1 }

$parts = @()
$usings = New-Object System.Collections.Generic.List[string]
$rxUsing = [regex]'(?m)^[ \t]*using\s+[A-Za-z][A-Za-z0-9_.]*\s*;[ \t]*\r?\n'

foreach ($f in $files) {
    $text = Get-Content -Raw -Encoding UTF8 $f.FullName
    foreach ($m in $rxUsing.Matches($text)) {
        $u = $m.Value.Trim()
        if (-not $usings.Contains($u)) { $usings.Add($u) }
    }
    $parts += $rxUsing.Replace($text, '')
}

# all using directives must precede any namespace block
$code = ($usings -join "`r`n") + "`r`n" + ($parts -join "`r`n")

# Add-Type writes a BOM-less temp file; csc then reads it as ANSI and garbles
# non-ASCII literals. Escape every non-ASCII char to \uXXXX to bypass encoding.
if ($Escape) {
    $sb = New-Object System.Text.StringBuilder
    foreach ($ch in $code.ToCharArray()) {
        if ([int]$ch -gt 127) {
            [void]$sb.Append('\u' + ([int]$ch).ToString('x4'))
        } else {
            [void]$sb.Append($ch)
        }
    }
    $code = $sb.ToString()
}

if (Test-Path $outExe) { Remove-Item $outExe -Force }

Write-Output ("files={0} usings={1} codeLen={2}" -f $files.Count, $usings.Count, $code.Length)

try {
    Add-Type -TypeDefinition $code -OutputAssembly $outExe -OutputType WindowsApplication -ReferencedAssemblies $refs
}
catch {
    Write-Output 'BUILD FAILED'
    Write-Output $_.Exception.Message
    if ($_.Exception.InnerException) { Write-Output $_.Exception.InnerException.Message }
    exit 1
}

if (Test-Path $outExe) {
    $fi = Get-Item $outExe
    Write-Output ('OK  ' + $fi.Name + '  ' + [math]::Round($fi.Length / 1KB, 1) + ' KB')
    Write-Output ('    ' + $fi.FullName)
}
else {
    Write-Output 'FAIL: output not found'
    exit 1
}
