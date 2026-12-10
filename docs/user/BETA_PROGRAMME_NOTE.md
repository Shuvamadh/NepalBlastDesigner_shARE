# Beta programme note (REL-2, OD-20), RoundCAD 0.9.0-beta.1

Draft of 2026-12-10, waiting for owner approval.

The agent recommends each answer. The owner fills in the names, edits any line, and signs at the bottom.

1. **Who gets the beta.** Three to five named engineers (OD-20). The recommendation is four: two who design rounds on Nepal headrace or adit faces, one site blasting engineer who charges rounds, and one reviewer who has not seen the program.
   - Names: 1. ________  2. ________  3. ________  4. ________
2. **Licence.** The evaluation licence in `src/NepalBlastDesigner.UI/BetaLicence.txt` is shown at first start and must be accepted.
   - It is given by name, for evaluation only, with no redistribution, no firing from an unchecked output, offline use, and no warranty.
   - Recommendation: approve it as it is, as licence version 0.9.0-beta.1.
3. **How feedback comes back.** The program sends nothing over a network. Each tester uses **Output > Support > Report a problem**, which writes one zip, and emails that zip with a one-line description to the owner.
   - Testers also keep a short list in the UI-30 format: what they did, what they saw, what they expected, and a priority from 1 to 3.
4. **How often a new beta is cut.** No fixed date. A new beta (0.9.0-beta.2 and on) is cut after each batch of priority-1 fixes, at most once a week.
   - Each beta is built with `scripts/publish_beta.ps1`, which runs the gate checks, and is given to the same testers.
   - The old zip is deleted when the new one arrives (licence clause 2).
5. **What testers must not do.** They must not drill, charge or fire a round from an output that a qualified engineer has not checked by an independent method (licence clause 5).
6. **End of the beta.** The beta ends when every priority-1 item is closed, VAL-10 is signed, and the owner approves the release.

Owner approval: name ________  date ________  licence version ________
