$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$tag=git rev-parse HEAD
if (git status --porcelain) { throw 'Commit changes before building' }
$null=New-Item -ItemType Directory -Force .local
$log=".local/pipeline-$tag.log"
try {
    & {
        "Commit $tag at $([DateTime]::UtcNow.ToString('o'))"
        dotnet --version
        dotnet restore --locked-mode
        dotnet build --no-restore -m:1
        ./scripts/key.ps1
        dotnet Lab/bin/Debug/net10.0/Lab.dll local
        ./scripts/containers.ps1 $tag
        ./scripts/cluster.ps1 $tag
        'PASS pipeline'
    } 2>&1 | Tee-Object -FilePath $log
} catch {
    "FAILED pipeline at line $($_.InvocationInfo.ScriptLineNumber)" | Add-Content $log
    throw
}
