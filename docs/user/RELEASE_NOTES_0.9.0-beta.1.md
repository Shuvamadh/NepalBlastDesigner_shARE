# RoundCAD 0.9.0-beta.1 - release notes

RoundCAD designs drill-and-blast rounds for tunnels: hole pattern, charging, firing order and the
drawing sheet. This is a beta for a small group of named engineers. Every design must be checked by a
qualified engineer before it is used on site.

## Design methods

- Two methods only: the **NTNU parallel cut** (NTNU 2A-05, Zare 2007) and the **Swedish V-cut**
  (Holmberg, Olofsson, Langefors). Every value in a design is traced to its source in the Method Trace,
  or labelled as an engineering approximation.
- The NTNU cut now follows 2A-05 sec. 3.2: first holes at the Table 3.1 distance, later holes at the
  Fig. 3.8 burden for the opening, with the expansion check. It reproduces the book's worked cut.
- NTNU contour spacing follows the tables by face area. The 0.7 m smooth-blasting cap applies only when
  you choose contour quality "contour blasting". Drilling skill and contour quality are inputs in
  Drilling and Cut Details.
- NTNU pull is 90 % of the drilled length for 48 mm holes and 96 % for 64 mm (2A-05 sec. 3.33).
- Hole counts match the published NTNU examples. Specific charge can still be under the NTNU band on
  some faces; the design then shows warning W106. See KNOWN_ISSUES.md.

## Library and data

- The product, rock, rig and detonator libraries ship as versioned data with a checked manifest.
  The library version is shown in About and on every output.
- Products you add are kept in your own library and are available in every project. Each project keeps a
  copy of the rows it uses, so an old design gives the same numbers after a library update.
- Product status (template, user defined, supplier confirmed, datasheet verified, retired) is shown in
  the pickers and on the sheet. A template or retired product blocks approval.
- Imports show a preview and import nothing if any row is wrong. Detonator series can be imported.
- Project databases are checked when opened; a damaged file opens read-only with a message, and a
  backup is made before any upgrade.

## Outputs and safety

- Every output carries the disclaimer, the version and build, the library version and the approval
  status. Unapproved designs are stamped DRAFT, designs with errors NOT READY.
- Autosave and recovery; every action that discards work asks first; one window per project file.
- **Report a problem** (Output tab) writes one zip with the project, logs, version and a screenshot.
  Nothing is sent over the network. Send the zip by hand.
- **Quick start** (Output tab) opens the guide. Warning codes are listed in WARNING_CODES.md.

## Known issues

See KNOWN_ISSUES.md next to the program.
