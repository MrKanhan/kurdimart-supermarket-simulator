<#
.SYNOPSIS
    Moves every Unity .asset file larger than 10 MB into Git LFS.

.DESCRIPTION
    .gitattributes cannot match files by size, so this script finds .asset
    files under Assets/ that are over the limit and adds an exact-path LFS
    rule for each one to .gitattributes. Run it from the project root before
    every commit:  .\Tools\Track-LargeAssets.ps1
#>
param(
    [int]$LimitMB = 10
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$attributes = Join-Path $root '.gitattributes'
$limitBytes = $LimitMB * 1MB

$existing = Get-Content $attributes -Raw
$added = 0

Get-ChildItem -Path (Join-Path $root 'Assets') -Recurse -Filter '*.asset' -File |
    Where-Object { $_.Length -gt $limitBytes } |
    ForEach-Object {
        $relative = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
        # Spaces in a path must be escaped as [[:space:]] in .gitattributes
        $pattern = $relative.Replace(' ', '[[:space:]]')
        if ($existing -notmatch [regex]::Escape($pattern)) {
            Add-Content -Path $attributes -Value "$pattern filter=lfs diff=lfs merge=lfs -text" -Encoding utf8
            Write-Host ("LFS-tracked: {0} ({1:N1} MB)" -f $relative, ($_.Length / 1MB))
            $added++
        }
    }

if ($added -eq 0) {
    Write-Host "No new .asset files over $LimitMB MB."
} else {
    Write-Host "Added $added rule(s). If a file was already committed without LFS, run: git add --renormalize ."
}
