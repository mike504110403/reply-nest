& "$PSScriptRoot\build.cmd"
if ($LASTEXITCODE) { throw 'Build failed' }
