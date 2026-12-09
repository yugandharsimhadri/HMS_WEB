# Copy to dev\dev.local.ps1 (git-ignored) only if appsettings.Local.json does not
# already hold your local PostgreSQL login. Server only - no database name.
$DevPgServer = 'Host=localhost;Port=5432;Username=your_role;Password=your_password'

# Optional: extra secret fragments Commit-Push.ps1 must refuse to commit, one regex
# each (case-sensitive) - e.g. the start of a production password or JWT key.
$SecretPatterns = @()
