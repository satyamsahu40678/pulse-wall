.PHONY: package clean

# Create the self-contained PulseWall Windows x64 package.
package:
	powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1

clean:
	powershell -NoProfile -Command "if (Test-Path artifacts) { Remove-Item artifacts -Recurse -Force }"