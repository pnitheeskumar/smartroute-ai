[Environment]::SetEnvironmentVariable("JAVA_HOME", "C:\Program Files\Android\Android Studio2\jbr", "User")
$p = [Environment]::GetEnvironmentVariable("PATH", "User")
if ($p -notlike "*Android Studio2\jbr\bin*") {
    [Environment]::SetEnvironmentVariable("PATH", "$p;C:\Program Files\Android\Android Studio2\jbr\bin", "User")
}
Write-Host "JAVA_HOME configured successfully to C:\Program Files\Android\Android Studio2\jbr"
