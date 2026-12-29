$ErrorActionPreference = 'Stop'
$rules = [ordered]@{
    'absolute user path' = '(?i)[a-z]:[\\/](Users|Documents and Settings)[\\/]|/(home|Users)/[^/\s]+/'
    'private key' = '-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----'
    'credential in connection string' = '(?i)(Host|Server|Database|Username|Port)\s*=[^;\r\n]+;\s*(Password|Pwd)\s*=\s*[^;\s"''`<>]+'
    'private workspace link' = 'https?://(www\.)?linear\.app/'
}
$files = & git ls-files --cached --others --exclude-standard
if ($LASTEXITCODE -ne 0) { throw 'Unable to list repository files.' }
$violations = @()
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
    if ([IO.Path]::GetExtension($file) -notin @('.cs', '.csproj', '.json', '.md', '.ps1', '.yml', '.yaml', '.ts', '.tsx', '.css', '.http', '.xml', '.slnx')) { continue }
    $content = Get-Content -LiteralPath $file -Raw
    foreach ($rule in $rules.GetEnumerator()) {
        if ($content -match $rule.Value) { $violations += "$file : $($rule.Key)" }
    }
    foreach ($match in [regex]::Matches($content, '(?i)[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}')) {
        if ($match.Value -notmatch '(?i)\.(test|local|example)$') {
            $violations += "$file : non-example email address"
            break
        }
    }
}
if ($violations.Count -gt 0) {
    $violations | ForEach-Object { Write-Error -Message $_ -ErrorAction Continue }
    exit 1
}
Write-Output 'Public-content checks passed.'
