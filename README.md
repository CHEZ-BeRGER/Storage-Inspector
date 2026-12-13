# Storage Inspector

Storage Inspector lists large files and smaller executables when their running
process uses at least 5% CPU or 1 GB of working set. It includes a Windows
desktop app and a Linux terminal edition.

## Windows desktop app

Requires the .NET 8 SDK to build and Windows to run.

```powershell
dotnet run
```

Leave the folder field blank to scan ready fixed drives, or choose a folder
with **Browse**. Double-click a file in the results to select it in File
Explorer. Full-drive scans can take a while; inaccessible entries and
directory links are skipped. Use **Min size** to choose a file threshold in
MB, GB, or TB; **Top files** limits the number of matching files. Smaller
executables may also be added when their running process uses high CPU or
memory. Use **Cancel** to stop a scan.

Publish as a self-contained, single-file Windows executable:

```powershell
dotnet publish .\StorageInspector.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:AssemblyName=StorageInspector-Windows-x64
```

The executable is created at
`bin\Release\net8.0-windows\win-x64\publish\StorageInspector-Windows-x64.exe`.
Optional launch arguments include `--root "C:\Users\YourName\Downloads" --top 30`.

For 32-bit Windows, publish with `-r win-x86` and
`-p:AssemblyName=StorageInspector-Windows-x86`. This creates
`StorageInspector-Windows-x86.exe` in the matching `win-x86\publish` folder.

## Linux terminal app and Debian package

Build the `.deb` on Debian or Ubuntu with the .NET 8 SDK and `dpkg-deb`
installed:

```bash
chmod +x linux/build-deb.sh
./linux/build-deb.sh
```

The x64 package is written to `linux/artifacts/StorageInspector-Linux-x64.deb`.
For 64-bit ARM, use:

```bash
./linux/build-deb.sh linux-arm64
```

The ARM package is named `StorageInspector-Linux-arm64.deb`.

To build and install in one step, use the installer script from the project
folder:

```bash
bash linux/install.sh
```

It requires the .NET 8 SDK, `dpkg-deb`, and a Debian- or Ubuntu-based system.
For ARM64, run `bash linux/install.sh linux-arm64`.

Install and run:

```bash
sudo apt install ./linux/artifacts/StorageInspector-Linux-x64.deb
storage-inspector
storage-inspector --root /var/log --top 30
storage-inspector --min-size 500MB
```

The Linux version is a terminal app and defaults to scanning your home
directory. Specify a folder or mounted drive with `--root`. Use `--min-size`
with a whole number followed by `MB`, `GB`, or `TB` to change the file-size
threshold; it defaults to 1 GB. Press Ctrl+C to cancel. The Linux app shares
the Windows scanner's process thresholds, samples CPU over one second, and
reports current process working set.

File enumeration uses a single metadata pass per entry. Directory links and
inaccessible entries are skipped; small executables belonging to
resource-heavy processes may appear even if they are outside the selected
folder.
