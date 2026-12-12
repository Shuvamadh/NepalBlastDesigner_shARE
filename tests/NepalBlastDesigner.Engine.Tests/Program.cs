using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NepalBlastDesigner.Core;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;
using NepalBlastDesigner.Export;
using NepalBlastDesigner.Intelligence;

// FABLE5 W7: Blast Pattern Verification System matrix runner, spec'd in
// BLAST_PATTERN_VERIFICATION_SYSTEM.md. Entirely separate from the named-test registry below -
// dispatches and returns before any of it runs.
if (args.Length > 0 && args[0].Equals("--verify-matrix", StringComparison.OrdinalIgnoreCase))
{
    Environment.Exit(VerifyMatrix.Run(args));
    return;
}
if (args.Length > 0 && args[0].Equals("--write-warning-codes-doc", StringComparison.OrdinalIgnoreCase))
{
    string docPath = Inf22WarningCatalogTests.WarningCodesDocPath();
    File.WriteAllText(docPath, WarningCodeCatalog.ToMarkdown(), new System.Text.UTF8Encoding(false));
    Console.WriteLine($"Wrote {docPath}");
    return;
}
if (args.Length > 0 && args[0].Equals("--probe", StringComparison.OrdinalIgnoreCase))
{
    Environment.Exit(Probe.Run(args));
    return;
}
if (args.Length > 0 && args[0].Equals("--probe-sweep", StringComparison.OrdinalIgnoreCase))
{
    Environment.Exit(Probe.RunSweep(args));
    return;
}
if (args.Length > 0 && args[0].Equals("--field-vcut", StringComparison.OrdinalIgnoreCase))
{
    Environment.Exit(FieldVCutCompare.Run());
    return;
}

// Named test registry. Order is preserved for the PASS/FAIL log and the summary table;
// --filter <substring> (case-insensitive, matches the test name) runs a subset for fast
// iteration on one failing area without re-running the whole ~2s suite.
List<(string Name, Action Test)> tests =
[
    ("INF-18: shipped source names no client project, contractor or drawing", Inf18Tests.ShippedSourceNamesNoClientProject),
    ("VAL-7: scenario ids built under de-DE equal the baseline keys", Val7Tests.ScenarioIdsAreCultureInvariantAndMatchBaselineKeys),
    ("VAL-7: --approve-baseline refuses a filter run and a missing reason", Val7Tests.ApproveBaselineRefusals),
    ("VAL-9: an approval clears the baseline drift and nothing else", Val7Tests.ApprovalClearsOnlyBaselineDrift),
    ("VAL-7: fail-set reference reports NEW and FIXED pairs per scenario", Val7Tests.FailSetReferenceReportsNewAndFixed),
    ("VAL-7: stale ACCEPT counts are reported", Val7Tests.StaleAcceptanceIsReported),
    ("VAL-7: --filter matching nothing exits 2, --list lists, --filter without value exits 2", Val7Tests.FilterThatMatchesNothingExits2AndListWorks),
    ("VAL-8: shadow checks decide PASS / WARN / WOULD-FAIL and never FAIL", Val8ShadowCheckTests.ShadowChecksNeverFail),
    ("Compact inverted-D NTNU applies Lee/Fauske cut charge; ENG-25/OD-8: NTNU envelope is the primary target", CompactNtnuSpecificChargeAfterLeeFauskeCorrection),
    ("ENG-25/OD-8: small-face DoED value is a cross-check only, NTNU envelope is primary (hole-count/charge snapshot unchanged)", Eng25SmallFaceNtnuPrimaryDoedCrossCheck),
    ("ENG-20: relief diameter <= 0 uses 102 mm default with W131 and a trace entry", Eng20DefaultReliefDiameterW131),
    ("ENG-20: relief diameter 0 < d < 76 mm is used as entered with W132", Eng20SmallReliefDiameterW132),
    ("ENG-20: relief count > 4 is clamped to 4 with W133 and a trace entry", Eng20ReliefCountClampW133),
    ("ENG-20: D2 outside 0.05-0.25 m warns W134 (pull relation extrapolated)", Eng20D2OutOfRangeW134),
    ("ENG-25/OD-8: NTNU envelope is primary at 50 m2 (unchanged)", Eng15BLargeFaceNtnuGoverns),
    ("NTNU non-cut charging follows sec. 4.2 uncharged length (UL = 0.1/0.3*lh)", NtnuNonCutChargingFollowsSection42UncagedLength),
    ("V-cut per-hole charges unchanged by ENG-11 NTNU charging change", VCutPerHoleChargesUnchangedByNtnuChargingChange),
    ("Compact Auto recommendation prefers V-cut", CompactAutoRecommendationPrefersVCut),
    ("ENG-17: NTNU parallel cut fires one hole per interval in quadrangles 1-2, pairs later, order traced", Eng17CutFiringTests.Run),
    ("ENG-17: V-cut keeps pairwise firing and traces it", Eng17CutFiringTests.VCutUnchanged),
    ("ENG-22: NTNU incremental cut reproduces the 2A-05 sec. 6.12 cut (a 0.22, V 0.30, V7 0.45, 9 holes)", Eng22IncrementalCutTests.Sec612GoldenCut),
    ("ENG-22: incremental cut generalises to 1, 3 and 4 large holes and is traced", Eng22IncrementalCutTests.GeneralisesToOneThreeAndFourLargeHoles),
    ("ENG-18: cut expansion ratio reproduces the NTNU 2A-05 sec. 6.12 worked example", Eng18CutExpansionTests.WorkedExample),
    ("ENG-18: expansion ratios are traced and a forced bad cut raises W130", Eng18CutExpansionTests.DesignTracesRatiosAndForcedBadCaseWarns),
    ("ENG-33: Auto that resolves to a cut builds the same design as that cut chosen explicitly", Eng33ResolvedCutTests.AutoEqualsResolvedCut),
    ("ENG-42: same-size relief cut rules reproduce Langefors ch. 8 values", SmallReliefCutTests.RulesMatchPublishedValues),
    ("ENG-42: engine builds the parallel cut with same-size relief holes", SmallReliefCutTests.EngineBuildsSameSizeReliefCut),
    ("ENG-42: relief-hole count follows the round length; a forced count is kept", SmallReliefCutTests.ReliefCountFollowsRoundLength),
    ("ENG-42: Auto picks the same-size relief cut only without a reamer", SmallReliefCutTests.AutoPicksItOnlyWithoutReamer),
    ("ENG-42: heavy first-hole loading warns and the catalogue lists the cut", SmallReliefCutTests.WarningsAndCatalogue),
    ("Strict methods emit design model trace", StrictMethodsEmitDesignModelTrace),
    ("NTNU respects requested advance until relief-hole limit", NtnuRespectsRequestedAdvanceUntilReliefLimit),
    ("Strict methods warn when requested advance is capped", StrictMethodsWarnWhenRequestedAdvanceIsCapped),
    ("ENG-32: a short round (0.5-1.0 m advance) does not crash either cut path", Eng32ShortRoundTests.ShortRoundDoesNotThrow),
    ("ENG-16a: Figs 3.7/3.10/3.11 reproduce the 2A-05 sec. 6.1/6.2 worked examples", Eng16aNtnuFigureTests.WorkedExamples),
    ("ENG-16a: Figs 3.7/3.10/3.11 match points read off the printed figures", Eng16aNtnuFigureTests.ReadablePointsOnTheFigures),
    ("ENG-16a: Fig 3.10 kbl inset agrees with the Fig 4.1 charging inset", Eng16aNtnuFigureTests.KblInsetsAgreeWithFig41ChargingInset),
    ("ENG-16a: Figs 3.7/3.10/3.11 curves are monotone, clamp at their ends and carry provenance", Eng16aNtnuFigureTests.CurvesAreMonotoneAndClamped),
    ("A9: a small face whose ring R is absorbed by the cut holes is measured as covered and traced", RowNearestSmallFaceTests.RunAll),
    ("ENG-16 part 2: NTNU zone geometry, kbl, closure check, Fig. 3.7 relief area, diameter clamp and the new inputs", Eng16Part2Tests.RunAll),
    ("DoED stoping charge check skips out-of-range burden", DoedStopingChargeCheckSkipsOutOfRangeBurden),
    ("DoED powder factor warning uses rock class when available", DoedPowderFactorWarningUsesRockClassWhenAvailable),
    ("V4 rock classes I-VI map boundaries and Class VI reaches the engine", V4RockClassesReachEngine),
    ("EXP-3: CSV importers read back what the exporters wrote, refuse missing columns, report bad cells, keep old headers", Exp3CsvTests.All),
    ("EXP-5/EXP-6: approval rules, and status, build, library version, disclaimer and stamp on every output", Exp6OutputStampTests.All),
    ("UI icons: SVG path parser reads compact numbers, implicit pairs and relative commands", IconSetTests.ParserHandlesCompactForms),
    ("UI icons: SVG arcs convert to circular cubics (F.6.5), packed flags and F.6.6 radius scaling", IconSetTests.ParserArcsAreCircular),
    ("UI icons: smooth S/T curves reflect the previous control point", IconSetTests.ParserSmoothCurvesReflectControlPoints),
    ("UI icons: SVG path parser rejects unsupported commands and malformed input", IconSetTests.ParserRejectsUnsupportedInput),
    ("UI icons: every IconId has an icons.json entry and every path sits on the 24-unit grid", IconSetTests.EveryIconIdHasGeometryOnTheGrid),
    ("EXP-13: calculation note content - every hole and trace entry present, sources, finite charts, DoED labelled, key steps match the engine", Exp13CalcNoteTests.All),
    ("INF-30: the problem report zip holds project, log, version and screenshot", Inf30ProblemReportTests.All),
    ("EXP-4: drawing sheet honours its scale, places holes, fills the title block and writes a valid vector PDF", Exp4DrawingSheetTests.All),
    ("UI-27: drawing sheet shows manual-edit note and status, group ranges, Stoping triangle", Ui27Tests.All),
    ("UI-33: every design input has one guide entry with label, help and use", InputGuideTests.EveryInputHasAGuideEntry),
    ("UI-33: every input is used by the engine exactly as its guide entry says", InputGuideTests.EveryInputIsUsedAsItsGuideSays),
    ("ENG-40: defaults, test input and every template validate with no errors", InputValidationTests.DefaultsAndTemplatesAreValid),
    ("ENG-40: every hard limit has a guide entry and a numeric input", InputValidationTests.LimitsMatchInputsAndGuide),
    ("ENG-40: values outside a hard limit, NaN and Infinity are rejected by input name; values just inside pass", InputValidationTests.ImpossibleValuesAreRejectedByName),
    ("ENG-40: every numeric input rejects NaN/Infinity and messages name label, rule and entered value", InputValidationTests.EveryNumericInputRejectsNaNAndInfinity),
    ("ENG-28: blastability class chosen directly gives three different patterns in both methods", Eng28RockBasisTests.BlastabilityClassGivesThreeDifferentPatterns),
    ("ENG-28: Good with RMR 85 warns W135 and is not silently computed as Poor", Eng28RockBasisTests.DisagreeingRmrWarnsAndNeverOverwrites),
    ("ENG-28: Q, RMR and rock class bases each set the charge demand and are traced", Eng28RockBasisTests.EachBasisIsTraced),
    ("ENG-28: legacy blank basis computes as the old rule; replaced class is flagged", Eng28RockBasisTests.LegacyBasisIsUnchanged),
    ("ENG-28: Validate names the basis and the missing input; unknown basis rejected", Eng28RockBasisTests.ValidateNamesTheMissingInput),
    ("ENG-28: BlastabilityMapper.FromQ equals the engine's Q to class to charge demand", Eng28RockBasisTests.FromQAgreesWithTheEngineMapping),
    ("ENG-17b: default cut interval 50 ms parallel / 75 ms V-cut unchanged, 100 ms input spaces the cut and is traced", Eng17bCutIntervalTests.DefaultsAreUnchangedAndInputWorks),
    ("ENG-17b: V-cut default is 75 ms and an explicit 75 ms equals it", Eng17bCutIntervalTests.VCutDefaultIs75AndExplicit75Matches),
    ("ENG-17b: only 0, 50, 75 and 100 ms validate; old files load as 0", Eng17bCutIntervalTests.OnlyAllowedIntervalsValidate),
    ("ENG-35: very unfavourable (steep parallel) structure shortens the round and raises cut charge, traced", Eng35StructuralCorrectionTests.SteepParallelShortensRoundAndRaisesCutCharge),
    ("ENG-35: very favourable (steep across, with dip) structure changes only the stoping charge in both methods", Eng35StructuralCorrectionTests.SteepAcrossWithDipChangesOnlyStopingCharge),
    ("ENG-35: seven RMR89 orientation classes give the expected adjustment and factors, overbreak always 1.0", Eng35StructuralCorrectionTests.SevenOrientationClassesHaveExpectedAdjustmentAndFactors),
    ("ENG-35: no mapped orientation means no structural correction", Eng35StructuralCorrectionTests.NoOrientationMeansNoCorrection),
    ("ENG-36: equal-arc contour spacing matches the traced S with and without bedding (NTNU and V-cut)", Eng36ContourSpacingTests.BuiltContourSpacingMatchesTracedS),
    ("ENG-45: ANFO keeps the NTNU table geometry (fE capped at 1.0); weaker loading still densifies", Eng45Eng46Tests.AnfoKeepsNtnuTableGeometry),
    ("ENG-46: corner lifter to nearest wall contour stays within 0.75-1.5 S on D, rectangular, horseshoe and D-section faces", Eng45Eng46Tests.WallFootWithinContourBand),
    ("ENG-35/NTNU 3.4: flat bedding tightens wall contour spacing relative to the crown", Eng36ContourSpacingTests.FlatBeddingTightensWallsRelativeToCrown),
    ("ENG-35/NTNU 3.4: steep bedding parallel to the axis tightens crown contour spacing relative to the walls", Eng36ContourSpacingTests.SteepBeddingParallelToAxisTightensCrownRelativeToWalls),
    ("ENG-35/NTNU 3.4: no orientation means no bedding-rule trace and a mirror-symmetric contour", Eng36ContourSpacingTests.NoOrientationMeansNoBeddingRuleAndLeftRightSymmetry),
    ("Q and RMR consistency warning is emitted only for large class mismatch", QAndRmrConsistencyWarningIsEmittedOnlyForLargeClassMismatch),
    ("Strict methods cross-validate production shapes and pull lengths", StrictMethodsCrossValidateProductionShapesAndPullLengths),
    ("Predicted outcomes are attached once for strict methods", PredictedOutcomesAttachedOnceForStrictMethods),
    ("Holmberg-Persson damage uses segmented charges and independent near-field constants", HolmbergPerssonDamageUsesSegmentedCharges),
    ("Vibration regression recovers a known site law", VibrationRegressionRecoversKnownSiteLaw),
    ("PPV charge limit trace uses scaled-distance inverse", PpvChargeLimitTraceUsesScaledDistanceInverse),
    ("Strict method patterns preserve layout invariants", StrictMethodPatternsPreserveLayoutInvariants),
    ("Strict methods sweep rock class geometry and cut", StrictMethodsSweepRockClassGeometryAndCut),
    ("Traced charging matches applied pattern per zone", TracedChargingMatchesAppliedPatternPerZone),
    ("Calculate does not mutate its input and is idempotent", CalculateDoesNotMutateInputAndIsIdempotent),
    ("UI-21: Recalculate keeps totals, warnings and trace of an unedited design", Ui21RecalculateTests.UneditedDesignsKeepTotalsWarningsAndTrace),
    ("UI-21: every BlastDesign property is recomputed or carried by Recalculate", Ui21RecalculateTests.EveryBlastDesignPropertyIsRecomputedOrCarried),
    ("UI-21: Recalculate keeps the W119 error", Ui21RecalculateTests.RecalculateKeepsW119Error),
    ("UI-21: a collar moved outside the section raises W072 and clears when moved back", Ui21RecalculateTests.MovingACollarOutsideRaisesAndClearsBoundaryWarning),
    ("UI-21: repeated Recalculate does not grow the trace or duplicate warnings", Ui21RecalculateTests.RepeatedRecalculateDoesNotGrowTraceOrDuplicateWarnings),
    ("UI-21: Analyse never raises a carried-over code over the shape sweep", Ui21RecalculateTests.AnalyseNeverRaisesCarriedCodes),
    ("INF-22: warning catalog is complete, ordered and well formed; every code in src/ is registered", Inf22WarningCatalogTests.CatalogIsCompleteAndWellFormed),
    ("INF-22: docs/WARNING_CODES.md equals the text generated from the registry", Inf22WarningCatalogTests.WarningCodesDocIsCurrent),
    ("INF-22: retired warning codes are never raised", Inf22WarningCatalogTests.RetiredCodesAreNeverRaised),
    ("INF-22: firing - general, profile and rock-class codes", Inf22WarningCatalogTests.FiringProfileRockAndGeneral),
    ("INF-22: firing - geology and structure codes", Inf22WarningCatalogTests.FiringGeology),
    ("INF-22: firing - cut, drilling and lookout codes", Inf22WarningCatalogTests.FiringCutAndPatternInputs),
    ("INF-22: firing - hole-edit codes (pattern, firing order, charging data)", Inf22WarningCatalogTests.FiringHoleEdits),
    ("INF-22: firing - charging, rig and delay-stock codes", Inf22WarningCatalogTests.FiringChargingTimingAndChecks),
    ("INF-22: every active code has a firing test or an explicit unreachable reason", Inf22WarningCatalogTests.EveryActiveCodeHasAFiringTest),
    ("INF-22: templates and default rounds raise only registered codes with allowed severities", Inf22WarningCatalogTests.SweepRaisesOnlyRegisteredCodesWithAllowedSeverity),
    ("ENG-39: no trace, warning or catalog citation says not independently / unverified / not re-opened", Eng39TraceWordingTests.TracesWarningsAndCatalogsAreClean),
    ("ENG-39: no source string literal says not independently / unverified / not re-opened", Eng39TraceWordingTests.SourceLiteralsAreClean),
    ("UI-24: strict parse, hole range checks, empty-hole charge, engine toe rule", Ui24HoleEditTests.RunAll),
    ("UI-25: canvas delay ramp, timing contours, scale bar, hole radius", Ui25CanvasTests.RunAll),
    ("Project schema migrates from a v1.0-shaped .nbdproj file", ProjectSchemaMigratesFromV1ShapedFile),
    ("ENG-1: field V on small faces keeps the full round and matches the owner's drawn cut geometry (incl. two-stage at >= 4.2 m)", FieldVCutKeepsFullRoundOnSmallFaces),
    ("Dished invert: lifter row reaches both invert corners (owner report 2026-09-26)", DishedInvertLiftersReachCorners),
    ("ENG-10: RMR89 component catalog reproduces Bieniawski 1989 bands and totals", Rmr89CatalogTotals),
    ("Current practice vs design: FR-01 headrace V-cut rounds savings report (FR-01 field round sheet)", CurrentPracticeFr01HeadraceVCutRounds),
    ("Trace coverage: every entry has Formula and Source", TraceCoverageEveryEntryHasFormulaAndSource),
    ("PatternAudit predicted outcomes and apex are present", PatternAuditPredictedOutcomesAndApexArePresent),
    ("Vibration limit catalog entries have citations and documented omissions", VibrationLimitCatalogEntriesHaveCitations),
    ("NTNU relief-hole area meets the required minimum for the requested drill length", NtnuReliefAreaMeetsRequiredMinimum),
    ("NtnuBurdenSpacingCatalog values match Zare & Bruland 2006 Table 2 anchors", NtnuBurdenSpacingCatalogMatchesZareTable2),
    ("LocalProjectStore round-trips a project (save then load) including new DesignSnapshots", ProjectStoreRoundTripsSaveThenLoad),
    ("LocalProjectStore overwrites atomically and rejects non-project JSON instead of loading an empty project", ProjectStoreRejectsNonProjectFiles),
    ("DAT-1: project file stores input, refuses newer or non-project files, SQLite carries it", Dat1ProjectInputTests.Run),
    ("ENG-23: per-zone explosive products - empty plan identical, contour/bottom/persistence/warnings", Eng23ZoneProductTests.Run),
    ("INF-40: design, trace and exports do not depend on the Windows number format", CultureInvarianceTests.Run),
    ("DAT-3: durable saves, enum names, one clone, unique product ids, SQLite schema versions", Dat3DurableSaveTests.Run),
    ("DAT-7/DAT-8: schema migrations from every version, backup, damaged file read-only, constraints; CSV import all or nothing", Dat7Dat8Tests.Run),
    ("DAT-6/DAT-9: user library shared by projects, project snapshot governs, status rules, status on sheet and reports", Dat6Dat9Tests.Run),
    ("ENG-21: detonator series CSV import - valid series resolves by id and drives the plan; a bad row imports nothing", Eng21SeriesImportTests.Run),
    ("DAT-2: field results belong to their round, unique ids, record type, learning settings, one scorer, verifiable package", Dat2FieldResultTests.Run),
    ("UI-26: 3D drill view - Face preset equals the 2D layout, toe depth, charge lengths, shell rings", Ui26Drill3DTests.RunAll),
    ("DesignSnapshotService appends immutable, independent copies", DesignSnapshotServiceAppendsImmutableCopies),
    ("Learning summaries compute expected pull/overbreak/warning-accuracy groupings", LearningSummariesComputeExpectedGroupings),
    ("Nepal design templates T1-T6 each compute a valid, fully-confirmed design", NepalDesignTemplatesComputeValidConfirmedDesigns),
    ("PatternQualityAnalyzer production-ring gap check catches a real geometric misplacement", ProductionRingGapCheckCatchesRealMisplacement),
    ("UI-6: LP-series hole DelayTimeMs comes from DetonatorCatalog, not DelayNumber x DelayInterval", LpDelayTimesComeFromDetonatorCatalog),
    ("ENG-15A: DoED Class I hard-rock low specific-charge warning fires for Class I, not Class III", DoedHardRockLowSpecificChargeWarningClassIOnly),
    ("ENG-21: default firing plan unchanged (no series trace, no W123-W126)", Eng21CatalogueTests.DefaultPlanIsUnchanged),
    ("ENG-21: a named delay series keeps the firing order and groups and uses only series times", Eng21CatalogueTests.NamedSeriesKeepsOrderAndGroups),
    ("ENG-21: site delay stock uses only stocked numbers and combines same-zone groups (W126) or reports a shortage (W124)", Eng21CatalogueTests.SiteStockShortageIsReported),
    ("ENG-21: stock/series text parsers and a custom LP series", Eng21CatalogueTests.ParsersReadSiteText),
    ("Catalogues: drill rig and rock entries apply their published values; W123 rig coverage", Eng21CatalogueTests.RigAndRockCatalogues),
    ("Catalogues: datasheet explosives seeded with unique ids", Eng21CatalogueTests.DatasheetExplosivesAreSeeded),
    ("DAT-5: library manifest (version, row counts, SHA-256) matches the embedded CSV files; LibraryInfo comes from it", Dat5LibraryTests.ManifestMatchesEmbeddedFiles),
    ("DAT-5: every library loads and keeps its pre-move rows; templates carry no maker's name", Dat5LibraryTests.LibrariesLoadAndKeepTheirRows),
    ("DAT-5: shipped explosive/rock CSV files read with the user import readers and round-trip", Dat5LibraryTests.ShippedCsvReadsWithTheUserImportReaders),
    ("DAT-5: no product or rock row is defined in a .cs file; no maker names in templates", Dat5LibraryTests.NoProductOrRockValuesLiveInCode),
    ("ENG-34: delay time follows the detonator - joining a firing group, unknown groups, read-only delay export", Eng34DelayEditTests.Run),
    ("Firing sequence: events ordered by time and delay, empty holes excluded", FiringSequenceTests.OrderAndEmptyHoles),
    ("Firing sequence: event charges sum to the charged holes' total", FiringSequenceTests.ChargesSumToTotal),
    ("Firing sequence: 8 ms cooperation window groups charge per delay", FiringSequenceTests.EightMsGrouping),
    ("Firing sequence: deterministic, PPV equals the existing scaled-distance law", FiringSequenceTests.DeterministicAndPpvMatchesLaw),
];

if (Environment.GetEnvironmentVariable("NBD_DUMP_APPROVED_PATTERNS") == "1")
{
    DumpApprovedPattern("ntnu_6.4x6.15.csv", OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.6));
    DumpApprovedPattern("vcut_3.8x3.8.csv", VCutAuditInput());
    return;
}
tests.Add(("Visual regression: approved pattern positions unchanged", VisualRegressionApprovedPatternPositionsUnchanged));
tests.Add(("SIM: geometry - every hole is a void inside the domain, profile and floor inside the margin", SimulationTests.GeometryHolesAndVoids));
tests.Add(("SIM: polygon helpers - area, orientation, outward offset, distance", SimulationTests.GeometryPolygonHelpers));
tests.Add(("SIM: Gmsh script - hole arcs, physical groups, size field", SimulationTests.GeoScriptHasHolesAndPhysicalGroups));
tests.Add(("SIM: msh v2 parser - nodes, tri/quad cells, wall lines, names, version guard", SimulationTests.MshParserReadsNodesCellsAndLines));
tests.Add(("SIM: borehole load model - P_det, P_b, decoupling, Duvall-type pulse", SimulationTests.LoadModelFormulas));
tests.Add(("SIM: deck writer - keywords, input E/nu/rho/UCS, pressure starts at each delay", SimulationTests.DeckWriterKeywordsAndInputs));
tests.Add(("SIM: solver clock starts at the first initiation, times stay on the design scale", SimulationTests.IdleTimeBeforeFirstInitiationIsSkipped));
tests.Add(("SIM: solver timeline - piecewise-linear design/solver time map, windows, skipped time", SimulationTests.SolverTimelineMapsDesignAndSolverTime));
tests.Add(("SIM: quiet-time compression in deck (end time, trace, P-wave warning) and result times", SimulationTests.QuietTimeCompressionInDeckAndResult));
tests.Add(("SIM: simulated crack reach p90 next to the Holmberg-Persson design radius", SimulationTests.CrackReachNextToDesignRadius));
tests.Add(("SIM: hole wall pressure becomes outward nodal forces (Radioss 2D has no segment pressure)", SimulationTests.WallPressureBecomesOutwardNodalForces));
tests.Add(("SIM: deck writer - trace sources, CFL time step, default end time, files", SimulationTests.DeckWriterTraceAndTimeStep));
tests.Add(("SIM: VTK parser - grid, cells, scalars, vectors", SimulationTests.VtkParserReadsGridAndFields));
tests.Add(("SIM: result builder - plane mapping, erosion, velocity", SimulationTests.ResultBuilderMapsPlaneAndFlags));
tests.Add(("SIM: engine output and .out error parsing", SimulationTests.EngineOutputParsing));
tests.Add(("SIM: tool auto-detect with a fake folder, environment variables", SimulationTests.ToolDetectionWithFakeFolder));
tests.Add(("SIM: Simulation detail input - mesh size mapping", SimulationDetailTests.MappingValues));
tests.Add(("SIM: Simulation detail input - JSON round trip, old file loads as Normal", SimulationDetailTests.JsonRoundTripAndOldFile));
tests.Add(("SIM: Simulation detail input changes no engineering output", SimulationDetailTests.ChangesNoEngineeringOutput));
tests.Add(("SIM: advanced simulation options - mapping and defaults", SimulationOptionsTests.MappingAndDefaults));
tests.Add(("SIM: advanced simulation options - JSON round trip, old file loads defaults", SimulationOptionsTests.JsonRoundTripAndOldFile));
tests.Add(("SIM: advanced simulation options change no engineering output", SimulationOptionsTests.ChangesNoEngineeringOutput));
tests.Add(("SIM: advanced simulation options - guide entries", SimulationOptionsTests.GuideEntriesExist));
tests.Add(("SIM: scope filters the loaded holes (cut / cut+stoping / whole round)", SimulationOptionsTests.ScopeFiltersLoadedHoles));
tests.Add(("SIM: in-situ stress cards and boundary forces in the deck; fixed boundary", SimulationOptionsTests.InSituStressCardsInDeck));
tests.Add(("SIM: crack-band fracture energy traced and written", SimulationOptionsTests.CrackBandFractureEnergyTraced));
tests.Add(("SIM: tensile DIF scales the failure strain", SimulationOptionsTests.TensileDifScalesFailureStress));
tests.Add(("SIM: pulse times, gamma and window reach the deck", SimulationOptionsTests.PulseGammaAndWindowReachTheDeck));
tests.Add(("INF-42: OpenCourant one-click install - checksum-checked package is unpacked", OpenCourantInstallerTests.InstallsCheckedPackage));
tests.Add(("INF-42: OpenCourant one-click install - wrong checksum or layout installs nothing", OpenCourantInstallerTests.RefusesWrongChecksumAndBadLayout));
tests.Add(("DXF sheet layout: blocks inside the frame, no overlaps, 3-12 m faces, both cut methods", DxfSheetLayoutTests.Run));
tests.Add(("DXF export: balanced SECTION/ENDSEC, integer group codes, EOF terminator, culture-invariant coordinates", DxfExportIsWellFormedAndCultureInvariant));
tests.Add(("CSV hole schedule: header column count matches every row", CsvHoleScheduleColumnCountsMatchHeader));
tests.Add(("CSV escaping: formula-prefixed and comma-containing values are defused and quoted", CsvEscapingDefusesFormulasAndQuotesCommas));
tests.Add(("Field-result CSV round trip preserves key fields", FieldResultCsvRoundTripPreservesKeyFields));
tests.Add(("HTML report: project name is HTML-escaped, not raw markup", HtmlReportEscapesProjectName));
tests.Add(("NtnuNecessaryChargingCatalog reproduces the NTNU 2A-05 p.64 worked example and monotonic/ordering properties", NtnuNecessaryChargingCatalogMatchesWorkedExampleAndInvariants));
tests.Add(("ENG-26: cut validity guards report bridge, a/dg and W119/W120 at the measured values", Eng26CutValidityGuards));
tests.Add(("ENG-11: 64 mm ANFO uses digitized NTNU Fig 4.3 (monotonic, Poor>=Good, heavier than 48 mm Fig 4.2)", NtnuFig43SixtyFourMmAnfo));

// VAL-1 / VAL-2: published worked examples, registered as known-failing until the ticket named here lands.
tests.Add(("VAL-1: NTNU 2A-05 sec. 6.1 cartridged round golden case", Val1Val2GoldenTests.Val1CartridgedRound));
tests.Add(("VAL-2: NTNU 2A-05 sec. 6.2 ANFO round golden case (KnownFailing ENG-16)", KnownFailing.Register("ENG-16", Val1Val2GoldenTests.Val2AnfoRound)));
tests.Add(("VAL-3a: Zare & Bruland 2006 sec. 4.6 NTNU model, 19.5 m2", KnownFailing.Register("ENG-16", Val3GoldenTests.Val3NtnuModelRound)));
tests.Add(("VAL-3b: Holmberg 1982 four-section cut (Jimeno 1995 sec. 22.4.1), 19.5 m2", KnownFailing.Register("ENG-22", Val3GoldenTests.Val3HolmbergCut)));

// VAL-7: --list prints the test names (after --filter, if given) and exits 0; a --filter that matches
// nothing, or has no value, exits 2 instead of passing silently with "0 ran".
int filterIndex = Array.FindIndex(args, a => a.Equals("--filter", StringComparison.OrdinalIgnoreCase));
bool listOnly = args.Any(a => a.Equals("--list", StringComparison.OrdinalIgnoreCase));
if (filterIndex >= 0 && (filterIndex + 1 >= args.Length || args[filterIndex + 1].StartsWith("--", StringComparison.Ordinal)))
{
    Console.Error.WriteLine("--filter needs a value: --filter <substring of a test name>. Use --list to see the names.");
    Environment.Exit(2);
    return;
}
string? filter = filterIndex >= 0 ? args[filterIndex + 1] : null;
List<(string Name, Action Test)> selectedTests =
    [.. tests.Where(t => filter is null || t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))];
if (listOnly)
{
    foreach ((string name, _) in selectedTests) Console.WriteLine(name);
    return;
}
if (selectedTests.Count == 0)
{
    Console.Error.WriteLine($"No test name contains \"{filter}\" ({tests.Count} registered). Use --list to see the names.");
    Environment.Exit(2);
    return;
}

int passCount = 0;
int xfailCount = 0;
int xpassCount = 0;
List<string> failedNames = [];
List<string> xpassNames = [];
foreach ((string name, Action test) in selectedTests)
{
    string? knownFailingTicket = KnownFailing.TicketOf(test);
    if (knownFailingTicket is not null)
    {
        // VAL-1: a known-failing test runs and prints its table; failing is XFAIL (exit code unchanged),
        // passing is XPASS (visible, also not failing the run) so the flag gets removed.
        if (RunKnownFailing(name, test, knownFailingTicket)) { xpassCount++; xpassNames.Add(name); } else xfailCount++;
    }
    else if (Run(name, test)) passCount++; else failedNames.Add(name);
}

int ranCount = passCount + failedNames.Count + xfailCount + xpassCount;
Console.WriteLine();
string xSummary = $", {xfailCount} xfail, {xpassCount} xpass";
Console.WriteLine(filter is not null
    ? $"=== {ranCount}/{tests.Count} ran (filter \"{filter}\"): {passCount} passed, {failedNames.Count} failed{xSummary} ==="
    : $"=== {ranCount} ran: {passCount} passed, {failedNames.Count} failed{xSummary} ===");
if (xpassNames.Count > 0)
{
    Console.WriteLine("XPASS (unexpectedly passing - remove the KnownFailing flag):");
    foreach (string name in xpassNames) Console.WriteLine($"  - {name}");
}
if (failedNames.Count > 0)
{
    Console.WriteLine("Failed:");
    foreach (string name in failedNames) Console.WriteLine($"  - {name}");
}

static void CompactNtnuSpecificChargeAfterLeeFauskeCorrection()
{
    BlastDesign design = DesignEngine.Calculate(CompactInput(CutMethod.BurnParallel));
    Assert(design.CutMethodUsed == CutMethod.BurnParallel, "Expected explicit NTNU/parallel calculation.");
    // ENG-25/OD-8: the ENG-15B small-face DoED floor is retired; the PRIMARY target is the NTNU
    // envelope (2.41 kg/sm3) again. (Historical note: ENG-15B had used max(NTNU, DoED 3.30).)
    // ENG-19 (owner-approved 2026-12-04): the corrected cut has 16 charged holes on this face, which
    // raises the measured SC to about 2.52 kg/m3 - inside the +/-25 % band of the NTNU 2.41 kg/sm3 target
    // (1.81-3.01). ENG-16 part 2 (finding E8, Medium = midpoint of Good and Poor) lowers SC further; W106 must
    // still agree with that band.
    bool compactOutsideBand = design.SpecificCharge < 0.75 * 2.41 || design.SpecificCharge > 1.25 * 2.41;
    Assert(design.Warnings.Any(w => w.Code == "W106") == compactOutsideBand,
        $"W106 must fire exactly when SC={design.SpecificCharge:0.###} kg/m3 lies outside the +/-25 % band of the NTNU envelope target (ENG-25/OD-8).");
    // Band lowered 2026-08-23 (S9 (c)): the compact face's degenerate 4th cut quadrangle
    // (undrillable collar collisions, corner step 0.04-0.06 m) is now correctly omitted instead
    // of charged, which legitimately removes ~4 charged cut holes and lowers SC by design, not
    // by a tuning change. See SESSION_HANDOFF.md for the full before/after measurement.
    // Band updated 2026-09-24 (ENG-11): non-cut NTNU zones now charge per NTNU 2A-05 sec. 4.2
    // (UL = 0.1*lh invert / 0.3*lh easers+contour, full cartridge-column charge, except contour
    // which uses the NTNU Table 6.1 tube/smooth-blasting concentration max(90*d^2, 0.35*qFull) -
    // not a full cartridge column) instead of the DoED Table 3-26 bottom/column rule - a formula
    // correction, not a tuning change. Measured SC = 2.213 kg/m3 vs this design's own NTNU
    // envelope target (MethodTrace "Specific charge target (primary, NTNU envelope)") = 2.41
    // kg/sm3 at area 12.88 m2 - a -8.2% deviation, well inside +/-25%, so the band below is set
    // around the new measured value. ENG-15B does not change the measured SC, only the judgement
    // target used above for W106, so this band is unchanged.
    // ENG-36 (owner-accepted 2026-12-07): equal-arc contour spacing removes contour holes that sat
    // below the designed spacing; measured SC moves from about 2.52 to 2.387 kg/m3. Band re-set around it.
    // ENG-16 part 2 (spec-predicted, finding E8): Medium now reads the midpoint of Good and Poor, so the zone
    // geometry is wider and SC falls from about 2.387 to 2.205 kg/m3. Band re-set around it.
    // ENG-22 (NTNU incremental cut, replaces the Holmberg quadrangle cut on this path): the cut has fewer holes, measured SC 1.707 kg/m3.
    // Band re-set around the new measured value; W106 above still follows the +/-25 % band of the NTNU envelope target.
    Assert(design.SpecificCharge is > 1.60 and < 1.80,
        $"Expected compact NTNU specific charge after the Lee/Fauske cut-charge correction, contour-parallel ring rewrite, S9 (c) degenerate-quadrangle omission, and ENG-11 NTNU sec. 4.2 per-zone charging (incl. tube-charge contour), got {design.SpecificCharge:0.###} kg/m3.");
    // ENG-4/ENG-1 (user-approved 2026-09-24): the NTNU cut now takes a uniform full
    // cartridge-column charge (qCut = qf) per 2A-05 sec. 3.21 + Table 6.1, superseding the prior
    // max(Lee Eq.3, Fauske 0.90 kg/m) rule. Lee Eq.3/Fauske are still traced, but only as
    // comparison/cross-check entries.
    Assert(design.MethodTrace.Any(t => t.Item == "Cut charge concentration" &&
                                      t.Formula.Contains("qf", StringComparison.Ordinal) &&
                                      t.Formula.Contains("full cartridge-column", StringComparison.OrdinalIgnoreCase)),
        "Expected MethodTrace to show qCut = qf (full cartridge-column charge) as the applied parallel-cut charge, per 2A-05 sec. 3.21/Table 6.1.");
    Assert(design.MethodTrace.Any(t => t.Item.Contains("Lee Eq.3 cross-check", StringComparison.OrdinalIgnoreCase)) &&
           design.MethodTrace.Any(t => t.Item.Contains("Fauske string-charge anchor, cross-check", StringComparison.OrdinalIgnoreCase)),
        "Expected Lee Eq.3 and Fauske string-charge values to still be traced as comparison/cross-check entries, not governing.");
}

static void Eng25SmallFaceNtnuPrimaryDoedCrossCheck()
{
    // ENG-25/OD-8: the ENG-15B small-face max(NTNU, DoED) floor is retired. On a small Class I face
    // the NTNU envelope is the PRIMARY target and DoED Table 6-9 is traced only as a cross-check.
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 4.3, 4.0, 3.0);
    input.RockMassQualityClass = 1;
    input.QValue = 0;
    input.RMR = 0;
    input.SprClass = SprBlastability.Good;
    BlastDesign design = DesignEngine.Calculate(input);
    Assert(design.FaceArea <= 30.0, $"Expected a small face (<=30 m2) for this check, got {design.FaceArea:0.##} m2.");
    Assert(!design.MethodTrace.Any(t => t.Item.Contains("max(NTNU envelope, DoED", StringComparison.Ordinal)),
        "ENG-25/OD-8: the small-face max(NTNU, DoED) primary target must be gone.");
    Assert(design.MethodTrace.Count(t => t.Item == "Specific charge target (primary, NTNU envelope)") == 1,
        "ENG-25/OD-8: expected the NTNU envelope as the (only) primary target entry on a small face.");
    DesignTraceEntry? doedEntry = design.MethodTrace.SingleOrDefault(t => t.Item.StartsWith("DoED Table 6-9 quantity-estimation reference", StringComparison.Ordinal));
    Assert(doedEntry is not null, "ENG-25/OD-8: expected the DoED Table 6-9 cross-check entry.");
    Assert(doedEntry!.Source.Contains("DoED", StringComparison.Ordinal) && !doedEntry.Source.Contains("field practice", StringComparison.OrdinalIgnoreCase),
        $"ENG-25/OD-8: DoED cross-check must cite DoED Table 6-9 only; was: {doedEntry.Source}");
    // Snapshot guard (ENG-15B, user-approved 2026-09-25): the small-face DoED floor must feed
    // ONLY the review-band judgement target (W106/matrix C1), never NtnuMethodEngine's own
    // pattern/charge decisions - SpecificChargeTargetCalculator.EstimateTarget is called after
    // every geometry/charge quantity (L, kbl, bLift/bStope/bContour, qCut) is already fixed, and
    // its result (scTarget) is consumed only by AddSpecificChargeReviewWarning. These are this
    // build's actual hole count/charge for this Class I small-face design; if a future change
    // wires scTarget into pattern/charge code, this snapshot will move even though nothing about
    // the DESIGN should have changed.
    // Snapshot moved by ENG-19 (owner-approved 2026-12-04): corrected cut geometry, 48 -> 56 holes.
    // Moved again by ENG-16/27 (owner-approved 2026-12-04): length law and energy correction, 56 -> 53 holes, 103.79 -> 98.76 kg.
    // Moved a third time by ENG-36 (re-approved by owner 2026-12-07, equal-arc contour spacing): 53 -> 48 holes, 98.76 -> 95.01 kg.
    // ENG-16 part 2 (spec-predicted): contour burden/spacing now follow the face area (2A-05 sec. 3.46, low end at 20 m2),
    // so this ~13 m2 face takes the tighter end of the interval: contour 13 -> 15, total 48 -> 50 holes, 95.01 -> 96.51 kg.
    // ENG-22 (NTNU incremental cut replaces the Holmberg quadrangle cut): 50 -> 43 holes. ENG-44 (lifters rounded to a whole number of holes, 2A-05 sec. 6.13): 43 -> 42 - PENDING owner approval.
    Assert(design.TotalHoles == 42, $"Expected NTNU hole count unaffected by the ENG-15B small-face DoED floor (target-only change); got {design.TotalHoles}, expected 42.");
    Assert(Math.Abs(design.TotalExplosiveKg - 75.08) < 0.5, $"Expected NTNU total charge unaffected by the ENG-15B small-face DoED floor (target-only change); got {design.TotalExplosiveKg:0.##} kg, expected ~75.08 kg (77.86 kg before ENG-44 lifter rounding, 77.26 kg before ENG-24 pull 0.91 -> 0.90, 96.51 kg before ENG-22, 95.01 kg before ENG-16 part 2, 98.76 kg before ENG-36, 103.79 kg before ENG-16/27).");
}

static DesignInput Eng20Input(double reliefDiaMm, int reliefCount)
{
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 5.0, 4.5, 3.0);
    input.EmptyHoleDiameter = reliefDiaMm;
    input.EmptyHoleCount = reliefCount;
    return input;
}

static double Eng20HoleDia(BlastDesign d) => d.Pattern.Holes.First(h => h.Group == HoleGroupType.Empty).Diameter;

static void Eng20DefaultReliefDiameterW131()
{
    BlastDesign d = DesignEngine.Calculate(Eng20Input(0, 1));
    Assert(d.Warnings.Any(w => w.Code == "W131" && w.Severity == WarningSeverity.Info), "ENG-20: expected Info W131 for default relief diameter.");
    Assert(d.MethodTrace.Any(t => t.Item == "Relief hole diameter (default)" && Math.Abs(t.Value - 102) < 1e-9), "ENG-20: expected the 102 mm default in the trace.");
    Assert(Math.Abs(Eng20HoleDia(d) - 102) < 1e-9, "ENG-20: expected 102 mm relief holes.");
    Assert(!d.Warnings.Any(w => w.Code is "W132" or "W133"), "ENG-20: default case must not raise W132/W133.");
}

static void Eng20SmallReliefDiameterW132()
{
    BlastDesign d = DesignEngine.Calculate(Eng20Input(64, 3));
    Assert(d.Warnings.Any(w => w.Code == "W132" && w.Severity == WarningSeverity.Warning), "ENG-20: expected W132 for a 64 mm relief hole.");
    Assert(Math.Abs(Eng20HoleDia(d) - 64) < 1e-9, $"ENG-20: 64 mm must be used as entered, got {Eng20HoleDia(d)}.");
    Assert(!d.Warnings.Any(w => w.Code == "W131"), "ENG-20: W131 only for the default.");
    Assert(!DesignEngine.Calculate(Eng20Input(89, 2)).Warnings.Any(w => w.Code == "W132"), "ENG-20: no W132 at >= 76 mm.");
}

static void Eng20ReliefCountClampW133()
{
    BlastDesign d = DesignEngine.Calculate(Eng20Input(102, 6));
    Assert(d.Warnings.Any(w => w.Code == "W133" && w.Severity == WarningSeverity.Warning), "ENG-20: expected W133 for 6 relief holes.");
    Assert(d.Pattern.Holes.Count(h => h.Group == HoleGroupType.Empty) == 4, "ENG-20: expected the count clamped to 4.");
    Assert(d.MethodTrace.Any(t => t.Item == "Relief hole count (clamped)" && Math.Abs(t.Value - 4) < 1e-9), "ENG-20: expected the clamp in the trace.");
    Assert(!DesignEngine.Calculate(Eng20Input(102, 4)).Warnings.Any(w => w.Code == "W133"), "ENG-20: no W133 at exactly 4.");
}

static void Eng20D2OutOfRangeW134()
{
    BlastDesign small = DesignEngine.Calculate(Eng20Input(45, 1)); // D2 = 0.045 m < 0.05
    Assert(small.Warnings.Any(w => w.Code == "W134"), "ENG-20: expected W134 for D2 < 0.05 m.");
    BlastDesign large = DesignEngine.Calculate(Eng20Input(150, 4)); // D2 = 0.30 m > 0.25
    Assert(large.Warnings.Any(w => w.Code == "W134"), "ENG-20: expected W134 for D2 > 0.25 m.");
    Assert(!DesignEngine.Calculate(Eng20Input(102, 1)).Warnings.Any(w => w.Code == "W134"), "ENG-20: no W134 for D2 = 0.102 m.");
}

static void Eng15BLargeFaceNtnuGoverns()
{
    // ENG-15 Option B: above the 30 m2 small-face threshold, the hierarchy is unchanged - the
    // NTNU envelope alone is PRIMARY, even for a Class IV face where DoED Table 6-9 is at its
    // lowest column.
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 8.0, 7.2, 3.6);
    input.RockMassQualityClass = 4;
    input.QValue = 0;
    input.RMR = 0;
    input.SprClass = SprBlastability.Medium;
    BlastDesign design = DesignEngine.Calculate(input);
    Assert(design.FaceArea > 30.0, $"Expected a face above the small-face threshold (>30 m2), got {design.FaceArea:0.##} m2.");
    Assert(!design.MethodTrace.Any(t => t.Item.StartsWith("Specific charge target (primary, max(NTNU envelope, DoED Table 6-9 rock class) on small face)", StringComparison.Ordinal)),
        "Expected the small-face floor to NOT engage above 30 m2.");
    DesignTraceEntry? ntnuEntry = design.MethodTrace.SingleOrDefault(t => t.Item == "Specific charge target (primary, NTNU envelope)");
    Assert(ntnuEntry is not null, "Expected the plain NTNU envelope trace entry to be present.");
}

static void NtnuNonCutChargingFollowsSection42UncagedLength()
{
    // ENG-11: NTNU 2A-05 sec. 4.2 - UL = 0.1*lh (invert/lifter), UL = 0.3*lh (contour/easers/wall),
    // remaining length loaded as a single full cartridge-column charge (no DoED bottom-concentration
    // bump). Full-column charge = qFull * chargeable length under default (1.0) multipliers.
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    BlastDesign design = DesignEngine.Calculate(input);
    // Fully coupled linear charge concentration (kg/m), same formula as the internal
    // PatternLayoutUtil.LinearCharge (not accessible from this test assembly).
    double dc = input.ExplosiveSnapshot.CartridgeDiameter / 1000.0;
    double qFull = input.ExplosiveSnapshot.Density * Math.PI * dc * dc / 4.0;

    foreach (BlastHole hole in design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter && !h.IsEmpty))
    {
        Assert(Math.Abs(hole.StemLength - 0.1 * hole.Length) < 0.03,
            $"NTNU lifter hole {hole.HoleId}: expected stem ~0.1*L ({0.1 * hole.Length:0.###}), got {hole.StemLength:0.###}.");
    }

    IEnumerable<BlastHole> easerAndStoping = design.Pattern.Holes.Where(h =>
        !h.IsEmpty && (h.Group == HoleGroupType.Stoping ||
            (h.Group == HoleGroupType.Auxiliary && !h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase))));
    Assert(easerAndStoping.Any(), "Expected at least one stoping/easer hole in the NTNU design under test.");
    foreach (BlastHole hole in easerAndStoping)
    {
        double expectedStem = 0.3 * hole.Length;
        double expectedCharge = qFull * (hole.Length - expectedStem);
        Assert(Math.Abs(hole.StemLength - expectedStem) < 0.03,
            $"NTNU stoping/easer hole {hole.HoleId}: expected stem ~0.3*L ({expectedStem:0.###}), got {hole.StemLength:0.###}.");
        Assert(Math.Abs(hole.ChargeKg - expectedCharge) < 0.15,
            $"NTNU stoping/easer hole {hole.HoleId}: expected charge ~qFull*0.7*L ({expectedCharge:0.###} kg), got {hole.ChargeKg:0.###} kg.");
    }

    foreach (BlastHole hole in design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour && !h.IsEmpty))
    {
        Assert(Math.Abs(hole.StemLength - 0.3 * hole.Length) < 0.03,
            $"NTNU contour hole {hole.HoleId}: expected stem ~0.3*L ({0.3 * hole.Length:0.###}), got {hole.StemLength:0.###}.");
    }

    Assert(design.MethodTrace.Any(t => t.Source.Contains("NTNU 2A-05", StringComparison.OrdinalIgnoreCase) &&
                                      t.Source.Contains("sec. 4.2", StringComparison.OrdinalIgnoreCase)),
        "Expected MethodTrace to cite NTNU 2A-05 sec. 4.2 for the new per-zone charging.");
}

static void VCutPerHoleChargesUnchangedByNtnuChargingChange()
{
    // ENG-11 must only touch the NTNU (parallel-cut) path - the V-cut/Swedish-Holmberg path
    // legitimately uses DoED Table 3-26 and must stay byte-identical. Snapshot a few representative
    // per-hole charges (kg) taken from the engine BEFORE the ENG-11 edit.
    DesignInput input = OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    // The snapshot predates Auto -> SmoothBlasting (2026-12); pin the DoED roof rule it was taken with.
    input.ContourChargingMode = ContourChargingMode.DoedPractice;
    BlastDesign design = DesignEngine.Calculate(input);

    double totalCharge = design.Pattern.Holes.Where(h => !h.IsEmpty).Sum(h => h.ChargeKg);
    Assert(Math.Abs(totalCharge - Eng11Snapshot.VCutTotalChargeKg) < 0.01,
        $"V-cut total charge must stay byte-identical after ENG-11 (NTNU-only change): expected {Eng11Snapshot.VCutTotalChargeKg:0.###} kg, got {totalCharge:0.###} kg.");
    Assert(Math.Abs(design.SpecificCharge - Eng11Snapshot.VCutSpecificCharge) < 0.001,
        $"V-cut specific charge must stay byte-identical after ENG-11: expected {Eng11Snapshot.VCutSpecificCharge:0.000000}, got {design.SpecificCharge:0.000000}.");
}


static void V4RockClassesReachEngine()
{
    Assert(BlastabilityMapper.RockClassFromQ(41) == 1, "Q > 40 must resolve to Class I.");
    Assert(BlastabilityMapper.RockClassFromQ(40) == 2, "Q = 40 must resolve to Class II.");
    Assert(BlastabilityMapper.RockClassFromQ(10) == 2, "Q = 10 must resolve to Class II.");
    Assert(BlastabilityMapper.RockClassFromQ(1) == 3, "Q = 1 must resolve to Class III.");
    Assert(BlastabilityMapper.RockClassFromQ(0.1) == 4, "Q = 0.1 must resolve to Class IV.");
    Assert(BlastabilityMapper.RockClassFromQ(0.01) == 5, "Q = 0.01 must resolve to Class V.");
    Assert(BlastabilityMapper.RockClassFromQ(0.009) == 6, "Q < 0.01 must resolve to Class VI.");
    Assert(BlastabilityMapper.RockClassFromRmr(81) == 1, "RMR > 80 must resolve to Class I.");
    Assert(BlastabilityMapper.RockClassFromRmr(80) == 2, "RMR = 80 must resolve to Class II.");
    Assert(BlastabilityMapper.RockClassFromRmr(60) == 2, "RMR = 60 must resolve to Class II.");
    Assert(BlastabilityMapper.RockClassFromRmr(40) == 3, "RMR = 40 must resolve to Class III.");
    Assert(BlastabilityMapper.RockClassFromRmr(20) == 4, "RMR = 20 must resolve to Class IV.");
    Assert(BlastabilityMapper.RockClassFromRmr(10) == 5, "RMR = 10 must resolve to Class V.");
    Assert(BlastabilityMapper.RockClassFromRmr(9) == 6, "RMR < 10 must resolve to Class VI.");

    DesignInput input = CompactInput(CutMethod.Wedge);
    input.RockMassQualityClass = 6;
    input.QValue = 0;
    input.RMR = 0;
    input.SprClass = SprBlastability.Medium;
    BlastDesign design = DesignEngine.Calculate(input);
    Assert(design.Input.RockMassQualityClass == 6, "Explicit Class VI was not preserved by the calculation dispatcher.");
    Assert(design.Input.SprClass == SprBlastability.Good,
        "Class VI must derive Good/low charge-demand blastability for the calculation chain.");
    Assert(design.Warnings.Any(w => w.Code == "W116" && w.Severity == WarningSeverity.Error),
        "Class VI must emit the escalated W116 senior-review advisory.");
    Assert(design.MethodTrace.Any(t => t.Item.Contains("Rock mass quality class", StringComparison.OrdinalIgnoreCase) &&
                                       t.Value == 6),
        "Method trace must record resolved Class VI.");
    // FABLE5 S1c: DoED Table 6-9 is no longer the specific-charge TARGET for either cut method
    // (it's a WARN-only quantity-estimation cross-check now), so this no longer lives on a
    // "specific charge target" trace item - it's its own reference entry.
    Assert(design.MethodTrace.Any(t => t.Item.Contains("DoED", StringComparison.OrdinalIgnoreCase) &&
                                       (t.Formula.Contains("Class V", StringComparison.OrdinalIgnoreCase) ||
                                        t.Source.Contains("Table 6-9", StringComparison.OrdinalIgnoreCase))),
        "Class VI must trace its conservative DoED Class V powder-factor basis.");
}

static void VibrationLimitCatalogEntriesHaveCitations()
{
    Assert(VibrationLimitCatalog.Entries.Count >= 3, "Expected DoED Table 4-2 distance-based PPV entries.");
    Assert(VibrationLimitCatalog.Entries.All(e =>
            e.RecommendedPpvLimitMmPerSec > 0 &&
            !string.IsNullOrWhiteSpace(e.Citation) &&
            !string.IsNullOrWhiteSpace(e.Source)),
        "Expected every PPV limit entry to carry a positive limit and citation.");
    Assert(VibrationLimitCatalog.Entries.Any(e => e.StructureType.Contains("Surface dwelling", StringComparison.OrdinalIgnoreCase)),
        "Expected the DoED distance-based entries to cover surface dwelling / nearby infrastructure use.");
    foreach (string requested in new[] { "Lined tunnel", "Unlined rock", "Powerhouse", "Portal slope" })
    {
        Assert(VibrationLimitCatalog.OmittedEntries.Any(e =>
                e.RequestedStructureType.Equals(requested, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(e.Reason) &&
                !string.IsNullOrWhiteSpace(e.CheckedSource)),
            $"Expected a documented omission for {requested}.");
    }
}

static void CompactAutoRecommendationPrefersVCut()
{
    CutRecommendationResult recommendation = DesignEngine.RecommendCut(CompactInput(CutMethod.Auto));
    Assert(recommendation.RecommendedMethod == CutMethod.Wedge,
        $"Expected compact Auto recommendation to prefer V-cut, got {recommendation.RecommendedMethod}.");
    Assert(recommendation.Scores.Any(s =>
            s.Method == CutMethod.BurnParallel &&
            s.Reason.Contains("small face below about 15 m2", StringComparison.OrdinalIgnoreCase)),
        "Expected parallel-cut score note to mention the compact-face NTNU target warning.");
}

static void PredictedOutcomesAttachedOnceForStrictMethods()
{
    BlastDesign ntnu = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    BlastDesign vcut = DesignEngine.Calculate(OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.DShapeTunnel, 3.8, 3.8, 1.9));

    AssertPredictedOutcome(ntnu, "NTNU");
    AssertPredictedOutcome(vcut, "V-cut");
}

static void HolmbergPerssonDamageUsesSegmentedCharges()
{
    DesignInput baselineInput = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU,
        GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    BlastDesign baseline = DesignEngine.Calculate(baselineInput);

    Assert(baseline.PredictedOutcomes.Damage.GroupRadii.Count >= 4,
        "Expected damage radii for the charged cut, production, contour, and lifter groups.");
    Assert(baseline.PredictedOutcomes.Damage.GroupRadii.All(g => g.DamageRadiusM >= 0 && g.EvaluatedHoleCount > 0),
        "Expected every group damage result to identify evaluated charged holes.");
    DesignTraceEntry contourTrace = baseline.MethodTrace.Single(t => t.Item == "Predicted contour damage radius");
    Assert(contourTrace.Formula.Contains("segmented", StringComparison.OrdinalIgnoreCase),
        "Expected the contour damage trace to identify the segmented cylindrical-charge solver.");
    Assert(contourTrace.Source.Contains("NIOSH DRIFT", StringComparison.OrdinalIgnoreCase),
        "Expected the damage trace to cite the NIOSH DRIFT source.");

    DesignInput higherThresholdInput = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU,
        GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    higherThresholdInput.DamageCriticalPpvMms = 1200;
    BlastDesign higherThreshold = DesignEngine.Calculate(higherThresholdInput);
    Assert(higherThreshold.PredictedOutcomes.Damage.ContourDamageRadiusM < baseline.PredictedOutcomes.Damage.ContourDamageRadiusM,
        "A higher critical PPV should reduce the predicted contour damage radius.");

    DesignInput higherNearFieldKInput = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU,
        GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    higherNearFieldKInput.DamagePpvConstantK = 1.0;
    BlastDesign higherNearFieldK = DesignEngine.Calculate(higherNearFieldKInput);
    Assert(higherNearFieldK.PredictedOutcomes.Damage.ContourDamageRadiusM > baseline.PredictedOutcomes.Damage.ContourDamageRadiusM,
        "A higher near-field k should increase the predicted contour damage radius.");
    Assert(Math.Abs(higherNearFieldK.PpvEstimate - baseline.PpvEstimate) <= 0.001,
        "Near-field damage constants must not change the far-field receptor PPV estimate.");
}

static void VibrationRegressionRecoversKnownSiteLaw()
{
    const double expectedK = 650.0;
    const double expectedAlpha = 1.55;
    (double Distance, double Charge)[] cases = [(25, 2), (40, 3), (65, 5), (90, 7), (130, 9)];
    List<VibrationTestRecord> rows = [.. cases.Select(c => new VibrationTestRecord
    {
        DistanceM = c.Distance,
        ChargePerDelayKg = c.Charge,
        MeasuredPpvMms = expectedK * Math.Pow(c.Distance / Math.Sqrt(c.Charge), -expectedAlpha)
    })];

    VibrationRegressionResult result = VibrationRegression.Fit(rows);
    Assert(result.IsValid, $"Expected a valid vibration regression, got: {result.Message}");
    Assert(Math.Abs(result.SiteConstantK - expectedK) <= 0.1,
        $"Expected K={expectedK}, got {result.SiteConstantK}.");
    Assert(Math.Abs(result.AttenuationAlpha - expectedAlpha) <= 0.001,
        $"Expected alpha={expectedAlpha}, got {result.AttenuationAlpha}.");
    Assert(result.RSquared >= 0.9999, $"Expected R2 near 1.0, got {result.RSquared}.");
    Assert(!VibrationRegression.Fit(rows.Take(2)).IsValid,
        "Expected fewer than three records to be rejected.");
}

static void PpvChargeLimitTraceUsesScaledDistanceInverse()
{
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    input.PpvLimit = 5.0;
    input.VibrationDistance = 25.0;
    input.PpvSiteConstantK = 700.0;
    input.PpvAttenuationAlpha = 1.6;

    BlastDesign design = DesignEngine.Calculate(input);
    DesignTraceEntry? trace = design.MethodTrace.SingleOrDefault(t => t.Item.Equals("PPV allowable charge per delay", StringComparison.OrdinalIgnoreCase));
    Assert(trace is not null, "Expected one 'PPV allowable charge per delay' trace entry.");
    double expected = Math.Round(input.VibrationDistance * input.VibrationDistance * Math.Pow(input.PpvLimit / input.PpvSiteConstantK, 2.0 / input.PpvAttenuationAlpha), 3);

    Assert(Math.Abs(trace!.Value - expected) <= 0.001,
        $"Expected PPV allowable charge {expected:0.###} kg, got {trace.Value:0.###} kg.");
    Assert(trace.Formula.Contains("Q_allow", StringComparison.OrdinalIgnoreCase),
        "Expected PPV allowable-charge trace to show the inverse formula.");
    DesignWarning? warning = design.Warnings.SingleOrDefault(w => w.Code == "W013");
    Assert(warning is not null, "Expected W013 when the PPV estimate exceeds the entered limit.");
    Assert(warning!.Recommendation.Contains($"{expected:0.##}", StringComparison.OrdinalIgnoreCase),
        $"Expected W013 recommendation to include allowable charge {expected:0.##} kg, got '{warning.Recommendation}'.");
}

static void StrictMethodsEmitDesignModelTrace()
{
    BlastDesign ntnu = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    BlastDesign vcut = DesignEngine.Calculate(OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.DShapeTunnel, 3.8, 3.8, 1.9));

    AssertModelTrace(ntnu, "NTNU", "Zare");
    AssertModelTrace(vcut, "Swedish/Langefors", "Holmberg");
}

static void NtnuRespectsRequestedAdvanceUntilReliefLimit()
{
    foreach (double requestedAdvance in new[] { 1.8, 2.5, 3.0, 3.8 })
    {
        BlastDesign design = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, requestedAdvance));
        Assert(Math.Abs(design.Input.Advance - requestedAdvance) <= 0.02,
            $"NTNU should not exceed requested advance {requestedAdvance:0.##} m when relief-hole capability is adequate; got {design.Input.Advance:0.###} m.");
        AssertTraceOnce(design, "Requested advance", $"NTNU requested advance {requestedAdvance:0.##}");
        AssertTraceOnce(design, "Theoretical pull from empty-hole diameter", $"NTNU requested advance {requestedAdvance:0.##}");
    }

    BlastDesign limited = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 5.0));
    Assert(limited.Input.Advance < 5.0,
        $"NTNU should cap requested 5.0 m advance to relief-hole/practical capability, got {limited.Input.Advance:0.###} m.");
    Assert(limited.Warnings.Any(w => w.Code == "W111"), "Expected W111 when NTNU requested advance is capped.");
}

static void StrictMethodsWarnWhenRequestedAdvanceIsCapped()
{
    BlastDesign ntnu = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 5.0));
    Assert(ntnu.Warnings.Any(w => w.Code == "W111"),
        "Expected NTNU W111 when requested advance exceeds relief-hole/practical capability.");
    Assert(ntnu.Input.Advance < 5.0, "Expected NTNU capped advance to be shorter than requested 5.0 m.");

    // Half-width advance cap applies to the textbook wide V only (ENG-1: the near-parallel field V
    // drills full depth on small faces, see FieldVCutKeepsFullRoundOnSmallFaces).
    DesignInput wideV = OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.DShapeTunnel, 3.8, 3.8, 3.0);
    wideV.VCutStyle = VCutStyle.WideApex;
    BlastDesign vcut = DesignEngine.Calculate(wideV);
    Assert(vcut.Warnings.Any(w => w.Code == "W112"),
        "Expected V-cut W112 when requested advance exceeds half-heading-width geometry.");
    Assert(vcut.Input.Advance <= 0.5 * vcut.Input.Width + 0.02,
        "Expected V-cut capped advance to respect half-heading-width limit.");
    AssertTraceOnce(vcut, "Requested advance", "V-cut capped advance");
}

static void DoedStopingChargeCheckSkipsOutOfRangeBurden()
{
    // ENG-29: W105 is retired; Table 3-27 is the cut-square chart, so the stoping charge is recorded but not compared.
    BlastDesign design = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    DesignTraceEntry check = design.MethodTrace.First(t => t.Item.Equals("DoED Table 3-27 stoping charge check", StringComparison.OrdinalIgnoreCase));
    Assert(check.Formula.Contains("not compared", StringComparison.OrdinalIgnoreCase),
        $"Expected the Table 3-27 trace formula to say the table is not compared, got '{check.Formula}'.");
    Assert(!design.Warnings.Any(w => w.Code == "W105"), "W105 is retired and must never be raised.");
}

static void DoedPowderFactorWarningUsesRockClassWhenAvailable()
{
    BlastDesign design = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    DesignTraceEntry basis = design.MethodTrace.Single(t => t.Item.Equals("DoED Table 6-9 quantity-estimation reference (WARN-only, not the target)", StringComparison.OrdinalIgnoreCase));
    Assert(basis.Formula.Contains("rock class 3 from Q=4", StringComparison.OrdinalIgnoreCase),
        $"Expected DoED powder-factor basis to use Q-derived rock class, got '{basis.Formula}'.");
}

static void DoedHardRockLowSpecificChargeWarningClassIOnly()
{
    // ENG-15 Option A: Class I hard rock, ~12.9 m2 compact face - achieved SC (1.78 kg/m3) is
    // well below the DoED Table 6-9 Class I quantity-estimation reference (4.16 kg/m3) at this
    // area, so W115 must fire.
    DesignInput classIInput = CompactInput(CutMethod.BurnParallel);
    classIInput.RockMassQualityClass = 1;
    classIInput.QValue = 0;
    classIInput.RMR = 0;
    classIInput.SprClass = SprBlastability.Good;
    BlastDesign classI = DesignEngine.Calculate(classIInput);
    DesignWarning? warning = classI.Warnings.SingleOrDefault(w => w.Code == "W115");
    Assert(warning is not null,
        $"Expected W115 for Class I rock with SC={classI.SpecificCharge:0.###} kg/m3 well below the DoED Table 6-9 reference.");
    // Owner 2026-12-07: DoED is unverified, so the DoED-only W115 is an Info advisory.
    Assert(warning!.Severity == WarningSeverity.Info, "Expected W115 to be Info severity (DoED-only advisory).");
    Assert(warning.Message.Contains("Class I", StringComparison.Ordinal) && warning.Message.Contains("DoED Nepal Table 6-9", StringComparison.Ordinal),
        $"Expected W115 message to cite Class I and DoED Table 6-9, got '{warning.Message}'.");
    Assert(classI.MethodTrace.Any(t => t.Item.Contains("DoED hard-rock low specific-charge review", StringComparison.OrdinalIgnoreCase) &&
                                        t.Source.Contains("DoED", StringComparison.OrdinalIgnoreCase) &&
                                        !t.Source.Contains("field practice", StringComparison.OrdinalIgnoreCase)),
        "ENG-25/OD-8: expected a MethodTrace entry citing DoED Table 6-9 only (withdrawn field-practice basis removed).");
    Assert(!warning.Recommendation.Contains("kg/m3 on small faces", StringComparison.Ordinal),
        "ENG-25/OD-8: W115 must not cite the withdrawn field-practice basis.");

    // Class III on the same compact face should NOT trigger W115 (achieved SC is close to the
    // Class III DoED reference at this area).
    DesignInput classIIIInput = CompactInput(CutMethod.BurnParallel);
    classIIIInput.RockMassQualityClass = 3;
    classIIIInput.QValue = 0;
    classIIIInput.RMR = 0;
    classIIIInput.SprClass = SprBlastability.Medium;
    BlastDesign classIII = DesignEngine.Calculate(classIIIInput);
    Assert(!classIII.Warnings.Any(w => w.Code == "W115"),
        $"Expected no W115 for Class III rock, SC={classIII.SpecificCharge:0.###} kg/m3.");
}

static void QAndRmrConsistencyWarningIsEmittedOnlyForLargeClassMismatch()
{
    BlastDesign consistent = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    Assert(!consistent.Warnings.Any(w => w.Code == "W113"),
        "Expected no W113 when Q and RMR both map to DoED class III.");

    DesignInput conflictingInput = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    conflictingInput.QValue = 0.05; // DoED class V
    conflictingInput.RMR = 70;      // DoED class II
    BlastDesign conflicting = DesignEngine.Calculate(conflictingInput);
    Assert(conflicting.Warnings.Any(w => w.Code == "W113"),
        "Expected W113 when Q and RMR differ by at least two DoED rock-class steps.");
    AssertTraceOnce(conflicting, "DoED Q/RMR rock-class consistency", "Q/RMR mismatch");
}

static void StrictMethodsCrossValidateProductionShapesAndPullLengths()
{
    (GeometryType Shape, double W, double H)[] shapes =
    [
        (GeometryType.DShapeTunnel, 3.8, 3.8),
        (GeometryType.CircularTunnel, 4.5, 4.5),
        (GeometryType.CircularHorseshoeTunnel, 6.4, 6.15),
        (GeometryType.HorseshoeTunnel, 6.4, 6.15),
        (GeometryType.CurvedHorseshoeTunnel, 7.0, 6.8)
    ];

    foreach ((GeometryType shape, double width, double height) in shapes)
    {
        foreach (double requestedAdvance in new[] { 1.8, 3.0 })
        {
            foreach (CutMethod cut in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
            {
                BlastDesign design = DesignEngine.Calculate(ShapeInput(shape, width, height, requestedAdvance, cut));
                string label = $"{cut} {shape} {width:0.##}x{height:0.##} advance {requestedAdvance:0.##}";
                Assert(design.TotalHoles >= 12, $"{label}: expected enough holes for a real tunnel pattern, got {design.TotalHoles}.");
                Assert(design.Pattern.Holes.Count(h => !h.IsEmpty && h.ChargeKg > 0) >= 10, $"{label}: expected charged holes.");
                // Upper bound widened after the NTNU Table 2 catalog fix (P1): very small faces at
                // short NTNU rounds legitimately land near the top of this broad sanity band once
                // Kbl-scaled catalog burdens shrink at short drilled length; see the compact-face
                // residual noted in CompactNtnuEmitsW106 and SESSION_HANDOFF.md.
                Assert(design.SpecificCharge is > 0.45 and < 4.10,
                    $"{label}: specific charge {design.SpecificCharge:0.###} kg/m3 outside broad tunnel validation range.");
                Assert(design.Input.Advance <= requestedAdvance + 0.02,
                    $"{label}: computed advance {design.Input.Advance:0.###} m should not exceed requested {requestedAdvance:0.###} m.");
                if (cut == CutMethod.Wedge && !VCutMethodEngine.UsedFieldStyle(design))
                {
                    Assert(design.Input.Advance <= 0.5 * width + 0.02,
                        $"{label}: V-cut advance should not exceed half the tunnel width.");
                }

                AssertTraceOnce(design, "MethodModel", label);
                AssertCollarsInsideSection(design, label);
                AssertMirrorSymmetry(design, label);
                AssertDelayLabels(design, label);
            }
        }
    }
}

static void AssertModelTrace(BlastDesign design, string modelText, string sourceText)
{
    DesignTraceEntry trace = design.MethodTrace.SingleOrDefault(t => t.Item.Equals("MethodModel", StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"Expected one MethodModel trace entry for {modelText}.");
    Assert(trace.Formula.Contains(modelText, StringComparison.OrdinalIgnoreCase),
        $"Expected MethodModel formula to mention {modelText}, got '{trace.Formula}'.");
    Assert(trace.Source.Contains(sourceText, StringComparison.OrdinalIgnoreCase),
        $"Expected MethodModel source to mention {sourceText}, got '{trace.Source}'.");
    Assert(BlastDesignMethodCatalog.DesignModelLine(design).Contains(sourceText, StringComparison.OrdinalIgnoreCase),
        "Expected design model line to come from MethodModel trace source.");
}

static void AssertPredictedOutcome(BlastDesign design, string label)
{
    Assert(design.PredictedOutcomes.Fragmentation.P50M is > 0.05 and < 1.0,
        $"{label}: expected plausible Kuz-Ram P50, got {design.PredictedOutcomes.Fragmentation.P50M:0.###} m.");
    Assert(design.PredictedOutcomes.Fragmentation.P80M > design.PredictedOutcomes.Fragmentation.P50M,
        $"{label}: expected P80 to exceed P50.");
    Assert(design.PredictedOutcomes.Damage.ContourDamageRadiusM > 0,
        $"{label}: expected positive contour damage radius.");
    Assert(design.PredictedOutcomes.Damage.ContourBurdenM > 0,
        $"{label}: expected positive contour burden reference.");
    Assert(design.PredictedOutcomes.Vibration.PpvMms >= 0,
        $"{label}: expected non-negative PPV outcome.");
    Assert(design.PredictedOutcomes.Fragmentation.FinesPercent < 20,
        $"{label}: expected normal tunnel design fines prediction below W110 threshold.");
    Assert(!design.Warnings.Any(w => w.Code == "W110"), $"{label}: normal tunnel design should not emit W110.");

    AssertTraceOnce(design, "Predicted rock factor A", label);
    AssertTraceOnce(design, "Predicted fragmentation P50", label);
    AssertTraceOnce(design, "Predicted fragmentation P80", label);
    AssertTraceOnce(design, "Predicted contour damage radius", label);
    AssertTraceOnce(design, "Predicted PPV outcome", label);
}

static void AssertTraceOnce(BlastDesign design, string item, string label)
{
    int count = design.MethodTrace.Count(t => t.Item.Equals(item, StringComparison.OrdinalIgnoreCase));
    Assert(count == 1, $"{label}: expected one '{item}' trace entry, got {count}.");
}

static void StrictMethodPatternsPreserveLayoutInvariants()
{
    (string Label, DesignInput Input)[] cases =
    [
        ("NTNU horseshoe 6.4x6.15", OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0)),
        ("NTNU horseshoe 10x8", OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 10.0, 8.0, 3.5)),
        ("V-cut horseshoe 6.4x6.15", OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 6.4, 6.15, 2.2)),
        ("V-cut inverted-D 3.8x3.8", OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.DShapeTunnel, 3.8, 3.8, 1.9))
    ];

    foreach ((string label, DesignInput input) in cases)
    {
        BlastDesign design = DesignEngine.Calculate(input);
        PatternQualityReport report = PatternQualityAnalyzer.Analyze(design);
        Assert(report.IsAcceptable, $"{label}: pattern quality issues: {string.Join("; ", report.Issues)}");
        Assert(report.TotalHoles == design.TotalHoles, $"{label}: quality report total holes mismatch.");
        Assert(report.ChargedHoles == design.Pattern.Holes.Count(h => !h.IsEmpty && h.ChargeKg > 0), $"{label}: quality report charged holes mismatch.");
        Assert(!design.Warnings.Any(w => w.Code == "W109"), $"{label}: acceptable pattern should not emit W109.");
        AssertTraceOnce(design, "Pattern quality max mirror error", label);
        AssertTraceOnce(design, "Pattern quality delay group count", label);
        AssertTraceOnce(design, "Pattern quality max delay-group charge", label);
        AssertTraceOnce(design, "Pattern quality stoping cut-footprint intrusions", label);
        AssertTraceOnce(design, "Pattern quality stoping row count", label);
        AssertTraceOnce(design, "Pattern quality max interior coverage gap", label);
        AssertTraceOnce(design, "Pattern quality interior coverage ratio", label);
        AssertTraceOnce(design, "Pattern quality min stoping in-row spacing ratio", label);
        AssertTraceOnce(design, "Pattern quality max stoping in-row spacing ratio", label);
        AssertTraceOnce(design, "Pattern quality max stoping in-row spacing spread", label);
        AssertTraceOnce(design, "Pattern quality issue count", label);
        AssertTraceOnce(design, "DoED Table 6-9 quantity-estimation reference (WARN-only, not the target)", label);
        if (design.Pattern.Holes.Any(h => h.Group == HoleGroupType.Stoping))
        {
            AssertTraceOnce(design, "DoED Table 3-27 stoping charge check", label);
            AssertTraceOnce(design, "DoED Table 3-27 stoping charge deviation", label);
        }
        Assert(report.DelayGroupCount > 0, $"{label}: expected at least one charged delay group.");
        Assert(report.MaxDelayGroupChargeKg > 0, $"{label}: expected positive maximum delay-group charge.");
        Assert(report.DelayGroupsOverLimitCount == 0, $"{label}: expected no delay group over MaxChargePerDelay.");
        Assert(report.StopingCutFootprintIntrusionCount == 0,
            $"{label}: {report.StopingCutFootprintIntrusionCount} stoping hole(s) intrude into the cut development footprint.");
        Assert(report.InteriorCoverageSampleCount > 0, $"{label}: expected sampled production-zone coverage points.");
        Assert(report.InteriorCoverageRatio <= 1.25,
            $"{label}: interior coverage gap ratio {report.InteriorCoverageRatio:0.###} exceeds 1.25.");
        Assert(report.LifterFloorSpanRatio >= 0.90,
            $"{label}: lifter floor span ratio {report.LifterFloorSpanRatio:0.###} is below 90%.");
        if (report.StopingInRowGapCount > 0)
        {
            Assert(report.MinStopingInRowSpacingRatio >= 0.45,
                $"{label}: minimum stoping in-row spacing ratio {report.MinStopingInRowSpacingRatio:0.###} is too low.");
            Assert(report.MaxStopingInRowSpacingRatio <= 1.35,
                $"{label}: maximum stoping in-row spacing ratio {report.MaxStopingInRowSpacingRatio:0.###} is too high.");
            Assert(report.MaxStopingInRowSpacingSpread <= 1.35,
                $"{label}: stoping in-row spacing spread {report.MaxStopingInRowSpacingSpread:0.###} is too high.");
        }
        if (report.StopingRowCount >= 3)
        {
            Assert(report.MaxStopingRowPitchM <= Math.Max(0.1, report.MedianStopingRowPitchM * 2.10),
                $"{label}: stoping row pitch too uneven ({report.MinStopingRowPitchM:0.###}-{report.MaxStopingRowPitchM:0.###} m).");
        }
        AssertCollarsInsideSection(design, label);
        AssertMirrorSymmetry(design, label);
        AssertDelayLabels(design, label);
        if (design.CutMethodUsed == CutMethod.Wedge)
        {
            AssertCompactVCut(design, label);
            (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(design);
            Assert(report.VCutOutermostApexDeg >= apexMin - 0.1 && report.VCutOutermostApexDeg <= apexMax + 0.1,
                $"{label}: V-cut outermost pair apex {report.VCutOutermostApexDeg:0.#} deg outside [{apexMin:0},{apexMax:0}].");
        }
    }
}

static void StrictMethodsSweepRockClassGeometryAndCut()
{
    (string Label, GeometryType Geometry, double Width, double Height, double Advance)[] headings =
    [
        ("Compact inverted-D 3.8x3.8", GeometryType.DShapeTunnel, 3.8, 3.8, 1.8),
        ("Hydropower adit horseshoe 6.4x6.15", GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0),
        ("FR-01-style HRT horseshoe about 50m2", GeometryType.HorseshoeTunnel, 8.0, 7.2, 3.0),
        ("Large horseshoe 10x8", GeometryType.HorseshoeTunnel, 10.0, 8.0, 3.5)
    ];
    (string Label, CutMethod Cut, BlastDesignMethod Method)[] methods =
    [
        ("NTNU parallel", CutMethod.BurnParallel, BlastDesignMethod.NTNU),
        ("Swedish V-cut", CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom)
    ];
    SprBlastability[] classes = [SprBlastability.Good, SprBlastability.Medium, SprBlastability.Poor];

    foreach ((string heading, GeometryType geometry, double width, double height, double advance) in headings)
    foreach ((string methodLabel, CutMethod cut, BlastDesignMethod method) in methods)
    foreach (SprBlastability spr in classes)
    {
        DesignInput input = OutcomeInput(cut, method, geometry, width, height, advance);
        input.SprClass = spr;
        input.RockType = spr == SprBlastability.Poor ? RockType.Gneiss :
            spr == SprBlastability.Medium ? RockType.Schist : RockType.Phyllite;
        input.QValue = spr == SprBlastability.Poor ? 15 : spr == SprBlastability.Medium ? 4 : 0.8;
        input.RMR = spr == SprBlastability.Poor ? 72 : spr == SprBlastability.Medium ? 55 : 35;
        input.UCS = spr == SprBlastability.Poor ? 100 : spr == SprBlastability.Medium ? 60 : 30;

        BlastDesign design = DesignEngine.Calculate(input);
        PatternQualityReport report = PatternQualityAnalyzer.Analyze(design);
        string label = $"{heading} / {methodLabel} / {spr}";

        Assert(report.IsAcceptable, $"{label}: pattern quality issues: {string.Join("; ", report.Issues)}");
        Assert(!design.Warnings.Any(w => w.Code == "W109"), $"{label}: acceptable sweep pattern should not emit W109.");
        Assert(report.StopingCutFootprintIntrusionCount == 0, $"{label}: stoping intrudes into the cut footprint.");
        if (cut == CutMethod.Wedge)
        {
            (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(design);
            Assert(report.VCutOutermostApexDeg >= apexMin - 0.1 && report.VCutOutermostApexDeg <= apexMax + 0.1,
                $"{label}: V-cut outermost pair apex {report.VCutOutermostApexDeg:0.#} deg outside [{apexMin:0},{apexMax:0}].");
        }
        Assert(report.LifterFloorSpanRatio >= 0.90, $"{label}: lifter span {report.LifterFloorSpanRatio:0.###} is below 90%.");
        Assert(report.InteriorCoverageRatio <= 1.25, $"{label}: interior coverage ratio {report.InteriorCoverageRatio:0.###} exceeds 1.25.");
        // Upper bound widened after the NTNU Table 2 catalog fix (P1); see the note in
        // StrictMethodsCrossValidateProductionShapesAndPullLengths above.
        Assert(design.SpecificCharge is >= 0.45 and <= 4.10,
            $"{label}: specific charge {design.SpecificCharge:0.###} kg/m3 is outside broad tunnel validation bounds.");

        if (heading.Contains("FR-01-style", StringComparison.OrdinalIgnoreCase) &&
            cut == CutMethod.Wedge &&
            spr is SprBlastability.Medium or SprBlastability.Poor)
        {
            Assert(design.TotalHoles >= 75,
                $"{label}: expected a FR-01-style V-cut production round to retain at least 75 holes after the contour-parallel ring rewrite, got {design.TotalHoles}.");
            // Pattern geometry is judged independently from powder-factor calibration (unchanged).
            // FABLE5 S1c (2026-07-17): DoED Table 6-9 was retired as the specific-charge TARGET
            // (it's a WARN-only quantity-estimation cross-check now) - the V-cut path's PRIMARY
            // target is VCutFieldChargeCatalog (FR-01 + Lee 2002 field anchors), +/-30%. This exact
            // scenario used to sit below DoED's band (SC 0.847 vs DoED target 1.438, hence the old
            // W106) but sits comfortably inside the new field-anchor band (SC 0.847 vs target 1.1,
            // lo/hi 0.77/1.43) - confirmed by hand, not assumed. That is the S1c re-ranking working
            // as intended (its own brief predicted "near-misses dissolve - they were DoED-band
            // artifacts"), not a loosened test: the assertion now locks in the CORRECT absence of
            // a false-positive warning instead of a stale expectation of one.
            if (design.SpecificCharge < 0.94)
            {
                Assert(!design.Warnings.Any(w => w.Code == "W106"),
                    $"{label}: SC={design.SpecificCharge:0.###} kg/m3 should be inside the new V-cut field-anchor band (+/-30%) and must NOT re-trigger W106 - if it does, the S1c re-ranking regressed.");
            }
        }
    }
}

static void TracedChargingMatchesAppliedPatternPerZone()
{
    (string Label, CutMethod Cut, BlastDesignMethod Method)[] methods =
    [
        ("NTNU parallel", CutMethod.BurnParallel, BlastDesignMethod.NTNU),
        ("Swedish V-cut", CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom)
    ];
    ContourChargingMode[] contourModes =
    [
        ContourChargingMode.DoedPractice,
        ContourChargingMode.SmoothBlasting,
        ContourChargingMode.Nepal25mmPractice
    ];

    foreach ((string methodLabel, CutMethod cut, BlastDesignMethod method) in methods)
    foreach (ContourChargingMode contourMode in contourModes)
    {
        DesignInput input = OutcomeInput(cut, method, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
        input.ContourChargingMode = contourMode;
        BlastDesign design = DesignEngine.Calculate(input);
        string label = $"{methodLabel} / {contourMode}";

        AssertZoneChargeMatchesTrace(design, "Cut charging",
            design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut), label);
        AssertZoneChargeMatchesTrace(design, "Lifter charging",
            design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter), label);
        AssertZoneChargeMatchesTrace(design, "Stoping charging",
            design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping ||
                (h.Group == HoleGroupType.Auxiliary && !h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase))),
            label);
        AssertZoneChargeMatchesTrace(design, "Wall row charging",
            design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("second contour", StringComparison.OrdinalIgnoreCase)),
            label);
        AssertZoneChargeMatchesTrace(design, "Contour charging",
            design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour), label);
    }
}

static void CalculateDoesNotMutateInputAndIsIdempotent()
{
    JsonSerializerOptions options = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
    DesignInput original = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0);
    string beforeJson = JsonSerializer.Serialize(original, options);

    BlastDesign first = DesignEngine.Calculate(original);
    string afterFirstJson = JsonSerializer.Serialize(original, options);
    Assert(beforeJson == afterFirstJson, "Expected Calculate to leave the caller's DesignInput unchanged (FABLE5 F10).");

    BlastDesign second = DesignEngine.Calculate(original);
    string afterSecondJson = JsonSerializer.Serialize(original, options);
    Assert(beforeJson == afterSecondJson, "Expected a second Calculate call to also leave the caller's DesignInput unchanged.");

    Assert(Math.Abs(first.SpecificCharge - second.SpecificCharge) < 1e-9,
        $"Expected repeated Calculate calls to be idempotent (SpecificCharge {first.SpecificCharge:0.###} vs {second.SpecificCharge:0.###}).");
    Assert(first.TotalHoles == second.TotalHoles,
        $"Expected repeated Calculate calls to be idempotent (TotalHoles {first.TotalHoles} vs {second.TotalHoles}).");
    Assert(Math.Abs(first.Input.Advance - second.Input.Advance) < 1e-9,
        $"Expected repeated Calculate calls to be idempotent (resolved Advance {first.Input.Advance:0.###} vs {second.Input.Advance:0.###}).");
    Assert(first.Input.CutMethod == second.Input.CutMethod && first.Input.BlastDesignMethod == second.Input.BlastDesignMethod,
        "Expected repeated Calculate calls to resolve the same CutMethod/BlastDesignMethod.");
}

/// <summary>
/// FABLE5 P9 item 1: a .nbdproj file shaped like the pre-FABLE5 (Version "1.0") schema - missing
/// every field added since (ContourChargingMode, SpecificHole/ChargeConcentration, FieldResult
/// reconciliation fields) and carrying fields since retired (DesignInput.RockConstantC, removed
/// in P5; DesignInput.GSI and NepalRockUnit.GSI, removed in S9 (b)) as unknown-property noise -
/// must load without throwing, with sensible defaults for the new fields and the retired fields
/// silently ignored.
/// </summary>
static void ProjectSchemaMigratesFromV1ShapedFile()
{
    const string v1ShapedJson = """
    {
      "Format": "nbdproj",
      "Version": "1.0",
      "ExportedAt": "2026-06-01T00:00:00Z",
      "Project": { "ProjectName": "Migration Test", "TunnelName": "Adit 1" },
      "Designs": [
        {
          "Input": {
            "ProjectName": "Migration Test",
            "TunnelName": "Adit 1",
            "RockConstantC": 0.4,
            "GSI": 55,
            "RMR": 52,
            "Advance": 3.0,
            "Width": 6.4,
            "Height": 6.15
          },
          "TotalHoles": 82,
          "SpecificCharge": 1.456
        }
      ],
      "NepalRockUnits": [
        { "Id": 1, "GeologicalUnit": "Legacy unit", "RMR": 50, "QValue": 3, "GSI": 48 }
      ],
      "FieldResults": [
        { "FieldResultId": 1, "BlastRoundId": 1, "ActualAdvance": 2.9, "PlannedAdvance": 3.0 }
      ]
    }
    """;

    string tempPath = Path.Combine(Path.GetTempPath(), $"nbd_migration_test_{Guid.NewGuid():N}.nbdproj");
    try
    {
        File.WriteAllText(tempPath, v1ShapedJson);
        LocalProjectStore store = new();
        ProjectDocument document = store.LoadProjectAsync(tempPath).GetAwaiter().GetResult();

        Assert(document.Project.ProjectName == "Migration Test", "Expected project name to load from the v1-shaped file.");
        Assert(document.Designs.Count == 1, "Expected one design to load from the v1-shaped file.");
        BlastDesign design = document.Designs[0];
        Assert(Math.Abs(design.Input.Advance - 3.0) < 1e-9, "Expected Advance to load from the v1-shaped file.");
        Assert(design.SpecificHole == 0, "Expected SpecificHole (added after v1.0) to default to 0 on an old file, not throw.");
        Assert(design.ChargeConcentration == 0, "Expected ChargeConcentration (added after v1.0) to default to 0 on an old file, not throw.");
        Assert(design.Input.ContourChargingMode == ContourChargingMode.DoedPractice,
            "Expected ContourChargingMode (added after v1.0) to default to DoedPractice on an old file.");

        Assert(document.Designs[0].Input.RMR == 52, "Expected RMR to load from the v1-shaped file (alongside the now-ignored GSI property).");
        Assert(document.NepalRockUnits.Count == 1 && document.NepalRockUnits[0].RMR == 50,
            "Expected the legacy NepalRockUnit to load even though it carries a retired GSI column.");

        Assert(document.FieldResults.Count == 1, "Expected one field result to load from the v1-shaped file.");
        FieldResult result = document.FieldResults[0];
        Assert(Math.Abs(result.ActualAdvance - 2.9) < 1e-9, "Expected ActualAdvance to load from the v1-shaped file.");
        Assert(result.IssuedExplosiveKg == 0, "Expected IssuedExplosiveKg (added after v1.0) to default to 0 on an old file, not throw.");
    }
    finally
    {
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }
}

/// <summary>FABLE5 W2 item 6: a genuine save-then-load round trip through LocalProjectStore (the
/// existing migration test above only ever loads a hand-built JSON string - it never exercises
/// SaveProjectAsync). Builds a ProjectDocument with a design, a field result, and one appended
/// DesignSnapshotRecord (W2 item 2), saves it, reloads it into a fresh object, and checks the
/// values survive the JSON round trip including the NaN-default dip fields (AGENTS.md pitfall #3).</summary>
static void ProjectStoreRoundTripsSaveThenLoad()
{
    ProjectDocument original = new();
    original.Project.ProjectName = "Round Trip Test";
    original.Project.TunnelName = "Adit RT";
    BlastDesign design = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    original.Designs.Add(design);
    DesignSnapshotService.AppendSnapshot(original, design, DesignSnapshotReason.Computed);
    original.FieldResults.Add(new FieldResult
    {
        BlastRoundId = 1,
        Chainage = "CH 0+120",
        ActualAdvance = 2.85,
        PlannedAdvance = 3.0,
        IssuedExplosiveKg = 120.5,
        DominantDipDirectionDeg = double.NaN,
        DominantDipAngleDeg = double.NaN
    });

    string tempPath = Path.Combine(Path.GetTempPath(), $"nbd_roundtrip_test_{Guid.NewGuid():N}.nbdproj");
    try
    {
        LocalProjectStore store = new();
        store.SaveProjectAsync(tempPath, original).GetAwaiter().GetResult();
        ProjectDocument reloaded = store.LoadProjectAsync(tempPath).GetAwaiter().GetResult();

        Assert(reloaded.Version == "1.8", $"Expected round-tripped Version '1.8', got '{reloaded.Version}'.");
        Assert(reloaded.Project.ProjectName == "Round Trip Test", "Expected ProjectName to survive the round trip.");
        Assert(reloaded.Designs.Count == 1, "Expected one design to survive the round trip.");
        Assert(reloaded.Designs[0].TotalHoles == design.TotalHoles, "Expected TotalHoles to survive the round trip.");
        Assert(reloaded.DesignSnapshots.Count == 1, "Expected the appended DesignSnapshotRecord to survive the round trip.");
        Assert(reloaded.DesignSnapshots[0].Reason == DesignSnapshotReason.Computed, "Expected the snapshot reason to survive the round trip.");
        Assert(reloaded.DesignSnapshots[0].Design.TotalHoles == design.TotalHoles, "Expected the snapshot's own design copy to survive the round trip.");
        Assert(reloaded.FieldResults.Count == 1, "Expected one field result to survive the round trip.");
        Assert(Math.Abs(reloaded.FieldResults[0].ActualAdvance - 2.85) < 1e-9, "Expected ActualAdvance to survive the round trip.");
        Assert(Math.Abs(reloaded.FieldResults[0].IssuedExplosiveKg - 120.5) < 1e-9, "Expected IssuedExplosiveKg to survive the round trip.");
        Assert(double.IsNaN(reloaded.FieldResults[0].DominantDipDirectionDeg), "Expected the NaN-default dip field to survive the round trip without throwing (AGENTS.md pitfall #3).");
    }
    finally
    {
        if (File.Exists(tempPath)) File.Delete(tempPath);
    }
}

/// <summary>FABLE5 W2 item 2: DesignSnapshotService.AppendSnapshot must (a) actually append, not
/// replace, and (b) store an independent deep copy - mutating the caller's BlastDesign after
/// appending must not retroactively change what was stored.</summary>
static void DesignSnapshotServiceAppendsImmutableCopies()
{
    ProjectDocument document = new();
    BlastDesign design = DesignEngine.Calculate(OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
    int holesBeforeEdit = design.TotalHoles;

    DesignSnapshotService.AppendSnapshot(document, design, DesignSnapshotReason.Computed);
    Assert(document.DesignSnapshots.Count == 1, "Expected the first AppendSnapshot call to add one record.");

    // Simulate a manual pattern edit on the live object after the "as computed" snapshot was taken.
    design.Pattern.Holes.RemoveAt(0);
    DesignSnapshotService.AppendSnapshot(document, design, DesignSnapshotReason.ManuallyEdited);
    Assert(document.DesignSnapshots.Count == 2, "Expected the second AppendSnapshot call to append, not replace.");

    Assert(document.DesignSnapshots[0].Design.Pattern.Holes.Count == holesBeforeEdit,
        "Expected the first (Computed) snapshot's hole count to be unaffected by the later manual edit on the live design object - AppendSnapshot must deep-clone, not hold a reference.");
    Assert(document.DesignSnapshots[1].Design.Pattern.Holes.Count == holesBeforeEdit - 1,
        "Expected the second (ManuallyEdited) snapshot to reflect the edited hole count.");
    Assert(document.DesignSnapshots[0].Reason == DesignSnapshotReason.Computed, "Expected the first snapshot's reason to be Computed.");
    Assert(document.DesignSnapshots[1].Reason == DesignSnapshotReason.ManuallyEdited, "Expected the second snapshot's reason to be ManuallyEdited.");

    DesignSnapshotRecord? lastComputed = DesignSnapshotService.LastComputed(document);
    Assert(lastComputed is not null && lastComputed.Design.Pattern.Holes.Count == holesBeforeEdit,
        "Expected LastComputed to find the Computed snapshot even after a later ManuallyEdited one was appended.");
}

/// <summary>FABLE5 W2 item 4/5: FieldResultAnalyzer's grouped summaries (pull efficiency by rock
/// class, overbreak by geology, warning accuracy) on a small synthetic dataset with a known
/// expected answer, plus a CSV-export smoke check.</summary>
static void LearningSummariesComputeExpectedGroupings()
{
    // Every field DataQualityChecker.MissingItems checks must be present, or the record grades D
    // and PullEfficiencyByRockClass/OverbreakByGeology's A/B/C-only filter silently drops it.
    static FieldResult CompleteResult(double pull, double overbreak, bool abnormal) => new()
    {
        ActualAdvance = pull * 3.0, PlannedAdvance = 3.0, MeasuredOverbreak = overbreak,
        VerifiedBy = "QA", VerificationDate = DateTime.Today, AbnormalEvent = abnormal,
        Shift = "Day", DrillJumboType = "Boomer S1D", HoleMarkingMethod = "Laser profile",
        AverageHoleDeviation = 0.03, DrillingTimeHours = 3.0
    };
    LearningRecord Good(double pull, bool hadWarning, bool abnormal = false) => new(
        new LearningFeatureSnapshot { QValue = 12, RMR = 65, RockType = RockType.Gneiss, WeatheringGrade = WeatheringGrade.SlightlyWeathered, PlannedAdvance = 3.0, TotalHoleCount = 90, WarningCount = hadWarning ? 1 : 0 },
        CompleteResult(pull, 0.10, abnormal));
    LearningRecord Poor(double pull, bool hadWarning, bool abnormal = false) => new(
        new LearningFeatureSnapshot { QValue = 0.6, RMR = 25, RockType = RockType.Phyllite, WeatheringGrade = WeatheringGrade.HighlyWeathered, PlannedAdvance = 3.0, TotalHoleCount = 90, WarningCount = hadWarning ? 1 : 0 },
        CompleteResult(pull, 0.30, abnormal));

    List<LearningRecord> records =
    [
        Good(0.95, hadWarning: false), Good(0.97, hadWarning: false), Good(0.93, hadWarning: false),
        Poor(0.80, hadWarning: true), Poor(0.75, hadWarning: true), Poor(0.70, hadWarning: true, abnormal: true)
    ];

    List<PullEfficiencySummary> byRockClass = FieldResultAnalyzer.PullEfficiencyByRockClass(records);
    PullEfficiencySummary highQ = byRockClass.SingleOrDefault(s => s.GroupName == "Q > 10")
        ?? throw new InvalidOperationException("Expected a 'Q > 10' rock-class group.");
    PullEfficiencySummary lowQ = byRockClass.SingleOrDefault(s => s.GroupName == "Q < 1")
        ?? throw new InvalidOperationException("Expected a 'Q < 1' rock-class group.");
    Assert(highQ.Count == 3, $"Expected 3 records in the 'Q > 10' group, got {highQ.Count}.");
    Assert(Math.Abs(highQ.AveragePullEfficiency - 0.95) < 0.01, $"Expected 'Q > 10' average pull ~0.95, got {highQ.AveragePullEfficiency:0.###}.");
    // The AbnormalEvent=true Poor() record grades X (DataQualityChecker.Score) and is correctly
    // excluded by PullEfficiencyByRockClass's A/B/C-only filter, so only 2 of the 3 Poor() records
    // land here - the third still counts in WarningAccuracy below, which deliberately does not
    // apply that filter.
    Assert(lowQ.Count == 2, $"Expected 2 non-abnormal records in the 'Q < 1' group, got {lowQ.Count}.");

    List<OverbreakSummary> overbreak = FieldResultAnalyzer.OverbreakByGeology(records);
    Assert(overbreak.Any(s => s.GroupName.Contains("Phyllite") && s.AverageOverbreak > 0.25),
        "Expected the Phyllite/HighlyWeathered group to show the higher (0.30 m) overbreak.");

    List<WarningAccuracySummary> warningAccuracy = FieldResultAnalyzer.WarningAccuracy(records);
    WarningAccuracySummary hadWarnings = warningAccuracy.SingleOrDefault(s => s.GroupName == "Had design warnings")
        ?? throw new InvalidOperationException("Expected a 'Had design warnings' group.");
    WarningAccuracySummary noWarnings = warningAccuracy.SingleOrDefault(s => s.GroupName == "No design warnings")
        ?? throw new InvalidOperationException("Expected a 'No design warnings' group.");
    Assert(hadWarnings.Count == 3, $"Expected 3 records with a design warning, got {hadWarnings.Count}.");
    Assert(noWarnings.Count == 3, $"Expected 3 records with no design warning, got {noWarnings.Count}.");
    Assert(hadWarnings.AbnormalEventRate > noWarnings.AbnormalEventRate,
        "Expected the 'had warnings' group's abnormal-event rate to exceed the 'no warnings' group's on this synthetic dataset (1/3 vs 0/3).");
    Assert(hadWarnings.AveragePullEfficiency < noWarnings.AveragePullEfficiency,
        "Expected the 'had warnings' group's average pull efficiency to be lower than the 'no warnings' group's on this synthetic dataset.");

    string combinedCsv = LearningSummaryCsvExporter.BuildCombinedCsv(records);
    Assert(combinedCsv.Contains("Warning accuracy", StringComparison.Ordinal), "Expected the combined CSV to include a warning-accuracy section.");
    Assert(combinedCsv.Contains("Had design warnings", StringComparison.Ordinal), "Expected the combined CSV to include the 'Had design warnings' row.");
}

/// <summary>V6 S8 §3: every Nepal design-basis template must be a COMPLETE, computable basis
/// with all five readiness groups pre-confirmed (so click 2 + click 3 = Compute actually works),
/// and must not silently produce an invalid design the engine rejects.</summary>
static void NepalDesignTemplatesComputeValidConfirmedDesigns()
{
    Assert(NepalDesignTemplateCatalog.Templates.Count == 6, $"Expected 6 Nepal templates (T1-T6), got {NepalDesignTemplateCatalog.Templates.Count}.");
    HashSet<string> seenIds = [];
    foreach (NepalDesignTemplate template in NepalDesignTemplateCatalog.Templates)
    {
        Assert(seenIds.Add(template.Id), $"Duplicate template id '{template.Id}'.");
        DesignInput input = template.Build();
        Assert(input.SectionDefinitionConfirmed && input.RockMassQualityConfirmed && input.DrillingDetailsConfirmed &&
               input.ExplosiveDetailsConfirmed && input.FiringDetailsConfirmed,
            $"{template.Id} ({template.Name}): all five readiness groups must be pre-confirmed by the template.");
        ValidationResult validation = DesignEngine.Validate(input);
        Assert(validation.IsValid, $"{template.Id} ({template.Name}): DesignEngine.Validate failed - {string.Join("; ", validation.Errors)}");
        BlastDesign design = DesignEngine.Calculate(input);
        Assert(design.Pattern.Holes.Count > 0, $"{template.Id} ({template.Name}): computed pattern has no holes.");
        Assert(design.TotalExplosiveKg > 0, $"{template.Id} ({template.Name}): computed zero total explosive.");
        Assert(!string.IsNullOrWhiteSpace(template.Citation), $"{template.Id} ({template.Name}): must carry a citation.");
    }
}

/// <summary>
/// Current-practice comparison (was FABLE5 P6 golden case (d)): FR-01 headrace V-cut rounds,
/// FR-01 field round sheet (45 mm holes, V-cut, face area 45.2-46.2 m2).
///
/// Owner decision 2026-12-07: Nepali field rounds may be inefficient practice, and the purpose of the
/// software is to save explosive and reduce overbreak relative to them. Field data is therefore NOT a
/// pass/fail target: this test prints a "current practice vs design" table with the saving per class
/// and never fails on the difference. It still fails if the design is empty or its specific charge is
/// not a positive finite number. Engine correctness is checked against published worked examples
/// (VAL-1/2/3), not against field rounds. History: DEF-4 (2026-09-04) had turned the deltas into a
/// +/-25 % assertion; that assertion is removed by this decision.
/// </summary>
static void CurrentPracticeFr01HeadraceVCutRounds()
{
    (string Label, double Advance, int Holes, double DrilledM, double Kg, double Sc)[] classes =
    [
        ("Class I",   3.0, 100, 316.2, 170.0, 1.25),
        ("Class II",  2.5,  98, 269.6, 139.1, 1.23),
        ("Class III", 2.0, 102, 232.2, 108.4, 1.17),
        ("Class IV",  1.5, 111, 198.2,  73.9, 1.08),
    ];

    static string Pct(double field, double design) => field > 0 ? ((field - design) / field).ToString("+0.0 %;-0.0 %", CultureInfo.InvariantCulture) : "n/a";

    Console.WriteLine();
    Console.WriteLine("--- Current practice (FR-01 field rounds) vs design: saving = (field - design) / field; negative = design uses more ---");
    Console.WriteLine($"{"Class",-10} {"Adv f/d",-10} {"Holes f/d",-12} {"Saving",-9} {"Drilled m f/d",-16} {"Saving",-9} {"Charge kg f/d",-16} {"Saving",-9} {"SC f/d",-12} Saving");
    foreach (var c in classes)
    {
        DesignInput input = OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 7.6, 6.9, c.Advance);
        input.HoleDiameter = 45;
        BlastDesign design = DesignEngine.Calculate(input);

        Assert(design.TotalHoles > 0, $"FR-01 {c.Label}: expected a non-empty generated pattern.");
        Assert(double.IsFinite(design.SpecificCharge) && design.SpecificCharge > 0,
            $"FR-01 {c.Label}: expected positive finite specific charge.");

        double drilled = design.Pattern.Holes.Where(h => h.Group != HoleGroupType.Empty).Sum(h => h.Length);
        string I(double v, string f) => v.ToString(f, CultureInfo.InvariantCulture);
        Console.WriteLine($"{c.Label,-10} {I(c.Advance, "0.0") + "/" + I(design.Input.Advance, "0.00"),-10} {c.Holes + "/" + design.TotalHoles,-12} {Pct(c.Holes, design.TotalHoles),-9} " +
            $"{I(c.DrilledM, "0") + "/" + I(drilled, "0"),-16} {Pct(c.DrilledM, drilled),-9} " +
            $"{I(c.Kg, "0.0") + "/" + I(design.TotalExplosiveKg, "0.0"),-16} {Pct(c.Kg, design.TotalExplosiveKg),-9} " +
            $"{I(c.Sc, "0.00") + "/" + I(design.SpecificCharge, "0.00"),-12} {Pct(c.Sc, design.SpecificCharge)}");
        if (design.Input.Advance < c.Advance - 0.05)
            Console.WriteLine($"  {c.Label}: the design pulls {I(design.Input.Advance, "0.00")} m against the field {I(c.Advance, "0.0")} m (V-cut advance limit), so per-round totals are not comparable; compare SC only.");
    }
    Console.WriteLine("Informational only: field rounds are current practice, not a target (owner, 2026-12-07).");
}

/// <summary>FABLE5 P6 item 2: every MethodTrace entry must cite a formula and a source, and every
/// interpolation-based value must say so, so a reader can tell approximation from measurement.</summary>
static void TraceCoverageEveryEntryHasFormulaAndSource()
{
    (string Label, CutMethod Cut, BlastDesignMethod Method)[] methods =
    [
        ("NTNU parallel", CutMethod.BurnParallel, BlastDesignMethod.NTNU),
        ("Swedish V-cut", CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom)
    ];
    foreach ((string label, CutMethod cut, BlastDesignMethod method) in methods)
    {
        BlastDesign design = DesignEngine.Calculate(OutcomeInput(cut, method, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.0));
        foreach (DesignTraceEntry entry in design.MethodTrace)
        {
            Assert(!string.IsNullOrWhiteSpace(entry.Formula), $"{label}: trace item '{entry.Item}' has an empty Formula.");
            Assert(!string.IsNullOrWhiteSpace(entry.Source), $"{label}: trace item '{entry.Item}' has an empty Source.");
            bool looksInterpolated = entry.Formula.Contains("interpolat", StringComparison.OrdinalIgnoreCase) ||
                                      entry.Item.Contains("interpolat", StringComparison.OrdinalIgnoreCase);
            bool looksApproximate = entry.Formula.Contains("approximat", StringComparison.OrdinalIgnoreCase) ||
                                     entry.Source.Contains("approximat", StringComparison.OrdinalIgnoreCase) ||
                                     entry.Formula.Contains("interpolat", StringComparison.OrdinalIgnoreCase) ||
                                     entry.Source.Contains("interpolat", StringComparison.OrdinalIgnoreCase);
            if (looksInterpolated)
            {
                Assert(looksApproximate,
                    $"{label}: trace item '{entry.Item}' formula mentions interpolation but neither Formula nor Source says 'approximation' or 'interpolation'.");
            }
        }
    }
}

/// <summary>FABLE5 P6 item 3: promotes the --smoke-pattern-audit checks (predicted outcomes
/// present, V-cut apex in range) into dotnet-test-visible coverage instead of only a manual smoke.</summary>
/// <summary>UI-6 regression: DesignEngine.AssignDelayTimes used to overwrite every hole's
/// DelayTimeMs with DelayNumber x DesignInput.DelayInterval right after DetonatorPlanEngine had
/// already assigned the correct catalog MS/LP time (MainForm.RebuildDesignTotals, called after
/// every hole edit and after generation). Proves the LP-series holes produced by the V-cut engine
/// carry the DetonatorCatalog time, that a deliberately wrong DelayInterval (999 ms) has no effect
/// on it, and (ENG-34) that DetonatorPlanEngine.NominalDelayTimeMs - the read-only fallback the delay
/// export uses for a hole with no delay time - agrees with DetonatorCatalog for the hole's own series
/// and interval number.</summary>
static void LpDelayTimesComeFromDetonatorCatalog()
{
    DesignInput input = VCutAuditInput();
    input.DelayInterval = 999; // must be ignored entirely by delay-time computation
    BlastDesign design = DesignEngine.Calculate(input);

    List<BlastHole> lpHoles = [.. design.Pattern.Holes.Where(h =>
        h.DetonatorSeries == DetonatorSeries.LongPeriod && h.DelayNumber > 0)];
    Assert(lpHoles.Count > 0, "Expected at least one LP-series hole in the V-cut design.");

    foreach (BlastHole h in lpHoles)
    {
        double catalogTime = DetonatorCatalog.LongPeriod(h.DetonatorIntervalNumber).NominalTimeMs;
        double legacyWrongTime = h.DelayNumber * input.DelayInterval;
        Assert(Math.Abs(h.DelayTimeMs - catalogTime) < 0.01,
            $"Hole {h.HoleId}: DelayTimeMs {h.DelayTimeMs} must equal DetonatorCatalog LP time {catalogTime} ms for interval {h.DetonatorIntervalNumber}.");
        Assert(Math.Abs(h.DelayTimeMs - legacyWrongTime) > 1,
            $"Hole {h.HoleId}: DelayTimeMs must not equal the retired DelayNumber x DelayInterval formula ({legacyWrongTime} ms).");

        // ENG-34: a hole with no delay time falls back to the catalog time of its OWN series and
        // interval number (never the firing-order number), and the lookup writes nothing.
        BlastHole noTime = new()
        {
            HoleId = h.HoleId,
            DelayNumber = h.DelayNumber,
            DetonatorIntervalNumber = h.DetonatorIntervalNumber,
            DetonatorSeries = h.DetonatorSeries,
            DelayTimeMs = -1
        };
        double nominal = DetonatorPlanEngine.NominalDelayTimeMs(noTime);
        Assert(Math.Abs(nominal - catalogTime) < 0.01,
            $"Hole {h.HoleId}: NominalDelayTimeMs must return the DetonatorCatalog time for interval {h.DetonatorIntervalNumber}, got {nominal} ms.");
        Assert(noTime.DelayTimeMs == -1, $"Hole {h.HoleId}: NominalDelayTimeMs must not write the hole.");
    }
}

static DesignInput VCutAuditInput()
{
    DesignInput vcut = OutcomeInput(CutMethod.Wedge, BlastDesignMethod.LangeforsKihlstrom, GeometryType.HorseshoeTunnel, 3.8, 3.8, 2.0);
    vcut.HoleDiameter = 40;
    vcut.EmptyHoleDiameter = 40;
    vcut.DrillingEquipment = DrillingEquipment.Jackhammer;
    return vcut;
}

/// <summary>DEF-4: PatternQualityAnalyzer's A8 production-ring gap-ratio metric used to average
/// each ring's own self-reported ProductionRingOffsetM - assigned by the exact generator formula
/// (offset = d1 + ringIndex * StopingBurden) the check is meant to audit - then divide by that
/// same StopingBurden. That ratio is mathematically guaranteed to equal ~1.000 regardless of
/// where the holes actually ended up: it echoes the generator's own arithmetic back at itself and
/// carries zero information about real geometry (a real placement bug is still visible via the
/// separate offset-error metric, which already compared self-report against measured position -
/// but the ratio itself never moved). Fixed by computing each ring's offset as the independently
/// measured distance-to-boundary instead of trusting the self-reported field.
///
/// This proves the fix, not just documents it: capture the gap ratio on a real design, physically
/// displace one ring's holes without touching their self-reported ProductionRingOffsetM (a
/// placement bug the field itself would never reveal), and confirm the ratio actually MOVES.
/// Under the pre-fix implementation this assertion would fail, because averaging the untouched
/// self-reported field reproduces the exact same ratio no matter what X/Y become.</summary>
static void ProductionRingGapCheckCatchesRealMisplacement()
{
    DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.6);
    BlastDesign design = DesignEngine.Calculate(input);
    List<BlastHole> ringHoles = [.. design.Pattern.Holes.Where(h => h.ProductionRingIndex >= 0)];
    Assert(ringHoles.Select(h => h.ProductionRingIndex).Distinct().Count() >= 2,
        "Test setup: need at least two distinct production rings to exercise the gap-ratio check.");

    PatternQualityReport before = PatternQualityAnalyzer.Analyze(design);
    Assert(before.MaxProductionRingOffsetErrorM <= 0.10 + 1e-6, "Test setup: baseline design should already have a clean production-ring offset.");

    int outerRingIndex = ringHoles.Max(h => h.ProductionRingIndex);
    foreach (BlastHole hole in ringHoles.Where(h => h.ProductionRingIndex == outerRingIndex))
    {
        // Pull this ring 0.30 m toward the excavation centre without updating its self-reported
        // ProductionRingOffsetM - exactly the kind of placement/bookkeeping mismatch a self-report-
        // only metric structurally cannot see, since the field never changes.
        hole.Y += hole.Y >= 0 ? -0.30 : 0.30;
    }

    PatternQualityReport after = PatternQualityAnalyzer.Analyze(design);
    double ratioShift = Math.Max(
        Math.Abs(after.MinProductionRingGapRatio - before.MinProductionRingGapRatio),
        Math.Abs(after.MaxProductionRingGapRatio - before.MaxProductionRingGapRatio));
    Assert(ratioShift > 0.05,
        $"A 0.30 m real displacement of one production ring should shift the measured gap ratio " +
        $"(before {before.MinProductionRingGapRatio:F3}-{before.MaxProductionRingGapRatio:F3}, " +
        $"after {after.MinProductionRingGapRatio:F3}-{after.MaxProductionRingGapRatio:F3}); an unchanged " +
        "ratio means it is still reading the untouched self-reported field instead of real geometry - DEF-4 regressed.");
    // The offset-error metric was already geometry-independent before this fix and should still
    // catch the same displacement via a different path.
    Assert(after.MaxProductionRingOffsetErrorM > 0.10 + 1e-6,
        $"Expected the independent offset-error metric to also flag the 0.30 m displacement, got {after.MaxProductionRingOffsetErrorM:F3} m.");
}

static void PatternAuditPredictedOutcomesAndApexArePresent()
{
    DesignInput ntnu = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.6);
    BlastDesign ntnuDesign = DesignEngine.Calculate(ntnu);
    Assert(ntnuDesign.PredictedOutcomes.Fragmentation.P80M > 0, "PatternAudit: NTNU fragmentation P80 not computed.");
    Assert(ntnuDesign.PredictedOutcomes.Damage.ContourDamageRadiusM > 0, "PatternAudit: NTNU contour damage radius not computed.");
    Assert(ntnuDesign.MethodTrace.Any(t => t.Item.StartsWith("Predicted", StringComparison.OrdinalIgnoreCase)),
        "PatternAudit: NTNU predicted outcomes not in MethodTrace.");

    BlastDesign vcutDesign = DesignEngine.Calculate(VCutAuditInput());
    Assert(vcutDesign.PredictedOutcomes.Fragmentation.P80M > 0, "PatternAudit: V-cut fragmentation P80 not computed.");
    Assert(vcutDesign.PredictedOutcomes.Damage.ContourDamageRadiusM > 0, "PatternAudit: V-cut contour damage radius not computed.");

    PatternQualityReport vcutQuality = PatternQualityAnalyzer.Analyze(vcutDesign);
    (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(vcutDesign);
    Assert(vcutQuality.VCutOutermostApexDeg >= apexMin && vcutQuality.VCutOutermostApexDeg <= apexMax,
        $"PatternAudit: V-cut outermost pair apex {vcutQuality.VCutOutermostApexDeg:F1} deg outside [{apexMin:0},{apexMax:0}].");
}

/// <summary>FABLE5 W4: the auto-sizing path (EmptyHoleCount &lt; 1) computes a relief-hole count
/// from NtnuReliefAreaCatalog (Fig. 3.7) and traces "Supplied relief-hole area"
/// vs "Required relief-hole area (Fig. 3.7)" (NtnuMethodEngine.cs), but only warns
/// (W114) when the user manually forced the count - the auto-sized path assumes its own count is
/// always sufficient. The auto count clamps to [1,4] holes, so a demanding SPR
/// Poor / long drilled-length combination could silently under-supply. This test checks that
/// invariant directly across all three SPR classes rather than assuming the clamp never bites.</summary>
static void NtnuReliefAreaMeetsRequiredMinimum()
{
    // Sweep advance (drives requested/final drilled length L) as well as SPR class - the
    // required-area Kbl(L) scaling grows with L, so a moderate advance can pass while a longer
    // one pushes the auto count's [1,4]-hole clamp past what it can actually supply.
    foreach (SprBlastability spr in new[] { SprBlastability.Good, SprBlastability.Medium, SprBlastability.Poor })
    foreach (double advance in new[] { 3.0, 4.0, 5.0, 6.0 })
    {
        DesignInput input = OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, advance);
        input.SprClass = spr;
        input.EmptyHoleCount = 0; // auto-size from required relief area
        input.MaxPracticalDepth = 7.5;
        BlastDesign design = DesignEngine.Calculate(input);
        string label = $"SPR {spr}, advance {advance:0.#} m";

        DesignTraceEntry supplied = design.MethodTrace.SingleOrDefault(t => t.Item.Equals("Supplied relief-hole area", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{label}: expected a 'Supplied relief-hole area' trace entry.");
        DesignTraceEntry required = design.MethodTrace.SingleOrDefault(t => t.Item.Equals("Required relief-hole area (Fig. 3.7)", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{label}: expected a 'Required relief-hole area (Fig. 3.7)' trace entry.");

        Assert(supplied.Value >= required.Value,
            $"{label}: auto-sized relief-hole area {supplied.Value:0} cm2 is below the required {required.Value:0} cm2 " +
            "(the [1,4]-hole clamp of the auto count under-supplied for this drilled length, and the auto-sized " +
            "path does not emit W114 the way the user-forced path does - see AddReliefAreaWarning's userForcedCount guard).");
    }
}

/// <summary>FABLE5 W4: locks in NtnuBurdenSpacingCatalog's burden/spacing anchors against the
/// values documented in the class's own header comment (verified 2026-07-06 against the printed
/// Zare &amp; Bruland 2006 Table 2 - this session's PDF-rendering tool could not re-open the PDF
/// image pages to re-derive the numbers independently, so this test pins the already-verified
/// digitization rather than re-deriving it; see docs/archive/DEFECTS_FOUND_BY_W4.md for that limitation).
/// A future session with PDF page-image access should re-verify against the printed table directly.</summary>
static void NtnuBurdenSpacingCatalogMatchesZareTable2()
{
    // 45 mm holes: (group, diameter, blastability, expected burden m, expected spacing m).
    AssertBurdenSpacing(HoleGroupType.Contour, 45, SprBlastability.Good, 0.9, 0.85);
    AssertBurdenSpacing(HoleGroupType.Contour, 45, SprBlastability.Poor, 0.8, 0.75);
    AssertBurdenSpacing(HoleGroupType.Lifter, 45, SprBlastability.Good, 1.0, 1.0);
    AssertBurdenSpacing(HoleGroupType.Lifter, 45, SprBlastability.Poor, 0.8, 0.8);
    AssertBurdenSpacing(HoleGroupType.Auxiliary, 45, SprBlastability.Good, 1.0, 1.1);
    AssertBurdenSpacing(HoleGroupType.Auxiliary, 45, SprBlastability.Poor, 0.9, 1.0);

    // 64 mm holes. RE-CORRECTED 2026-09-04 (DEF-3): the 2026-08-22 "fix" swapped Contour and
    // Auxiliary burden/spacing again, and this test was written against that same wrong
    // expectation (so it couldn't catch the regression). Re-verified by reading the printed
    // Table 2 in zare2006.pdf directly: Contour burden 1.0-1.2 good/0.9-1.1 poor, spacing
    // 0.9-1.2/0.8-1.0; Row nearest contour (Auxiliary) burden 1.3 good/1.1 poor, spacing
    // 1.4 good/1.2 poor.
    AssertBurdenSpacing(HoleGroupType.Contour, 64, SprBlastability.Good, 1.1, 1.05);
    AssertBurdenSpacing(HoleGroupType.Contour, 64, SprBlastability.Poor, 1.0, 0.9);
    AssertBurdenSpacing(HoleGroupType.Lifter, 64, SprBlastability.Good, 1.3, 1.3);
    AssertBurdenSpacing(HoleGroupType.Lifter, 64, SprBlastability.Poor, 1.1, 1.1);
    AssertBurdenSpacing(HoleGroupType.Auxiliary, 64, SprBlastability.Good, 1.3, 1.4);
    AssertBurdenSpacing(HoleGroupType.Auxiliary, 64, SprBlastability.Poor, 1.1, 1.2);

    // Stoping is S/B = 1.2 off the tabulated Fs (Table 3), not a direct Table 2 bracket.
    Assert(Math.Abs(NtnuBurdenSpacingCatalog.StopingAreaAt5m(45, SprBlastability.Good) - 1.6) < 0.001, "Stoping Fs 45mm Good should be 1.6 m2 (Table 3).");
    Assert(Math.Abs(NtnuBurdenSpacingCatalog.StopingAreaAt5m(45, SprBlastability.Poor) - 1.2) < 0.001, "Stoping Fs 45mm Poor should be 1.2 m2 (Table 3).");
    Assert(Math.Abs(NtnuBurdenSpacingCatalog.StopingAreaAt5m(64, SprBlastability.Good) - 2.6) < 0.001, "Stoping Fs 64mm Good should be 2.6 m2 (Table 3).");
    Assert(Math.Abs(NtnuBurdenSpacingCatalog.StopingAreaAt5m(64, SprBlastability.Poor) - 1.8) < 0.001, "Stoping Fs 64mm Poor should be 1.8 m2 (Table 3).");
}

static void NtnuFig43SixtyFourMmAnfo()
{
    Assert(NtnuNecessaryChargingCatalog.UsesFig43(64, anfo: true), "64 mm ANFO should use Fig 4.3.");
    Assert(!NtnuNecessaryChargingCatalog.UsesFig43(64, anfo: false), "64 mm cartridged has no NTNU figure - keeps Fig 4.1.");
    Assert(!NtnuNecessaryChargingCatalog.UsesFig43(48, anfo: true), "48 mm ANFO keeps Fig 4.2.");

    // Spot values read off the Fig 4.3 grid (PDF p.51): Poor 2.00 at 50 m2, Good ~1.35 at 120 m2.
    double poor50 = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(50, SprBlastability.Poor, true, 64);
    Assert(Math.Abs(poor50 - 2.00) < 0.03, $"Fig 4.3 Poor at 50 m2 should be ~2.00, got {poor50:0.###}.");
    double good120 = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(120, SprBlastability.Good, true, 64);
    Assert(Math.Abs(good120 - 1.35) < 0.03, $"Fig 4.3 Good at 120 m2 should be ~1.35, got {good120:0.###}.");

    double[] areas = [10, 15, 20, 30, 45, 60, 80, 100, 120];
    foreach (SprBlastability spr in new[] { SprBlastability.Poor, SprBlastability.Good })
    {
        double prev = double.MaxValue;
        foreach (double a in areas)
        {
            double v = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, spr, true, 64);
            Assert(v <= prev + 1e-9, $"Fig 4.3 {spr} should fall with area (area={a}: {v:0.###} > {prev:0.###}).");
            double v48 = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, spr, true, 48);
            Assert(v > v48, $"Fig 4.3 (64 mm) {spr} should exceed Fig 4.2 (48 mm) at {a} m2: {v:0.###} vs {v48:0.###}.");
            prev = v;
        }
        foreach (double a in areas)
            Assert(NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, SprBlastability.Poor, true, 64)
                >= NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, SprBlastability.Good, true, 64) - 1e-9,
                $"Fig 4.3 Poor should be >= Good at {a} m2.");
    }

    double kbl5 = NtnuNecessaryChargingCatalog.KblCharging(5.0, 64, anfo: true);
    Assert(Math.Abs(kbl5 - 1.022) < 0.01, $"Fig 4.3 low-skill kbl at 5.0 m should be ~1.02, got {kbl5:0.###}.");
    double kbl6 = NtnuNecessaryChargingCatalog.KblCharging(6.0, 64, anfo: true);
    Assert(kbl6 > kbl5, "Fig 4.3 kbl should rise with drilled length.");
}

static void NtnuNecessaryChargingCatalogMatchesWorkedExampleAndInvariants()
{
    // PDF worked example p.64: 30 m2, Poor blastability, cartridged -> Fig 4.1 gives 1.8 kg/sm3.
    double worked = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(30.0, SprBlastability.Poor, anfo: false);
    Assert(Math.Abs(worked - 1.8) < 0.03,
        $"PDF p.64 worked example: expected ~1.8 kg/sm3 at 30 m2/Poor/cartridged, got {worked:0.###} kg/sm3.");

    // Monotonically decreasing with area, for both Poor/Good and cartridged/ANFO.
    double[] areas = [6, 10, 15, 20, 30, 45, 60, 80, 100, 120];
    foreach (bool anfo in new[] { false, true })
    {
        foreach (SprBlastability spr in new[] { SprBlastability.Poor, SprBlastability.Good })
        {
            double prev = double.MaxValue;
            foreach (double a in areas)
            {
                double v = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, spr, anfo);
                Assert(v <= prev + 1e-9,
                    $"NecessaryChargeKgPerSm3 should be monotonically non-increasing with area ({spr}, anfo={anfo}, area={a}): {v:0.###} > previous {prev:0.###}.");
                prev = v;
            }
        }
    }

    // Poor >= Good everywhere across the plotted range, both explosive types.
    foreach (bool anfo in new[] { false, true })
    {
        foreach (double a in areas)
        {
            double poor = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, SprBlastability.Poor, anfo);
            double good = NtnuNecessaryChargingCatalog.NecessaryChargeKgPerSm3(a, SprBlastability.Good, anfo);
            Assert(poor >= good - 1e-9,
                $"Poor should be >= Good at area={a}, anfo={anfo}: Poor={poor:0.###}, Good={good:0.###}.");
        }
    }

    // KblCharging(5.0) within 0.05 of 1.0.
    double kbl5 = NtnuNecessaryChargingCatalog.KblCharging(5.0);
    Assert(Math.Abs(kbl5 - 1.0) < 0.05, $"KblCharging(5.0) should be within 0.05 of 1.0, got {kbl5:0.###}.");
}

static void AssertBurdenSpacing(HoleGroupType group, double diameterMm, SprBlastability blastability, double expectedBurdenM, double expectedSpacingM)
{
    double burden = NtnuBurdenSpacingCatalog.BurdenAt5m(group, diameterMm, blastability);
    double spacing = NtnuBurdenSpacingCatalog.SpacingAt5m(group, diameterMm, blastability);
    Assert(Math.Abs(burden - expectedBurdenM) < 0.001,
        $"{group} @ {diameterMm}mm {blastability}: expected burden {expectedBurdenM:0.00} m, got {burden:0.00} m.");
    Assert(Math.Abs(spacing - expectedSpacingM) < 0.001,
        $"{group} @ {diameterMm}mm {blastability}: expected spacing {expectedSpacingM:0.00} m, got {spacing:0.00} m.");
}

static string ApprovedPatternsDir() => Path.Combine(AppContext.BaseDirectory, "approved_patterns");

static void DumpApprovedPattern(string fileName, DesignInput input)
{
    BlastDesign design = DesignEngine.Calculate(input);
    Directory.CreateDirectory(ApprovedPatternsDir());
    IEnumerable<string> lines = design.Pattern.Holes
        .OrderBy(h => h.HoleId, StringComparer.Ordinal)
        .Select(h => string.Create(CultureInfo.InvariantCulture, $"{h.HoleId},{h.X:F3},{h.Y:F3}")); // VAL-7: never the machine's culture
    File.WriteAllLines(Path.Combine(ApprovedPatternsDir(), fileName), ["HoleId,X,Y", .. lines]);
    Console.WriteLine($"Wrote {fileName}");
}

/// <summary>
/// FABLE5 P6 item 4 (visual regression), adapted: the prompt's premise that "PatternAudit already
/// writes SVGs" does not hold - no SVG exporter exists anywhere in this codebase (confirmed by
/// grep before writing this test). Substituting the described substance (hole count + positions
/// within 1 cm, not pixel comparison) with a plain-text coordinate snapshot under
/// tests/approved_patterns/ instead of tests/approved_svgs/, generated by this same test file
/// (run with NBD_DUMP_APPROVED_PATTERNS=1) and reviewed like any other diff.
/// </summary>
static void VisualRegressionApprovedPatternPositionsUnchanged()
{
    AssertApprovedPattern("ntnu_6.4x6.15.csv", OutcomeInput(CutMethod.BurnParallel, BlastDesignMethod.NTNU, GeometryType.HorseshoeTunnel, 6.4, 6.15, 3.6));
    AssertApprovedPattern("vcut_3.8x3.8.csv", VCutAuditInput());
}

static void AssertApprovedPattern(string fileName, DesignInput input)
{
    string path = Path.Combine(ApprovedPatternsDir(), fileName);
    Assert(File.Exists(path), $"Missing approved pattern baseline '{fileName}'. Run with NBD_DUMP_APPROVED_PATTERNS=1 to (re)generate after a reviewed, intentional pattern change.");

    Dictionary<string, (double X, double Y)> approved = File.ReadAllLines(path)
        .Skip(1)
        .Select(line => line.Split(','))
        .ToDictionary(p => p[0], p => (double.Parse(p[1], CultureInfo.InvariantCulture), double.Parse(p[2], CultureInfo.InvariantCulture)));

    BlastDesign design = DesignEngine.Calculate(input);
    Assert(design.Pattern.Holes.Count == approved.Count,
        $"{fileName}: hole count changed ({design.Pattern.Holes.Count} vs approved {approved.Count}). If intentional, regenerate the baseline with NBD_DUMP_APPROVED_PATTERNS=1 after review.");

    foreach (BlastHole hole in design.Pattern.Holes)
    {
        Assert(approved.TryGetValue(hole.HoleId, out (double X, double Y) baseline),
            $"{fileName}: hole '{hole.HoleId}' is not in the approved baseline.");
        double distanceM = Math.Sqrt(Math.Pow(hole.X - baseline.X, 2) + Math.Pow(hole.Y - baseline.Y, 2));
        Assert(distanceM <= 0.01,
            $"{fileName}: hole '{hole.HoleId}' moved {distanceM * 100:F2} cm (limit 1 cm) - ({hole.X:F3},{hole.Y:F3}) vs approved ({baseline.X:F3},{baseline.Y:F3}).");
    }
}

static void AssertZoneChargeMatchesTrace(BlastDesign design, string traceItem, IEnumerable<BlastHole> zoneHoles, string label)
{
    List<BlastHole> holes = [.. zoneHoles.Where(h => !h.IsEmpty)];
    if (holes.Count == 0) return;

    DesignTraceEntry? entry = design.MethodTrace.FirstOrDefault(t => t.Item.Equals(traceItem, StringComparison.OrdinalIgnoreCase));
    Assert(entry is not null, $"{label}: expected a '{traceItem}' trace entry.");

    double totalKg = holes.Sum(h => h.ChargeKg);
    double totalLen = holes.Sum(h => h.BottomChargeLength + h.ColumnChargeLength);
    double appliedAvg = totalLen > 1e-9 ? totalKg / totalLen : 0;

    double traced = entry!.Value;
    double tolerance = Math.Max(0.02 * Math.Max(traced, appliedAvg), 0.005);
    Assert(Math.Abs(traced - appliedAvg) <= tolerance,
        $"{label}: '{traceItem}' trace says {traced:F3} kg/m but applied pattern averages {appliedAvg:F3} kg/m (tolerance {tolerance:F3}).");
}

static void AssertCollarsInsideSection(BlastDesign design, string label)
{
    var section = TunnelSectionCatalog.Build(design.Input);
    foreach (BlastHole hole in design.Pattern.Holes)
    {
        double signedDistance = TunnelSectionCatalog.SignedDistanceToBoundary(section, hole.X, hole.Y);
        Assert(signedDistance >= -0.025,
            $"{label}: {hole.HoleId} collar lies outside section by {-signedDistance:0.###} m at ({hole.X:0.###}, {hole.Y:0.###}).");
    }
}

static void AssertMirrorSymmetry(BlastDesign design, string label)
{
    foreach (BlastHole hole in design.Pattern.Holes.Where(h => Math.Abs(h.X) > (h.Group == HoleGroupType.Contour ? 0.25 : 0.08)))
    {
        double tolerance = hole.Group == HoleGroupType.Contour ? 0.25 : 0.10;
        bool mirrored = design.Pattern.Holes.Any(other =>
            other.Group == hole.Group &&
            Math.Sqrt(Math.Pow(other.X + hole.X, 2) + Math.Pow(other.Y - hole.Y, 2)) <= tolerance);
        Assert(mirrored,
            $"{label}: {hole.HoleId} ({hole.Group}) at ({hole.X:0.###}, {hole.Y:0.###}) has no mirrored counterpart.");
    }
}

static void AssertDelayLabels(BlastDesign design, string label)
{
    foreach (BlastHole hole in design.Pattern.Holes)
    {
        if (hole.IsEmpty)
        {
            Assert(hole.ChargeKg == 0, $"{label}: empty hole {hole.HoleId} carries charge.");
            continue;
        }

        Assert(hole.ChargeKg > 0, $"{label}: charged hole {hole.HoleId} has no charge.");
        Assert(hole.DelayTimeMs > 0, $"{label}: charged hole {hole.HoleId} has no delay time.");
        Assert(!string.IsNullOrWhiteSpace(hole.DetonatorLabel), $"{label}: charged hole {hole.HoleId} has no detonator label.");
    }
}

static void AssertCompactVCut(BlastDesign design, string label)
{
    List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
    double maxAbsX = cut.Select(h => Math.Abs(h.X)).DefaultIfEmpty(0).Max();
    Assert(cut.Count is >= 4 and <= 8, $"{label}: expected compact V-cut with 4-8 cut holes, got {cut.Count}.");
    // Bound scales with heading width rather than a fixed literal: the F3 apex fix (apex >= 60 deg
    // requires collar half-spread x >= L*tan(30 deg)) legitimately widens the wedge versus the old
    // narrow Lee/Kim-burden-as-half-spread formula. The engine itself clamps x to the usable section
    // half-width minus ~0.4 m clearance, so a compliant wedge should never approach the full half-width.
    double maxReasonableHalfSpread = 0.5 * design.Input.Width - 0.3;
    Assert(maxAbsX <= maxReasonableHalfSpread,
        $"{label}: V-cut collar half-spread is too wide ({maxAbsX:0.###} m vs {maxReasonableHalfSpread:0.###} m limit for {design.Input.Width:0.##} m width).");
    // Field V (ENG-1) leaves tips 0.1-0.3 m apart as drawn; the wide V closes them to a point.
    double toeTolerance = VCutMethodEngine.UsedFieldStyle(design) ? 0.16 : 0.08;
    Assert(cut.All(h => Math.Abs(h.BottomX) <= toeTolerance), $"{label}: V-cut toes should converge near centreline.");
}

// VAL-7: the three shared builders live in TestInputs.cs so other test files can use them too.
static DesignInput CompactInput(CutMethod cutMethod) => TestInputs.Compact(cutMethod);

static DesignInput OutcomeInput(CutMethod cutMethod, BlastDesignMethod method, GeometryType geometry, double width, double height, double advance)
    => TestInputs.Outcome(cutMethod, method, geometry, width, height, advance);

static DesignInput ShapeInput(GeometryType geometry, double width, double height, double advance, CutMethod cutMethod)
    => TestInputs.Shape(geometry, width, height, advance, cutMethod);

static bool Run(string name, Action test)
{
    try
    {
        test();
        Console.WriteLine($"PASS {name}");
        return true;
    }
    catch (Exception ex)
    {
        // VAL-7: exception type, message and stack, so a NullReference or an index error is not
        // reduced to a bare message. The inner exception is printed too when there is one.
        Console.Error.WriteLine($"FAIL {name}: {ex.GetType().FullName}: {ex.Message}");
        if (!string.IsNullOrEmpty(ex.StackTrace)) Console.Error.WriteLine(ex.StackTrace);
        if (ex.InnerException is not null) Console.Error.WriteLine($"  caused by {ex.InnerException.GetType().FullName}: {ex.InnerException.Message}");
        Environment.ExitCode = 1;
        return false;
    }
}

// VAL-1: runs a KnownFailing test. Returns true for XPASS; a failure is XFAIL and never touches the exit code.
static bool RunKnownFailing(string name, Action test, string ticket)
{
    try
    {
        test();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"XFAIL {name}: known failing until {ticket}: {ex.Message}");
        return false;
    }

    Console.WriteLine($"XPASS {name}: passes now - remove KnownFailing(\"{ticket}\")");
    return true;
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ProjectStoreRejectsNonProjectFiles()
{
    string dir = Path.Combine(Path.GetTempPath(), "nbd_store_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    try
    {
        LocalProjectStore store = new();
        string path = Path.Combine(dir, "p.nbdproj");
        ProjectDocument doc = new();
        doc.Project.ProjectName = "First";
        store.SaveProjectAsync(path, doc).GetAwaiter().GetResult();
        doc.Project.ProjectName = "Second";
        store.SaveProjectAsync(path, doc).GetAwaiter().GetResult();
        Assert(store.LoadProjectAsync(path).GetAwaiter().GetResult().Project.ProjectName == "Second", "Expected the second save to replace the first.");
        Assert(!File.Exists(path + ".tmp"), "Expected no leftover temp file after save.");

        foreach (string bad in new[] { "null", "{\"Format\":\"something-else\"}" })
        {
            string badPath = Path.Combine(dir, "bad.nbdproj");
            File.WriteAllText(badPath, bad);
            bool threw = false;
            try { store.LoadProjectAsync(badPath).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { threw = true; }
            Assert(threw, $"Expected InvalidDataException loading '{bad}'.");
        }
    }
    finally
    {
        Directory.Delete(dir, recursive: true);
    }
}

static void DxfExportIsWellFormedAndCultureInvariant()
{
    BlastDesign design = DesignEngine.Calculate(VCutAuditInput());

    CultureInfo original = CultureInfo.CurrentCulture;
    string dxf;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        dxf = DxfExporter.BuildString(design);
    }
    finally
    {
        CultureInfo.CurrentCulture = original;
    }

    string[] lines = dxf.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    Assert(lines.Length > 0, "Expected non-empty DXF output.");
    Assert(lines[^1] == "EOF", $"Expected DXF to end with 'EOF', got '{lines[^1]}'.");

    int sectionCount = lines.Count(l => l == "SECTION");
    int endsecCount = lines.Count(l => l == "ENDSEC");
    Assert(sectionCount > 0, "Expected at least one SECTION.");
    Assert(sectionCount == endsecCount, $"Expected balanced SECTION/ENDSEC pairs, got {sectionCount} SECTION vs {endsecCount} ENDSEC.");

    // VAL-7: a DXF file is a sequence of (group code, value) line pairs. Parse them as pairs instead
    // of guessing which lines are codes: every even line is an integer code, and the value after it
    // must match what that code range holds (float for 10-59 and 210-239, integer for 60-99, 170-179
    // and 270-289). Empty values are kept, so a blank text value cannot shift the pairing.
    string[] rawLines = dxf.Replace("\r\n", "\n").Split('\n');
    if (rawLines.Length > 0 && rawLines[^1].Length == 0) rawLines = rawLines[..^1];
    Assert(rawLines.Length % 2 == 0, $"Expected DXF to be whole code/value line pairs, got {rawLines.Length} lines.");
    int pairSections = 0, pairEndsecs = 0;
    for (int i = 0; i + 1 < rawLines.Length; i += 2)
    {
        Assert(int.TryParse(rawLines[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code),
            $"DXF line {i + 1}: expected an integer group code, got '{rawLines[i]}'.");
        string value = rawLines[i + 1].Trim();
        if ((code is >= 10 and <= 59) || (code is >= 210 and <= 239))
        {
            Assert(double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number),
                $"DXF line {i + 2}: group code {code} needs an invariant-culture number, got '{value}'.");
        }
        else if ((code is >= 60 and <= 99) || (code is >= 170 and <= 179) || (code is >= 270 and <= 289))
        {
            Assert(int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                $"DXF line {i + 2}: group code {code} needs an integer, got '{value}'.");
        }
        else if (code == 0)
        {
            Assert(value.Length > 0, $"DXF line {i + 2}: group code 0 needs an entity or marker name.");
            if (value == "SECTION") pairSections++;
            else if (value == "ENDSEC") pairEndsecs++;
        }
    }
    Assert(rawLines[^2].Trim() == "0" && rawLines[^1].Trim() == "EOF", "Expected the last pair to be (0, EOF).");
    Assert(pairSections == pairEndsecs && pairSections > 0, $"Expected balanced (0, SECTION)/(0, ENDSEC) pairs, got {pairSections}/{pairEndsecs}.");
}

static void CsvHoleScheduleColumnCountsMatchHeader()
{
    BlastDesign design = DesignEngine.Calculate(VCutAuditInput());
    string csv = CsvExporter.BuildString(design);
    string[] lines = csv.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Where(l => !l.StartsWith('#'))
        .ToArray();
    Assert(lines.Length > 1, "Expected a header row plus at least one hole row.");
    int headerCount = SplitCsvLine(lines[0]).Count;
    Assert(headerCount > 1, "Expected multiple header columns.");
    for (int i = 1; i < lines.Length; i++)
    {
        int rowCount = SplitCsvLine(lines[i]).Count;
        Assert(rowCount == headerCount, $"Row {i} has {rowCount} columns but header has {headerCount}: '{lines[i]}'.");
    }
}

static void CsvEscapingDefusesFormulasAndQuotesCommas()
{
    BlastDesign design = DesignEngine.Calculate(VCutAuditInput());
    design.Input.ProjectName = "=cmd|'/C calc'!A1";
    design.Pattern.Holes[0].Remarks = "danger, comma";

    string csv = CsvExporter.BuildString(design);
    Assert(csv.Contains("\"danger, comma\""), "Expected a remark containing a comma to be quoted in the CSV output.");
    Assert(csv.Contains($"# BlastDesignMethod,{design.Input.BlastDesignMethod}"), "Test setup: expected the CSV header comment line to be present.");

    // Directly exercise the escaper used by the CSV exporters (the production risk this test
    // guards against: a leading '=' being interpreted as a spreadsheet formula on open).
    List<FieldResult> results = [ new FieldResult { FaceId = "=cmd|'/C calc'!A1", Chainage = "1+000, near portal" } ];
    string fieldCsv = FieldResultCsvExporter.BuildString(results);
    Assert(fieldCsv.Contains("'=cmd|'/C calc'!A1"), "Expected FieldResult FaceId starting with '=' to be defused with a leading apostrophe.");
    Assert(fieldCsv.Contains("\"1+000, near portal\""), "Expected FieldResult Chainage containing a comma to be quoted.");
}

static void FieldResultCsvRoundTripPreservesKeyFields()
{
    FieldResult original = new()
    {
        BlastRoundId = 42,
        BlastDate = new DateTime(2026, 3, 15),
        FaceId = "Face-12",
        Chainage = "3+250",
        ActualAdvance = 3.55,
        PlannedAdvance = 3.6,
        MeasuredOverbreak = 0.12,
        PPVMeasured = 8.25,
        VerifiedBy = "Engineer, P.E.",
        FieldRemarks = "Smooth round, minor overbreak on left wall"
    };

    string csv = FieldResultCsvExporter.BuildString([original]);
    List<FieldResult> parsed = FieldResultCsvExporter.ParseString(csv);

    Assert(parsed.Count == 1, $"Expected 1 parsed FieldResult, got {parsed.Count}.");
    FieldResult round = parsed[0];
    Assert(round.BlastRoundId == original.BlastRoundId, "BlastRoundId did not round-trip.");
    Assert(round.BlastDate == original.BlastDate, "BlastDate did not round-trip.");
    Assert(round.FaceId == original.FaceId, "FaceId did not round-trip.");
    Assert(round.Chainage == original.Chainage, "Chainage did not round-trip.");
    Assert(Math.Abs(round.ActualAdvance - original.ActualAdvance) < 1e-6, "ActualAdvance did not round-trip.");
    Assert(Math.Abs(round.PlannedAdvance - original.PlannedAdvance) < 1e-6, "PlannedAdvance did not round-trip.");
    Assert(Math.Abs(round.MeasuredOverbreak - original.MeasuredOverbreak) < 1e-6, "MeasuredOverbreak did not round-trip.");
    Assert(Math.Abs(round.PPVMeasured - original.PPVMeasured) < 1e-6, "PPVMeasured did not round-trip.");
    Assert(round.VerifiedBy == original.VerifiedBy, "VerifiedBy did not round-trip.");
    Assert(round.FieldRemarks == original.FieldRemarks, "FieldRemarks did not round-trip.");
}

static void HtmlReportEscapesProjectName()
{
    BlastDesign design = DesignEngine.Calculate(VCutAuditInput());
    design.Input.ProjectName = "<script>x</script>";

    string html = HtmlReportExporter.BuildString(design);
    Assert(!html.Contains("<script>x</script>"), "Expected the raw <script> tag to not appear unescaped in the HTML report.");
    Assert(html.Contains("&lt;script&gt;x&lt;/script&gt;"), "Expected the project name to appear HTML-escaped.");
}

static List<string> SplitCsvLine(string line)
{
    List<string> cells = [];
    StringBuilder cell = new();
    bool quoted = false;
    for (int i = 0; i < line.Length; i++)
    {
        char c = line[i];
        if (quoted)
        {
            if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
            else if (c == '"') quoted = false;
            else cell.Append(c);
        }
        else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
        else if (c == '"') quoted = true;
        else cell.Append(c);
    }
    cells.Add(cell.ToString());
    return cells;
}

/// <summary>Snapshot from the V-cut/Swedish-Holmberg path (DoED Table 3-26), taken from the engine
/// before the ENG-11 NTNU-only charging edit - unaffected by that change, so these guard against a
/// regression leaking into the V-cut path.</summary>
static void FieldVCutKeepsFullRoundOnSmallFaces()
{
    // ENG-1 (2026-09-25): geometry read from the owner's Nepali V-cut drawings (FieldVCutCompare).
    foreach (FieldVCutCompare.FieldCase c in FieldVCutCompare.Cases)
    {
        BlastDesign d = DesignEngine.Calculate(FieldVCutCompare.Input(c));
        Assert(VCutMethodEngine.UsedFieldStyle(d), $"{c.Name}: Auto style should pick the field V below 25 m2.");
        Assert(Math.Abs(d.Input.Advance - c.Advance) < 0.02, $"{c.Name}: advance {d.Input.Advance:0.00} should equal requested {c.Advance:0.00}.");
        List<BlastHole> cut = d.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
        Assert(cut.Count == c.CutHoles, $"{c.Name}: {cut.Count} cut holes, drawing has {c.CutHoles}.");
        foreach (BlastHole h in cut)
        {
            double toFace = 90 - Math.Abs(h.Angle);
            Assert(toFace is >= 78 and <= 88, $"{c.Name} {h.HoleId}: {toFace:0.0} deg to face outside the drawn 78-88 deg.");
            bool outerStage = h.Remarks.StartsWith("Field V stage 2", StringComparison.Ordinal);
            (double lo, double hi) = outerStage ? (0.65, 0.90) : (0.25, 0.45);
            Assert(Math.Abs(h.X) >= lo && Math.Abs(h.X) <= hi, $"{c.Name} {h.HoleId}: collar half-spread {Math.Abs(h.X):0.00} outside the drawn {lo:0.00}-{hi:0.00} m.");
            Assert(Math.Abs(h.BottomX) <= 0.16, $"{c.Name} {h.HoleId}: toe {h.BottomX:0.00} m from centreline; tips should close to 0.1-0.3 m apart.");
        }
        Assert(!d.Warnings.Any(w => w.Code is "W017" or "W018" or "W112"), $"{c.Name}: field V must not emit wide-V geometry warnings.");
        bool twoStage = c.W >= 4.2;
        Assert(cut.Any(h => h.Remarks.StartsWith("Field V stage 2", StringComparison.Ordinal)) == twoStage,
            $"{c.Name}: two-stage cut expected only on faces >= 4.2 m wide (drawn at FR-02 / FR-05 round 2, not at 3.15-3.9 m faces).");
        if (twoStage)
        {
            double inner = cut.Where(h => h.Remarks.StartsWith("Field V stage 1", StringComparison.Ordinal)).Max(h => h.DelayTimeMs);
            double outer = cut.Where(h => h.Remarks.StartsWith("Field V stage 2", StringComparison.Ordinal)).Min(h => h.DelayTimeMs);
            Assert(outer > inner, $"{c.Name}: outer stage must fire after the inner stage ({outer} vs {inner} ms).");
        }
    }
    DesignInput big = FieldVCutCompare.Input(FieldVCutCompare.Cases[0]);
    big.Width = 7.5; big.Height = 7.0; big.ArchRadius = 3.75; big.SidewallHeight = 3.25;
    Assert(!VCutMethodEngine.UsedFieldStyle(DesignEngine.Calculate(big)), "45 m2 face should keep the wide V (FR-01 headrace practice).");
}

static void DishedInvertLiftersReachCorners()
{
    // Compact 3.8 m horseshoe with a 0.35 m dished invert (the app's demo section): the lifter row
    // used to sit at the dish bottom and stop ~0.5 m short of each invert corner.
    foreach (CutMethod cut in new[] { CutMethod.Wedge, CutMethod.BurnParallel })
    {
        DesignInput input = OutcomeInput(cut, cut == CutMethod.Wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU,
            GeometryType.HorseshoeTunnel, 3.8, 3.8, 1.8);
        input.InvertDish = 0.35;
        input.FlatInvert = false;
        BlastDesign design = DesignEngine.Calculate(input);
        List<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).OrderBy(h => h.X).ToList();
        Assert(lifters.Count >= 3, $"{cut}: expected a lifter row.");
        Assert(lifters[0].X <= -1.9 + 0.30 && lifters[^1].X >= 1.9 - 0.30,
            $"{cut}: corner lifters at x={lifters[0].X:0.00}/{lifters[^1].X:0.00}, must reach within 0.30 m of the 1.90 m walls.");
        Assert(lifters.All(h => TunnelSectionCatalog.Contains(TunnelSectionCatalog.Build(input), h.X, h.Y)),
            $"{cut}: every lifter collar must lie inside the dished section.");
    }
}

static void Rmr89CatalogTotals()
{
    // Rock Excavation Handbook Table 2.5.-1 (Bieniawski 1989): best bands sum to 100, worst to 0 (clamped
    // from -12), and the parameter maxima are 15/20/20/30/15 with a 0..-12 tunnel orientation adjustment.
    Assert(Rmr89Catalog.Total([0, 0, 0, 0, 0, 0]) == 100, "All best bands must give RMR 100.");
    Assert(Rmr89Catalog.Total([6, 4, 4, 4, 4, 4]) == 0, "All worst bands must clamp to RMR 0.");
    int[] maxima = [.. Rmr89Catalog.All.Select(p => p.Bands.Max(b => b.Rating))];
    Assert(maxima.SequenceEqual([15, 20, 20, 30, 15, 0]), $"Parameter maxima {string.Join("/", maxima)} must be 15/20/20/30/15/0.");
    Assert(Rmr89Catalog.OrientationTunnels.Bands.Min(b => b.Rating) == -12, "Tunnel orientation adjustment must reach -12.");
    // Typical Nepal gneiss: UCS 50-100 (7) + RQD 50-75 (13) + spacing 200-600 (10) + slightly rough
    // highly weathered (20) + damp (10) + fair (-5) = 55.
    Assert(Rmr89Catalog.Total([2, 2, 2, 2, 1, 2]) == 55, "Worked example must total 55.");
    Assert(Rmr89Catalog.StrengthBandFor(120) == 1 && Rmr89Catalog.RqdBandFor(80) == 1, "Band lookup by measured value.");
}

static void Eng26CutValidityGuards()
{
    // Same input as Probe.cs SweepMake: 6.4 x 6.15 horseshoe, adv 3.0, 45 mm holes, 32 mm cartridge, rho 1150, RWS 80.
    static DesignInput Make(double rmr, int nRelief) => new()
    {
        ProjectName = "s", TunnelName = "s", Chainage = "0", GeometryType = GeometryType.HorseshoeTunnel, Width = 6.4, Height = 6.15, ArchRadius = 3.2, SidewallHeight = 2.95,
        Advance = 3.0, HoleDiameter = 45, EmptyHoleDiameter = 102, EmptyHoleCount = nRelief,
        ExplosiveSnapshot = new ExplosiveProduct { Density = 1150, CartridgeDiameter = 32, RWS = 80, VOD = 4500 },
        CutMethod = CutMethod.BurnParallel, BlastDesignMethod = BlastDesignMethod.NTNU, DrillingEquipment = DrillingEquipment.BoomJumbo, LookoutAngle = 3, MaxPracticalDepth = 6.0, MaxChargePerDelay = 500,
        RockType = RockType.Gneiss, RMR = rmr, QValue = 0
    };

    // ENG-19 (2026-12-04): the geometry these guards measured is corrected. Before the fix these rows gave
    // bridges of 50 / 17 / -8 / -28 mm (3 x 102 mm) and a 4-hole cut with 37 mm (1 x 102 mm, RMR 75).
    // Now every row must clear NTNU Table 3.1 and the drilling deviation, with a cut that can open.
    (double Rmr, int Relief)[] rows = [(55, 3), (65, 3), (75, 3), (85, 3), (75, 1)];
    foreach (var row in rows)
    {
        string label = $"RMR {row.Rmr} relief {row.Relief}";
        BlastDesign design = DesignEngine.Calculate(Make(row.Rmr, row.Relief));
        double Trace(string item) => design.MethodTrace.First(t => t.Item == item).Value;
        int cutHoles = design.Pattern.Holes.Count(h => h.Group == HoleGroupType.Cut);
        double epExpected = 0.02 * design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Max(h => h.Length) + 0.03;
        double bridge = Trace("Cut: minimum rock bridge");
        double aDg = Trace("Cut: nearest charged-to-relief distance (in relief diameters)");
        Assert(cutHoles >= 8, $"{label}: charged cut holes {cutHoles}, expected at least 8.");
        Assert(Math.Abs(Trace("Cut: drilling deviation at hole bottom E_p") - epExpected) <= 0.001, $"{label}: E_p {Trace("Cut: drilling deviation at hole bottom E_p"):0.000}, expected {epExpected:0.000}.");
        Assert(bridge >= epExpected - 0.001, $"{label}: bridge {bridge:0.000} m is below E_p {epExpected:0.000} m.");
        Assert(aDg >= 1.5 && aDg <= 2.0 + 0.01, $"{label}: a/dg {aDg:0.00} is outside NTNU Table 3.1 (1.5-2.0).");
        Assert(Math.Abs(aDg - 1.75) <= 0.02, $"{label}: a/dg {aDg:0.00}, expected the Table 3.1 midpoint 1.75.");
        Assert(!design.Warnings.Any(w => w.Code is "W119" or "W120"), $"{label}: W119/W120 must not fire ({string.Join(",", design.Warnings.Where(w => w.Code is "W119" or "W120").Select(w => w.Code + ":" + w.Severity))}).");
    }

    // Radius floor: one relief hole at the centre needs exactly the required distance; a hole on a
    // diagonal pushes that diagonal's corner out by its own offset.
    Assert(Math.Abs(NtnuMethodEngine.FirstQuadrangleRadiusFloor([(0, 0)], 0.1785) - 0.1785) <= 1e-9, "Radius floor, single relief hole.");
    double off = 0.061;
    Assert(Math.Abs(NtnuMethodEngine.FirstQuadrangleRadiusFloor([(off, off)], 0.1785) - (0.1785 + off * Math.Sqrt(2.0))) <= 1e-9, "Radius floor, relief hole on a diagonal.");
}

static class Eng11Snapshot
{
    // Re-approved by owner 2026-12-07 (ENG-36 equal-arc contour spacing): 96.14 -> 90.26 kg (fewer contour holes).
    // Re-pinned 2026-12-12 for ENG-46 (owner: "do what is the good blasting pattern"): 90.26 -> 92.22 kg (wall-foot contour holes).
    public const double VCutTotalChargeKg = 92.22;
    public const double VCutSpecificCharge = 1.073423; // ENG-46 2026-12-12 (wall-foot contour holes); was 1.050609 (ENG-36), 1.119051
}

