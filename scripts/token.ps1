param([ValidateSet('User','Administrator')]$Role='User')
dotnet Lab/bin/Debug/net10.0/Lab.dll token $Role
if ($LASTEXITCODE) { throw 'Token generation failed' }
