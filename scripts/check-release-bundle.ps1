param(
    [Parameter(Mandatory = $true)]
    [string] $Directory
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Directory).Path
if (-not (Test-Path -LiteralPath (Join-Path $root 'wwwroot/index.html'))) {
    throw 'The published frontend entry is missing.'
}

$violations = @()
foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -File) {
    $relative = [IO.Path]::GetRelativePath($root, $file.FullName)
    if ($relative -match '(^|[\\/])(artifacts|bin|obj|node_modules)([\\/]|$)' -or
        $file.Name -match '(?i)(^\.env|\.pdb$|\.map$|\.sql$|\.dump$|\.backup$|\.bak$|\.db$|\.sqlite|\.pem$|\.key$|\.pfx$|secrets|appsettings\.Development\.json$)') {
        $violations += "$relative : unexpected file"
        continue
    }

    $content = $null
    if ($file.Extension -in @('.json', '.config', '.html', '.js', '.css', '.txt')) {
        $content = [IO.File]::ReadAllText($file.FullName)
    } elseif ($file.Name -in @('SprintBoard.Api.dll', 'SprintBoard.Api.exe')) {
        $bytes = [IO.File]::ReadAllBytes($file.FullName)
        $content = [Text.Encoding]::UTF8.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes)
    }
    if ($content -and $content -match '(?i)[a-z]:[\\/]+(Users|Documents and Settings)[\\/]+|/(home|Users)/[^/\s]+/') {
        $violations += "$relative : absolute user path"
    }
    if ($content -and $content -match '(?i)-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----|(Host|Server|Database|Username|Port)\s*=[^;\r\n]+;\s*(Password|Pwd)\s*=\s*[^;\s"''`<>]+') {
        $violations += "$relative : possible credential"
    }
}

if ($violations.Count -gt 0) {
    $violations | ForEach-Object { Write-Error -Message $_ -ErrorAction Continue }
    exit 1
}
Write-Output 'Release bundle checks passed.'
