$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dest=Join-Path ([IO.Path]::GetTempPath()) ('Korvi-checks-'+[guid]::NewGuid().ToString('N'))
$project=Join-Path $root 'desktop/Korvi.Manager.csproj'
dotnet build $project -c Debug --no-restore -p:SelfContained=true -p:UseSharedCompilation=false -v:q
if ($LASTEXITCODE) {throw 'Test build failed'}
New-Item -ItemType Directory -Path $dest | Out-Null
# Use only locally generated text fixtures. No game payload is used here.
$rar=Join-Path $env:ProgramFiles 'WinRAR/Rar.exe'
if((Test-Path -LiteralPath $rar) -and (Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'WinRAR/UnRAR.exe'))){
    $sample=Join-Path $dest 'sample'
    $base=Join-Path $sample 'game'
    $patch=Join-Path $sample 'repair'
    New-Item -ItemType Directory -Path (Join-Path $base 'Example/Data'),(Join-Path $patch 'Data') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $base 'Example/Data/replace.txt'),'original')
    [IO.File]::WriteAllText((Join-Path $base 'Example/keep.txt'),('safe test data'*2000))
    [IO.File]::WriteAllText((Join-Path $patch 'Data/replace.txt'),'repaired')
    [IO.File]::WriteAllText((Join-Path $patch 'Data/added.txt'),'added')
    Push-Location $base
    try{
        & $rar a -cfg- -inul -ma5 -m0 -v14k '-ponline-fix.me' -y '../Example.v1.0-OFME.rar' 'Example'
        if($LASTEXITCODE){throw 'Failed to generate the split RAR fixture'}
    }finally{Pop-Location}
    Push-Location $patch
    try{
        & $rar a -cfg- -inul -ma5 '-hponline-fix.me' -y '../Example_Fix_Repair_Steam_Generic.rar' 'Data'
        if($LASTEXITCODE){throw 'Failed to generate the encrypted repair fixture'}
    }finally{Pop-Location}
}else{Write-Warning 'RAR fixture skipped. WinRAR is unavailable.'}
node (Join-Path $root 'tests/fixtures/article-handoff.mjs') (Join-Path $dest 'handoff.json')
if ($LASTEXITCODE) {throw 'Failed to generate article handoff'}
$exe=Join-Path $root 'desktop/bin/Debug/net10.0-windows/win-x64/Korvi.Manager.exe'
node (Join-Path $root 'tests/fixtures/browser-manager.mjs') $exe $dest
if ($LASTEXITCODE) {throw "Browser-to-Manager test failed at $dest"}
$process=Start-Process -FilePath $exe -ArgumentList '--test',('"' + $dest + '"') -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(180000)) {throw "Test timed out at $dest"}
Get-Content -LiteralPath (Join-Path $dest 'report.txt')
if($process.ExitCode -ne 0){throw "Tests failed at $dest"}
$process=Start-Process -FilePath $exe -ArgumentList '--visual',('"' + $dest + '"') -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(30000)) {throw "Window tests timed out at $dest"}
Get-Content -LiteralPath (Join-Path $dest 'visual.txt')
if($process.ExitCode -ne 0){throw "Window tests failed at $dest"}
Write-Output "Fixtures and report in $dest"
