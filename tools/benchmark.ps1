param([Parameter(Mandatory=$true)][string]$Baseline,[Parameter(Mandatory=$true)][string]$Candidate,[int]$Rounds=3)
$ErrorActionPreference='Stop'
$previous=@{}
foreach($name in 'DUALPANE_TEST_TIMING','DUALPANE_STATE','DUALPANE_SHORTCUTS','DUALPANE_TRACE'){
    $previous[$name]=[Environment]::GetEnvironmentVariable($name)
}
$root=Join-Path ([IO.Path]::GetTempPath()) ('OrclFX-bench-'+[guid]::NewGuid().ToString('N'))
$folder=Join-Path $root 'Files'
[void][IO.Directory]::CreateDirectory($folder)
try {
    for ($i=0;$i -lt 10000;$i++) { [IO.File]::WriteAllText((Join-Path $folder "$i.txt"),'') }
    $env:DUALPANE_TEST_TIMING='1'
    $env:DUALPANE_SHORTCUTS=Join-Path $root 'shortcuts.txt'
    for ($r=0;$r -lt $Rounds;$r++) {
        $apps=@($Baseline,$Candidate)
        if ($r % 2) { [array]::Reverse($apps) }
        foreach ($app in $apps) {
            $id=[guid]::NewGuid().ToString('N')
            $env:DUALPANE_TRACE=Join-Path $root "$id.log"
            $env:DUALPANE_STATE=Join-Path $root "$id.txt"
            @("window=0,0,1580,750","panes=4","treepane=0","preview=0","shortcuts=0","pane0.tab=U|$folder","pane1.tab=U|$root","pane2.tab=U|$root","pane3.tab=U|$root") | Set-Content $env:DUALPANE_STATE -Encoding UTF8
            $sw=[Diagnostics.Stopwatch]::StartNew()
            $p=Start-Process $app -ArgumentList '--portable' -PassThru -WindowStyle Hidden
            try {
                if(!$p.WaitForInputIdle(15000)){throw 'Startup timeout'}
                $startup=$sw.ElapsedMilliseconds
                do {
                    Start-Sleep -Milliseconds 100
                    if($p.HasExited){throw "Early exit: $app"}
                    $loaded=(Test-Path $env:DUALPANE_TRACE) -and (Select-String -Quiet -Path $env:DUALPANE_TRACE -Pattern 'items: 10000$')
                } until ($loaded -or $sw.Elapsed.TotalSeconds -gt 25)
                $elapsed=$sw.ElapsedMilliseconds
                Start-Sleep -Seconds 1
                $p.Refresh()
                [PSCustomObject]@{App=(Get-Item $app).VersionInfo.FileVersion;Round=$r+1;IdleMs=$startup;Loaded=$loaded;FilesMs=$elapsed;WorkingMiB=[Math]::Round($p.WorkingSet64/1MB,1)} | ConvertTo-Json -Compress
                if (!$loaded) {Get-Content $env:DUALPANE_TRACE -Tail 4; throw 'Folder not loaded'}
            } finally { if(!$p.HasExited){$p.Kill();$p.WaitForExit()} }
        }
    }
} finally {
    foreach($name in $previous.Keys){[Environment]::SetEnvironmentVariable($name,$previous[$name])}
    if ((Split-Path $root -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and (Split-Path $root -Leaf) -match '^OrclFX-bench-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
