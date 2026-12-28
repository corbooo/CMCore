# CMCore

<img src="desktop/Assets/CMLogo.png" width="100" alt="CMCore logo">

A multi-platform, local-network device management ecosystem for controlling
and monitoring a personal workstation and connected devices.

CMCore brings Windows, Android and Raspberry Pi applications together
without requiring a cloud backend.

## Applications

| Application | Platform | Technology |
|---|---|---|
| [CMCore Desktop](desktop/) | Windows | .NET, WPF |
| [CMCore Mobile](mobile/) | Android | .NET MAUI |
| [CMCore Hub](hub/) | Raspberry Pi | ASP.NET Core, Blazor |

## Features

- Device status and hardware monitoring
- Remote power management and Wake-on-LAN
- SSH terminal access
- Remote desktop viewing
- OpenBench media controls
- Samsung TV integration
- Raspberry Pi display and brightness controls
- On-demand device refresh and connection diagnostics

## Project structure

```text
CMCore/
  desktop/    Windows desktop application
  mobile/     Android companion application
  hub/        Raspberry Pi dashboard and deployment tools
```

Each application can be built, deployed and maintained independently.

## Getting started

Clone the repository:

```sh
git clone https://github.com/corbooo/CMCore.git
cd CMCore
```

Follow the application-specific documentation:

- [Desktop setup](desktop/README.md)
- [Mobile setup](mobile/README.md)
- [Hub setup](hub/README.md)

## Security and configuration

CMCore is intended for trusted local networks. Device connections use
configured credentials and verified host identities where applicable.

Private configuration files, SSH private keys, authentication tokens
and signing credentials must not be committed to the repository.

## Author

Developed by Corbin.

CMCore is an independent personal software and hardware integration project.