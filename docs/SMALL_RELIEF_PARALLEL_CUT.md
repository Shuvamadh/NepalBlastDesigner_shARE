# Parallel cut with same-size relief holes (ENG-42)

`CutMethod.SmallReliefParallel` - "Parallel cut, relief holes same size (no reamer)". A parallel-hole
(cylinder) cut whose uncharged relief holes are drilled with the same bit as the charged holes. It is the
cut to use where the rig has no reamer for 76-127 mm relief holes, which is common on Nepali sites with
38-51 mm jackleg or jumbo bits. The rest of the round (lifters, contour, stoping rings, charging) is the
NTNU round, unchanged.

The DoED guideline is not used for any value here.

## Rules and sources

| Rule | Value used | Source |
|---|---|---|
| Several relief holes act as one opening | D = d sqrt(n) | Jimeno et al. 1995 ch. 22; Persson, Holmberg & Lee 1994. Cross-check: Langefors Table 8:4 gives about the same depth for 2 x 57 mm as for 75 mm and for 2 x 75 mm as for 110 mm (within 7 %) |
| Drill depth the opening supports | min(Holmberg 0.15 + 34.1 D - 39.4 D^2, Langefors Table 8:4 four-section depth for 95 % advance) | Holmberg 1982; Langefors & Kihlstrom 1978 Tables 8:3, 8:4 |
| Relief-hole count (auto) | smallest of 4 / 5 / 7 / 9 that reaches the requested drill depth; an engineer-forced 2-9 is kept | depth rule above; the 4/5/7/9 set is a project layout rule (see below) |
| Relief-hole pitch | d + max(0.02 m, 2 x collaring error) | project rule = the cut-cluster drillability floor already used for the quadrangles |
| Relief layout | 4 on a ring, or a centre hole and a ring of 4, 6 or 8, turned so no relief hole sits on a diagonal | project layout rule; puts the first-quadrangle corners between relief holes |
| First cut holes | B1 = max(Holmberg/Lee B1, radius that keeps the drillability floor to every relief hole) | Jimeno ch. 22; Lee et al. 2002; ENG-19 |
| Clean blast / breakage / plastic deformation | a < 1.5 phi / 1.5-2.1 phi / > 2.1 phi | Langefors Fig. 8:5 (W137 above 2.1) |
| Charge needed to break to the opening | l = 1.5e-3 (a/phi)^1.5 (a - phi/2) x d/33 kg/m LFB dynamite | Langefors sec. 8.1a, 8.1e, Table 8:1 (W138 if loaded below it) |
| Light load of the first holes | 0.65-0.70 kg/m dynamite, no bottom charge in the 6-8 nearest holes | Langefors sec. 8.2b (W143 above 0.70) |
| Flash-over distance | 0.10 / 0.20 / 0.25 m at 0.3 / 0.7 / 1.0 kg/m (NG dynamite, granite) | Langefors sec. 8.1c (W144); conservative for emulsions |
| ANFO strength relative to LFB dynamite | s = 0.84 | Langefors & Kihlstrom; Holmberg 1982 |
| Firing order | each cut hole on its own delay, nearest first, opposite holes in succession, MS or ordinary intervals | Langefors sec. 8.1g, 8.2. Delay numbers come from the shared cut timing (DetonatorPlanEngine / PR 14) |
| Classic burn-cut reach (cross-check) | about 2.0-2.2 m drill depth at 90 % advance with 30-38 mm holes | Langefors Table 8:5 |

## Drilling deviation

Langefors carries drilling deviation through the drill depth (Tables 8:2-8:4, Fig. 8:7), not by moving the
first holes away from the opening. This cut does the same: the collars keep the drillability floor, the depth
is capped by Table 8:4, and the existing ENG-26 guard still raises W119 when the rock bridge at the collar is
thinner than E_p. With the default 2 cm/m alignment error and 3 cm collaring error W119 appears; at 1 cm/m it
clears. That is the honest message: with small relief holes, drilling accuracy decides the pull.

## Why 4 / 5 / 7 / 9 relief holes

Measured with the default 45 mm bit and 3 cm collaring error (5 x 5 m D, 2.0 m round): B1/D is 2.13 for 2
holes, 2.08 for 3, 1.59 for 4, 1.48 for 5, 1.88 for 6, 1.70 for 7, 1.76 for 8 and 1.61 for 9. With 2, 3, 6
or 8 holes a relief hole falls near a diagonal and pushes the first holes out toward the plastic-deformation
limit, so the automatic choice skips those counts.

## Auto recommendation

CutSelector scores the cut like the large-hole parallel cut except for the relief-hole term. It gets the
relief bonus only when the relief-hole diameter input is within 5 mm of the charged-hole diameter (the
engineer has said there is no reamer), so Auto never replaces a large-hole cut with it. Beyond about 3.2 m
drill depth it is marked down (6+ relief holes needed, Langefors Table 8:4).
