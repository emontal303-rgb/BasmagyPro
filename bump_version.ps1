$ErrorActionPreference = "Stop"

$csprojPath = Join-Path $PSScriptRoot "src\BasmagyPro.Desktop\BasmagyPro.Desktop.csproj"
$issPath = Join-Path $PSScriptRoot "installer\BasmagyPro.iss"

$content = [System.IO.File]::ReadAllText($csprojPath, [System.Text.Encoding]::UTF8)
if ($content -match '<Version>(\d+)\.(\d+)\.(\d+)</Version>') {
    $major = [int]$Matches[1]
    $minor = [int]$Matches[2]
    $patch = [int]$Matches[3] + 1
} else {
    $major = 1; $minor = 0; $patch = 1
}

$newVer = "$major.$minor.$patch"
$newAsmVer = "$newVer.0"

$content = [regex]::Replace($content, '<Version>[^<]+</Version>', "<Version>$newVer</Version>")
$content = [regex]::Replace($content, '<AssemblyVersion>[^<]+</AssemblyVersion>', "<AssemblyVersion>$newAsmVer</AssemblyVersion>")
$content = [regex]::Replace($content, '<FileVersion>[^<]+</FileVersion>', "<FileVersion>$newAsmVer</FileVersion>")
[System.IO.File]::WriteAllText($csprojPath, $content, (New-Object System.Text.UTF8Encoding($false)))

if (Test-Path $issPath) {
    $iss = [System.IO.File]::ReadAllText($issPath, [System.Text.Encoding]::UTF8)
    $iss = [regex]::Replace($iss, 'AppVersion=.*', "AppVersion=$newVer")
    [System.IO.File]::WriteAllText($issPath, $iss, (New-Object System.Text.UTF8Encoding($false)))
}

Write-Host "Upgraded version to: $newVer" -ForegroundColor Green
