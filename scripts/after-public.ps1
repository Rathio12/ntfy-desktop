# Run once, after the repository has been made public (needs the GitHub CLI, signed in as the owner).
# Turns on branch protection, GitHub Pages and private vulnerability reporting.
$ErrorActionPreference = 'Stop'
$repo = 'Rathio12/ntfy-desktop'

function Invoke-Api($method, $path, $body) {
    if ($body) { $body | ConvertTo-Json -Depth 6 | gh api --method $method "repos/$repo/$path" --input - | Out-Null }
    else { gh api --method $method "repos/$repo/$path" | Out-Null }
    if ($LASTEXITCODE -ne 0) { throw "GitHub refused: $method $path" }
}

if ((gh repo view $repo --json visibility --jq .visibility) -ne 'PUBLIC') {
    throw 'The repository is still private. Make it public first.'
}

# main only accepts commits whose builds have passed, which means they went through dev.
# No force pushes or deletion, for the owner too.
Invoke-Api PUT 'branches/main/protection' @{
    required_status_checks        = @{ strict = $false; contexts = @('windows', 'macos (osx-arm64)', 'macos (osx-x64)') }
    enforce_admins                = $true
    required_pull_request_reviews = $null
    restrictions                  = $null
    allow_force_pushes            = $false
    allow_deletions               = $false
}
Invoke-Api PUT 'branches/dev/protection' @{
    required_status_checks        = $null
    enforce_admins                = $true
    required_pull_request_reviews = $null
    restrictions                  = $null
    allow_force_pushes            = $false
    allow_deletions               = $false
}
Invoke-Api PUT 'private-vulnerability-reporting'

gh api "repos/$repo/pages" *> $null
if ($LASTEXITCODE -ne 0) { Invoke-Api POST 'pages' @{ build_type = 'workflow' } }
gh workflow run pages.yml --repo $repo --ref main
gh repo edit $repo --homepage 'https://rathio12.github.io/ntfy-desktop/'

Write-Host 'Done: branches protected, vulnerability reporting on, website deploying.'
