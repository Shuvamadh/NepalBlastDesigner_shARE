# Third-party notices

The blast simulation uses two third-party programs. Both are **unmodified** upstream builds. TUNDRA starts
them as **separate programs** (child processes) and exchanges data with them only through files and
command-line arguments; it never links against them. Each keeps its own licence; TUNDRA's licence does not
apply to them.

- **Gmsh** is shipped with TUNDRA in `tools/gmsh`.
- **OpenCourant** is **not** shipped in the public beta. Its Windows package contains Siemens' closed
  `hm_reader` library, whose licence (`licenses/hm_reader_license.txt` in that package) grants use only.
  *Install OpenCourant* (Blast simulation > Details > Tools) downloads the exact package below from the
  OpenCourant GitHub release into `%LOCALAPPDATA%\OpenCourant` after you agree, and checks its SHA-256.

The full licence texts are in the `licenses` folder next to this file. Corresponding source code of the bundled
programs is in `tools/sources` in the install folder (and at the upstream URLs below).

## OpenCourant

| | |
|---|---|
| Purpose | Explicit finite-element solver (Starter, Engine, `anim_to_vtk`) |
| Version | Release `latest-20261011`, source commit `cb760c206e346eff12161a2268b134ef9d48a4ef` |
| Licence | GNU Affero General Public License v3 or later (AGPL-3.0-or-later). Text: `licenses/AGPL-3.0_OpenCourant_LICENSE.md` |
| Copyright | Siemens (and, in older files, Altair Engineering Inc.); OpenCourant contributors. See `tools/opencourant/COPYRIGHT.md` |
| Upstream | https://github.com/OpenCourant/opencourant |
| Binary package | https://github.com/OpenCourant/opencourant/releases/download/latest-20261011/OpenCourant_win64.zip (SHA-256 `6d0ea8b43b68aa12f0a2787b339384a554978cbb65a5d3dbaf1e40598f02e7e6`) |
| Corresponding source | https://github.com/OpenCourant/opencourant/archive/cb760c206e346eff12161a2268b134ef9d48a4ef.zip; copy in `tools/sources/opencourant-cb760c206e346eff12161a2268b134ef9d48a4ef-source.zip` |
| Installed at | `%LOCALAPPDATA%\OpenCourant` (by *Install OpenCourant*), or `tools/opencourant` in a build made with the full `fetch_sim_tools.ps1` |

In a full build, only the files the solver needs are included (the three executables, `hm_cfg_files`, the runtime DLLs
under `extlib` and the licence files); nothing was changed. The package also contains third-party
components with their own licences (Intel oneAPI runtime libraries, Boost, zlib, LAPACK, METIS, APR and
others); their notices are in `tools/opencourant/licenses` and `tools/opencourant/extlib/intelOneAPI_runtime/license`.

## Gmsh

| | |
|---|---|
| Purpose | Mesh generator, run as `gmsh -2` |
| Version | 4.15.2 (Windows 64-bit build) |
| Licence | GNU General Public License v2 or later with the Gmsh linking exception. Text: `licenses/GPL-2.0-or-later_Gmsh_LICENSE.txt` |
| Copyright | Christophe Geuzaine and Jean-Francois Remacle. See `tools/gmsh/CREDITS.txt` |
| Upstream | https://gmsh.info |
| Binary package | https://gmsh.info/bin/Windows/gmsh-4.15.2-Windows64.zip |
| Corresponding source | https://gmsh.info/src/gmsh-4.15.2-source.tgz; copy in `tools/sources/gmsh-4.15.2-source.tgz` |
| Installed at | `tools/gmsh` |

## Hash verification

The download scripts (`scripts/fetch_sim_tools.ps1`, `scripts/fetch_sim_tools.sh`) check every package
against the SHA-256 values in `scripts/sim-tools.lock`. `fetch_sim_tools.ps1 -GmshOnly` (used for the
public beta) fetches Gmsh and its source only.

## Using other copies

TUNDRA uses the bundled copies first. To use your own build of either program, set the
`OPENCOURANT_PATH` / `OPENCOURANT_ROOT` environment variable or pick the folders in the simulation tab.
The bundled files may be replaced by any compatible version.
