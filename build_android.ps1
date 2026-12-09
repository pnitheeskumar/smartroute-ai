$env:JAVA_HOME = "C:\Users\Ashima\.jdks\jbr-21.0.11"
$env:PATH = "$env:JAVA_HOME\bin;$env:PATH"
Set-Location "frontend/android"
.\gradlew.bat clean build
