# Controls the running Clearlock Dev, also over SSH. Run it without a command for the list.
#   windows\scripts\debug-lock.ps1 lock | unlock | status | quit
#   windows\scripts\debug-lock.ps1 size tiny ; ... position topRight ; ... dim 0.5   (from the next lock on)
#   windows\scripts\debug-lock.ps1 agent-type "hello"       types like an agent, into the app in front
#   windows\scripts\debug-lock.ps1 snapshot C:\lock.bmp     the screen with the lock (agent-snapshot: as agents see it)
$exe = Join-Path (Split-Path $PSScriptRoot) 'build\Debug\Clearlock Dev.exe'
& $exe --debug @args | Write-Output
