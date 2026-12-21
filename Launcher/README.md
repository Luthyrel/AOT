# Attack on Titan: Shiganshina Launcher

Windows x64 launcher for installing and updating the game from public GitHub Releases.

## Publishing a game update

1. Build the Windows x86_64 player from Unity.
2. Zip the build output so the archive contains the game executable, its \`*_Data\` folder, UnityPlayer.dll and all required files.
3. In the public \`Luthyrel/AOT\` repository, create a GitHub Release with a tag such as \`game-v0.1.0\`.
4. Upload the archive with the exact asset name \`Game-Windows.zip\`.
5. Publish the release. Installed launchers discover it automatically.

Use a new, higher tag for every update. Do not reuse a tag.

## Building the launcher

Install the .NET 8 SDK on Windows, then run from this folder:

\`\`\`powershell
dotnet publish .\\Launcher.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true
\`\`\`

The executable is created under \`bin\\Release\\net8.0-windows\\win-x64\\publish\\ShiganshinaLauncher.exe\`.

The launcher installs by default under the user's LocalAppData folder. Unity PlayerPrefs and Unity persistent data are outside the game install folder and are not removed by normal updates. A local \`UserData\` folder, if present, is also copied forward.

The repository and its GitHub Releases must remain public so players can download updates without signing in. The launcher currently updates the game, not itself.

## Downloading the first launcher

After the initial successful main-branch build, GitHub Actions automatically publishes the launcher at:

`https://github.com/Luthyrel/AOT/releases/download/launcher-v0.1.0/ShiganshinaLauncher.exe`

Share this link for the initial launcher download. Game updates are then delivered through releases tagged `game-v*`.
