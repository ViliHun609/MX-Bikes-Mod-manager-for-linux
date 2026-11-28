# Third-Party Notices

This project uses the following third-party software and artwork.

## Runtime libraries

- **Avalonia UI** — MIT License — https://avaloniaui.net/
- **CommunityToolkit.Mvvm** — MIT License — https://github.com/CommunityToolkit/dotnet
- **SharpCompress** — MIT License — https://github.com/adamhathcock/sharpcompress
- **.NET** — MIT License — https://dotnet.microsoft.com/

## Icons

- **Bootstrap Icons 1.11.3** — MIT License — https://icons.getbootstrap.com/
- **Phosphor Icons** — MIT License — https://phosphoricons.com/
- **Font Awesome Free** — icons licensed under CC BY 4.0 — https://fontawesome.com/license/free
- **Custom dirt-bike silhouette** — created for this project from the user-supplied reference image.

The icon path data is embedded in
`src/MXBikesModManager/Services/AppIcons.cs`.

## Optional third-party plugins (downloaded at runtime)

The manager can download and install the following plugin **on the user's request**. It
is not bundled with the application:

- **MXBMRP3** — MIT License — © 2025–2026 thomas4f — https://github.com/thomas4f/mxbmrp3
  and https://mxb-mods.com/mxbmrp3/
  Downloaded from `https://github.com/thomas4f/mxbmrp3/releases/latest/download/mxbmrp3.zip`
  (or a user-supplied copy of the same archive). The archive contains its own `LICENSE`
  and `THIRD_PARTY_LICENSES.md`, which are not modified; the manager only copies
  `mxbmrp3.dlo` and `mxbmrp3_data/` into the game's `plugins/` folder.

## Test-only dependencies

The test project uses xUnit and the .NET test SDK. These packages are not part of
the distributed application.
