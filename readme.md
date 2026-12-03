<div align="center">
  <img src="https://github.com/BladesawStudios/RESTBLCalculator/blob/main/src/RestblCalculator.Gui/Icons/icon.png?raw=true" width="300vh">

  <h1>RESTBL Calculator</h1>

  <p>Builds the resource size table a mod needs for *Tears of the Kingdom* (NS1), *Ocarina of Time* (NS2) or *Breath of the Wild*
  (NS1 & WiiU).</p>

  <a href="https://discord.gg/vwPnX2uB8s">
    <img src="https://img.shields.io/discord/1508590792149827745?style=for-the-badge&logoColor=5865F2&color=5865F2&labelColor=2A2C33&logo=discord&label=discord" alt="Discord"/>
  </a> &nbsp;
  <a href="https://github.com/BladesawStudios/RESTBLCalculator/releases/latest">
    <img src="https://img.shields.io/github/v/tag/BladesawStudios/RESTBLCalculator?style=for-the-badge&logoColor=ffffff&color=C71B42&labelColor=2A2C33&logo=github&label=Version" alt="Latest Release"/>
  </a> &nbsp;
  <a href="https://github.com/BladesawStudios/totk-vscode">
    <img src="https://img.shields.io/github/stars/BladesawStudios/RESTBLCalculator?style=for-the-badge&color=FFCB41&labelColor=2A2C33&logo=github" alt="Stars"/>

  </a> &nbsp;
  <a href="https://github.com/BladesawStudios/totk-vscode/releases">
    <img src="https://img.shields.io/github/downloads/BladesawStudios/RESTBLCalculator/total?style=for-the-badge&labelColor=2A2C33&color=31c059&logo=data:image/svg%2bxml;base64,PD94bWwgdmVyc2lvbj0iMS4wIiBlbmNvZGluZz0iaXNvLTg4NTktMSI/Pg0KPCEtLSBVcGxvYWRlZCB0bzogU1ZHIFJlcG8sIHd3dy5zdmdyZXBvLmNvbSwgR2VuZXJhdG9yOiBTVkcgUmVwbyBNaXhlciBUb29scyAtLT4NCjxzdmcgZmlsbD0iIzMxYzA1OSIgaGVpZ2h0PSI4MDBweCIgd2lkdGg9IjgwMHB4IiB2ZXJzaW9uPSIxLjEiIGlkPSJDYXBhXzEiIHhtbG5zPSJodHRwOi8vd3d3LnczLm9yZy8yMDAwL3N2ZyIgeG1sbnM6eGxpbms9Imh0dHA6Ly93d3cudzMub3JnLzE5OTkveGxpbmsiDQoJIHZpZXdCb3g9IjAgMCA0NzEuMiA0NzEuMiIgeG1sOnNwYWNlPSJwcmVzZXJ2ZSI+DQo8Zz4NCgk8Zz4NCgkJPHBhdGggZD0iTTQ1Ny43LDIzMC4xNWMtNy41LDAtMTMuNSw2LTEzLjUsMTMuNXYxMjIuOGMwLDMzLjQtMjcuMiw2MC41LTYwLjUsNjAuNUg4Ny41Yy0zMy40LDAtNjAuNS0yNy4yLTYwLjUtNjAuNXYtMTI0LjgNCgkJCWMwLTcuNS02LTEzLjUtMTMuNS0xMy41cy0xMy41LDYtMTMuNSwxMy41djEyNC44YzAsNDguMywzOS4zLDg3LjUsODcuNSw4Ny41aDI5Ni4yYzQ4LjMsMCw4Ny41LTM5LjMsODcuNS04Ny41di0xMjIuOA0KCQkJQzQ3MS4yLDIzNi4yNSw0NjUuMiwyMzAuMTUsNDU3LjcsMjMwLjE1eiIvPg0KCQk8cGF0aCBkPSJNMjI2LjEsMzQ2Ljc1YzIuNiwyLjYsNi4xLDQsOS41LDRzNi45LTEuMyw5LjUtNGw4NS44LTg1LjhjNS4zLTUuMyw1LjMtMTMuOCwwLTE5LjFjLTUuMy01LjMtMTMuOC01LjMtMTkuMSwwbC02Mi43LDYyLjgNCgkJCVYzMC43NWMwLTcuNS02LTEzLjUtMTMuNS0xMy41cy0xMy41LDYtMTMuNSwxMy41djI3My45bC02Mi44LTYyLjhjLTUuMy01LjMtMTMuOC01LjMtMTkuMSwwYy01LjMsNS4zLTUuMywxMy44LDAsMTkuMQ0KCQkJTDIyNi4xLDM0Ni43NXoiLz4NCgk8L2c+DQo8L2c+DQo8L3N2Zz4=&cache=1" alt="Downloads"/>
  </a>
</div>
<br />


## Build

```bash
git submodule update --init --recursive
dotnet build RestblCalculator.slnx -c Release
```

`dotnet run publish.cs` packages Windows, Linux and Mac builds into `publish/`.

## Licence

AGPL-3.0-or-later. See [license.md](license.md).

## Credits
[LordBubblesDev](https://github.com/LordBubblesDev) - [restbl](https://github.com/LordBubblesDev/restbl) - TotK Reverse Engineering, TotK Configurations\
[dt-12345](https://github.com/dt-12345) - TotK Reverse Engineering
