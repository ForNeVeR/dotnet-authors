# SPDX-FileCopyrightText: 2025-2026 Friedrich von Never <friedrich@fornever.me>
#
# SPDX-License-Identifier: MIT

param (
    $NewVersion = '0.0.0',
    $RepoRoot = "$PSScriptRoot/.."
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Update-File($relativePath, [scriptblock] $transform) {
    $file = Resolve-Path "$RepoRoot/$relativePath"
    $oldContent = [IO.File]::ReadAllText($file)
    $newContent = & $transform $oldContent
    [IO.File]::WriteAllText($file, $newContent)
    Write-Output "Updated file `"$file`"."
}

Update-File 'scripts/Update-Version.ps1' {
    param($content)
    $content -replace "\`$NewVersion = '[\d.]*?'", "`$NewVersion = '$NewVersion'"
}
Update-File 'Directory.Build.props' {
    param($content)
    $content -replace '<Version>.*?</Version>', "<Version>$NewVersion</Version>"
}
Update-File 'action/action.yml' {
    param($content)
    $content -replace '(default:\s*")\d+\.\d+\.\d+(")', "`${1}$NewVersion`${2}"
}
Update-File 'README.md' {
    param($content)
    $content = $content -replace 'ForNeVeR/dotnet-authors/action@v\d+\.\d+\.\d+', "ForNeVeR/dotnet-authors/action@v$NewVersion"
    $content -replace '(\|\s*`version`\s*\|.*?\|\s*)`\d+\.\d+\.\d+`', "`${1}``$NewVersion``"
}
