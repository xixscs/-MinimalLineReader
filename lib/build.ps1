$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$scriptDirName = Split-Path $scriptDir -Leaf
$projectRoot = if ($scriptDirName -ieq "lib") { Split-Path -Parent $scriptDir } else { $scriptDir }
$csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$iconPath = Join-Path $scriptDir "app.ico"
$sourceIconPath = Join-Path $scriptDir "Program.cs"
$manifestPath = Join-Path $scriptDir "app.manifest"
$programPath = Join-Path $scriptDir "Program.cs"
$outputPath = Join-Path $projectRoot "Reader.exe"

if (-not (Test-Path $csc)) {
    Write-Error "未找到 C# 编译器：$csc"
    exit 1
}

Add-Type -AssemblyName System.Drawing
$icon = [System.Drawing.Icon]::ExtractAssociatedIcon($sourceIconPath)

if ($null -ne $icon) {
    $fs = [System.IO.File]::Create($iconPath)
    try {
        $icon.Save($fs)
    }
    finally {
        $fs.Close()
        $icon.Dispose()
    }
}

if (Test-Path $iconPath) {
    & $csc /nologo /target:winexe /out:$outputPath /win32manifest:$manifestPath /win32icon:$iconPath /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.Xml.Linq.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll $programPath
}
else {
    & $csc /nologo /target:winexe /out:$outputPath /win32manifest:$manifestPath /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.Xml.Linq.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll $programPath
}

if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "已生成：$outputPath"
