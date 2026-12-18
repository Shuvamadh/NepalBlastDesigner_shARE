# Third-party notices

TUNDRA's blast simulation solver is TUNDRA's own code, written from published methods (see
`docs/SIMULATION_NATIVE.md`). It uses one third-party program, the mesh generator Gmsh. Gmsh is an **unmodified**
upstream build. TUNDRA starts it as a **separate program** (child process) and exchanges data with it only
through files and command-line arguments; it never links against it. It keeps its own licence; TUNDRA's licence
does not apply to it.

- **Gmsh** is shipped with TUNDRA in `tools/gmsh`.

The full licence text is in the `licenses` folder next to this file. Corresponding source code of the bundled
program is in `tools/sources` in the install folder (and at the upstream URL below).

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
against the SHA-256 values in `scripts/sim-tools.lock`.

## Using another copy

TUNDRA uses the bundled copy first. To use your own build of Gmsh, pick its executable in the simulation tab
(Details > Tools). The bundled file may be replaced by any compatible version.
