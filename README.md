# TUNDRA

TUNDRA is an offline Windows desktop application for drill-and-blast design of hydropower tunnels and shafts, focused on Nepal Himalayan geology.

This repository publishes the beta builds only. The source code is private.

## Download

Go to [Releases](../../releases) and download the newest **TUNDRA beta** (now beta 20):

- `TUNDRA-beta-N-setup.exe` installs for your user only (no admin rights) and adds TUNDRA to the Start menu.
- `TUNDRA-beta-N-win-x64.zip` needs no install: extract it and run `TUNDRA.exe`.

Windows 10/11, 64-bit. If SmartScreen warns, click More info > Run anyway.

## Third-party programs

The blast simulation is built in: it runs TUNDRA's own solver and needs no download. The mesher, Gmsh, is bundled unmodified and is started as a separate program. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [licenses](licenses). The Gmsh source code is attached to each release that includes Gmsh.

## Disclaimer

TUNDRA is decision-support software. Final blast design, approval and execution remain the responsibility of a qualified blasting engineer under the applicable statutory requirements.
