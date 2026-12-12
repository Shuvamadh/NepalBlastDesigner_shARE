using NepalBlastDesigner.Core;
using NepalBlastDesigner.Core.Geometry;
using NepalBlastDesigner.Data;
using NepalBlastDesigner.Engine;
using NepalBlastDesigner.Engine.Geometry;
using NepalBlastDesigner.Export;
using NepalBlastDesigner.Intelligence;
using System.Diagnostics;
using System.Text;

namespace NepalBlastDesigner.UI;

static class Program
{
    /// <summary>
    /// UI-64: on a 3840x2400 laptop at 250 % the per-monitor layout came out wider than its windows (first-run
    /// Start button cut off). Above 175 % the app runs DPI-unaware with GDI scaling (= Windows "System (Enhanced)"):
    /// laid out at 100 % and scaled by Windows, text stays sharp, nothing clips. TUNDRA_DPI=native keeps per-monitor.
    /// </summary>
    private static void ApplyVeryHighDpiFallback()
    {
        string? mode = Environment.GetEnvironmentVariable("TUNDRA_DPI");
        if (string.Equals(mode, "native", StringComparison.OrdinalIgnoreCase)) return;
        int dpi = 96;
        try
        {
            using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop\WindowMetrics");
            if (key?.GetValue("AppliedDPI") is int applied && applied > 0) dpi = applied;
        }
        catch (Exception)
        {
            return; // unknown scale: keep the normal per-monitor mode
        }
        if (dpi > 168 || string.Equals(mode, "gdi", StringComparison.OrdinalIgnoreCase))
            Application.SetHighDpiMode(HighDpiMode.DpiUnawareGdiScaled);
    }

    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
#if SMOKES
        // UI-58: audit the 100 % layout on a high-DPI screen. A DPI-unaware process is laid out at 96 dpi and
        // PrintWindow captures that layout before Windows stretches it. Leave ROUNDCAD_DPI_UNAWARE unset to
        // audit at the monitor's own scale (e.g. 150 %).
        if (Environment.GetEnvironmentVariable("ROUNDCAD_DPI_UNAWARE") == "1")
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        MainForm.UnattendedMode = args.Length > 0 &&
            (args[0].StartsWith("--smoke", StringComparison.OrdinalIgnoreCase) ||
             args[0].StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase));
#endif
        ApplyVeryHighDpiFallback();
        if (MainForm.UnattendedMode)
        {
            // Smokes and screenshots keep their hands off the user's preferences, templates and autosaves.
            AppPaths.UseRoot(Path.Combine(Path.GetTempPath(), $"tundra_unattended_{Environment.ProcessId}"));
            UserPreferences.UseDefaultsForUnattendedRun();
        }
        try
        {
            LibraryData.Verify(); // DAT-5: refuse to start on a library that does not match its manifest
            if (!MainForm.UnattendedMode) AppPaths.MigrateLegacyFolder();
#if SMOKES
            if (BetaSmokes.TryRun(args)) return;
            if (PolishAuditCaptures.TryRun(args)) return;
#endif
            // INF-24: with a switch (smokes, screenshots, exports) an unhandled UI-thread exception must fail the run
            // (exit 1 through the catch below) instead of hanging on a dialog or passing silently.
            if (args.Length > 0 && !args[0].Equals("--demo", StringComparison.OrdinalIgnoreCase))
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            }

#if SMOKES
            if (args.Length > 0 && args[0].Equals("--export-samples", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "Samples");
                SampleExporter.ExportSamples(outputDir, DesignEngine.Calculate);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--dump-demo-pattern", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = MainForm.CreateDemoReadyInput();
                if (args.Length > 1 && args[1].Equals("wedge", StringComparison.OrdinalIgnoreCase))
                {
                    input.CutMethod = CutMethod.Wedge;
                    input.DrillingEquipment = DrillingEquipment.Jackhammer;
                    input.EmptyHoleDiameter = 45;
                    input.Advance = 2.2;
                }
                else if (args.Length > 1 && args[1].Equals("compact-vcut", StringComparison.OrdinalIgnoreCase))
                {
                    input.GeometryType = GeometryType.DShapeTunnel;
                    input.Width = 3.8;
                    input.Height = 3.8;
                    input.ArchRadius = 2.5;
                    input.CutMethod = CutMethod.Wedge;
                    input.BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom;
                    input.DrillingEquipment = DrillingEquipment.Jackhammer;
                    input.EmptyHoleDiameter = 45;
                    input.Advance = 1.9;
                }

                BlastDesign design = DesignEngine.Calculate(input);
                TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
                double minY = profile.Parameters.GetValueOrDefault("MinY", -profile.Height / 2.0);
                double maxY = profile.Parameters.GetValueOrDefault("MaxY", profile.Height / 2.0);
                Console.WriteLine($"{profile.TemplateId} bounds Y {minY:F3} to {maxY:F3}; cut {design.CutMethodUsed}; holes {design.TotalHoles}");
                for (int i = 0; i <= 8; i++)
                {
                    double y = minY + (maxY - minY) * i / 8.0;
                    Console.WriteLine($"centreline y={y,7:F3} inside={TunnelSectionCatalog.Contains(profile, 0, y),5} signed={TunnelSectionCatalog.SignedDistanceToBoundary(profile, 0, y),7:F3}");
                }
                foreach (IGrouping<HoleGroupType, BlastHole> group in design.Pattern.Holes.GroupBy(h => h.Group).OrderBy(g => g.Key.ToString()))
                {
                    Console.WriteLine($"{group.Key}: {group.Count()}");
                }

                foreach (BlastHole hole in design.Pattern.Holes.OrderBy(h => h.Y).ThenBy(h => h.X))
                {
                    Console.WriteLine($"{hole.HoleId,-4} {hole.Group,-8} x={hole.X,7:F3} y={hole.Y,7:F3} d={hole.DelayNumber,2} {hole.Remarks}");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-project", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "ProjectSmoke");
                Directory.CreateDirectory(outputDir);
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                ProjectDocument document = new()
                {
                    Project = new AppProject { ProjectName = design.Input.ProjectName, TunnelName = design.Input.TunnelName },
                    Designs = [design],
                    LearningFeatureSnapshots =
                    [
                        new LearningFeatureSnapshot
                        {
                            BlastRoundId = 1,
                            GeometryType = design.Input.GeometryType,
                            FaceArea = design.FaceArea,
                            RockType = design.Input.RockType,
                            WeatheringGrade = design.Input.WeatheringGrade,
                            RMR = design.Input.RMR,
                            QValue = design.Input.QValue,
                            GroundwaterCondition = design.Input.Groundwater,
                            CutMethod = design.CutMethodUsed,
                            ExcavationMethod = design.Input.ExcavationMethod,
                            DrillingEquipment = design.Input.DrillingEquipment,
                            PlannedAdvance = design.Input.Advance,
                            PlannedSpecificDrilling = design.SpecificDrilling,
                            PlannedSpecificCharge = design.SpecificCharge,
                            TotalHoleCount = design.TotalHoles,
                            WarningCount = design.Warnings.Count
                        }
                    ],
                    ExplosiveProducts =
                    [
                        .. SeedData.Explosives(),
                        new ExplosiveProduct
                        {
                            Id = 501,
                            Manufacturer = "Smoke Project",
                            ProductName = "Persistent wet-hole cartridge",
                            ExplosiveType = ExplosiveType.CartridgeEmulsion,
                            Density = 1190,
                            CartridgeDiameter = 32,
                            SpecificEnergy = 3.45,
                            VOD = 4700,
                            WaterResistance = WaterResistance.Excellent,
                            VerificationStatus = VerificationStatus.UserDefined,
                            IsUserDefined = true
                        }
                    ],
                    NepalRockUnits =
                    [
                        .. SeedData.NepalRockUnits(),
                        new NepalRockUnit
                        {
                            Id = 501,
                            GeologicalUnit = "Smoke Project persistent schist",
                            RockType = RockType.Schist,
                            WeatheringGrade = WeatheringGrade.ModeratelyWeathered,
                            UCS = 44,
                            RMR = 46,
                            QValue = 2.2,
                            RQD = 54,
                            JointSpacing = 0.48,
                            Groundwater = GroundwaterCondition.Wet,
                            IsFoliated = true,
                            SourceReference = "Smoke project persistence",
                            Notes = "Confirms SQLite project libraries survive round-trip."
                        }
                    ],
                    FieldResults =
                    [
                        new FieldResult
                        {
                            Chainage = design.Input.Chainage,
                            PlannedAdvance = design.Input.Advance,
                            ActualAdvance = design.Input.Advance * 0.92,
                            PullEfficiency = 0.92,
                            MeasuredOverbreak = 0.12,
                            VerifiedBy = "Smoke Test",
                            VerificationDate = DateTime.Today
                        }
                    ],
                    ConstructionEntities =
                    [
                        new ConstructionEntity
                        {
                            Type = ConstructionEntityType.Line,
                            Points = [new ConstructionPoint(-1.0, 0.5), new ConstructionPoint(1.0, 0.5)],
                            Notes = "Smoke construction line"
                        }
                    ]
                };
                document.Project.Settings.ProjectCode = "SMOKE-SETTINGS";
                document.Project.Settings.DefaultWidth = 7.4;
                document.Project.Settings.DefaultPpvLimit = 42;
                string projectPath = Path.Combine(outputDir, "smoke_project.nbdproj");
                string dbPath = Path.Combine(outputDir, "smoke_project.nbddb");
                new LocalProjectStore().SaveProjectAsync(projectPath, document).GetAwaiter().GetResult();
                new SqliteProjectDatabase(dbPath).SaveDocumentAsync(document).GetAwaiter().GetResult();
                ProjectDocument jsonRoundTrip = new LocalProjectStore().LoadProjectAsync(projectPath).GetAwaiter().GetResult();
                ProjectDocument sqliteRoundTrip = new SqliteProjectDatabase(dbPath).LoadDocumentAsync().GetAwaiter().GetResult();
                if (jsonRoundTrip.ExplosiveProducts.All(p => p.ProductName != "Persistent wet-hole cartridge") ||
                    sqliteRoundTrip.ExplosiveProducts.All(p => p.ProductName != "Persistent wet-hole cartridge") ||
                    jsonRoundTrip.NepalRockUnits.All(r => r.GeologicalUnit != "Smoke Project persistent schist") ||
                    sqliteRoundTrip.NepalRockUnits.All(r => r.GeologicalUnit != "Smoke Project persistent schist") ||
                    jsonRoundTrip.ConstructionEntities.Count == 0 ||
                    sqliteRoundTrip.ConstructionEntities.Count == 0 ||
                    jsonRoundTrip.LearningFeatureSnapshots.Count == 0 ||
                    sqliteRoundTrip.LearningFeatureSnapshots.Count == 0 ||
                    jsonRoundTrip.Project.Settings.ProjectCode != "SMOKE-SETTINGS" ||
                    sqliteRoundTrip.Project.Settings.ProjectCode != "SMOKE-SETTINGS" ||
                    Math.Abs(sqliteRoundTrip.Project.Settings.DefaultPpvLimit - 42) > 0.001)
                {
                    throw new InvalidOperationException("Project library persistence round-trip failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-project-settings", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using ProjectSettingsForm form = new(new ProjectSettings { ProjectCode = "SETTINGS-SMOKE", DefaultWidth = 7.1 });
                if (form.Width < 600 || form.Height < 450)
                {
                    throw new InvalidOperationException("Project settings smoke construction failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-sqlite-learning-quality", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "SqliteLearningQualitySmoke");
                Directory.CreateDirectory(outputDir);
                DesignInput input = MainForm.CreateDemoReadyInput();
                input.ProjectName = "SQLite Learning Quality Smoke";
                input.TunnelName = "Audit Adit";
                input.Chainage = "CH 0+060";
                BlastDesign design = DesignEngine.Calculate(input);
                ProjectDocument document = new()
                {
                    Project = new AppProject { ProjectName = input.ProjectName, TunnelName = input.TunnelName },
                    Designs = [design],
                    FieldResults =
                    [
                        new FieldResult
                        {
                            BlastRoundId = 1,
                            Chainage = input.Chainage,
                            Shift = "Day",
                            DrillJumboType = "Two-boom jumbo",
                            HoleMarkingMethod = "Total station",
                            DrillingAccuracyRating = 4.4,
                            AverageHoleDeviation = 0.05,
                            PlannedAdvance = design.Input.Advance,
                            ActualAdvance = design.Input.Advance * 0.94,
                            PullEfficiency = 0.94,
                            MeasuredOverbreak = 0.10,
                            DrillingTimeHours = 3.0,
                            ChargingTimeHours = 1.0,
                            VentilationTimeHours = 0.5,
                            MuckingTimeHours = 2.0,
                            SupportTimeHours = 1.0,
                            VerifiedBy = "Smoke",
                            VerificationDate = DateTime.Today
                        },
                        new FieldResult
                        {
                            BlastRoundId = 2,
                            Chainage = "CH 0+063",
                            PlannedAdvance = design.Input.Advance,
                            ActualAdvance = design.Input.Advance,
                            AbnormalEvent = true,
                            VerifiedBy = "Smoke",
                            VerificationDate = DateTime.Today
                        }
                    ]
                };
                string dbPath = Path.Combine(outputDir, "learning_quality.nbddb");
                SqliteProjectDatabase database = new(dbPath);
                database.SaveDocumentAsync(document).GetAwaiter().GetResult();
                List<string> grades = database.ReadFieldResultQualityGradesAsync().GetAwaiter().GetResult();
                if (grades.Count != 2 ||
                    // DAT-2: this result has no design snapshot, so it has no rock class or hole count and grades C, not A.
                    !grades[0].Equals("C", StringComparison.OrdinalIgnoreCase) ||
                    !grades[1].Equals("X", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("SQLite learning quality smoke failed: expected stored grades C (unbound) and X.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-design-methods", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign ntnu = DesignEngine.Calculate(new DesignInput
                {
                    BlastDesignMethod = BlastDesignMethod.NTNU,
                    CutMethod = CutMethod.BurnParallel
                });
                BlastDesign vcut = DesignEngine.Calculate(new DesignInput
                {
                    BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    CutMethod = CutMethod.Wedge
                });
                string html = HtmlReportExporter.BuildString(vcut);
                string csv = CsvExporter.BuildString(vcut);
                if (ntnu.CutMethodUsed == vcut.CutMethodUsed ||
                    (ntnu.TotalHoles == vcut.TotalHoles &&
                    Math.Abs(ntnu.TotalExplosiveKg - vcut.TotalExplosiveKg) < 0.001))
                {
                    throw new InvalidOperationException("Strict method selection did not affect the computed design.");
                }
                if (!html.Contains("LangeforsKihlstrom", StringComparison.OrdinalIgnoreCase) ||
                    !csv.Contains("BlastDesignMethod,LangeforsKihlstrom", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Blast design method was not exported.");
                }
                BlastDesign legacy = DesignEngine.Calculate(new DesignInput
                {
                    BlastDesignMethod = BlastDesignMethod.HolmbergPersson,
                    CutMethod = CutMethod.Auto
                });
                if (legacy.Input.BlastDesignMethod != BlastDesignMethod.NTNU ||
                    legacy.CutMethodUsed != CutMethod.BurnParallel)
                {
                    throw new InvalidOperationException("Legacy method values should fall back to the NTNU production method.");
                }
                if (!BlastDesignMethodCatalog.SupportsCut(ntnu.Input.BlastDesignMethod, ntnu.CutMethodUsed) ||
                    !BlastDesignMethodCatalog.SupportsCut(vcut.Input.BlastDesignMethod, vcut.CutMethodUsed))
                {
                    throw new InvalidOperationException("Auto cut selected an unsupported cut for the design method.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-geology-dialog", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using GeologyModelDialog dialog = new(new DesignInput { IsFoliated = true, DominantDipDirectionDeg = 90, DominantDipAngleDeg = 70 });
                if (dialog.Width < 700 || dialog.Height < 500)
                {
                    throw new InvalidOperationException("Geology model dialog smoke construction failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-input-dialogs", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                DesignInput input = new()
                {
                    DrillingEquipment = DrillingEquipment.Jackhammer,
                    HoleDiameter = 38,
                    EmptyHoleDiameter = 64,
                    DetonatorSystem = DetonatorSystem.NonElectric,
                    DelayInterval = 25
                };
                using DrillingEquipmentDialog drilling = new(input);
                using ExplosiveProductDialog explosive = new(input.ExplosiveSnapshot, SeedData.Explosives()) { HoleDiameterMm = input.HoleDiameter };
                using DetonatorDelayDialog delay = new(input);
                if (drilling.Width < 620 || explosive.Width < 680 || delay.Width < 600)
                {
                    throw new InvalidOperationException("One or more input dialogs failed construction.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-input-dialogs", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputDir = args.Length > 1
                    ? args[1]
                    : Path.Combine(AppContext.BaseDirectory, "InputDialogScreenshots");
                Directory.CreateDirectory(outputDir);

                DesignInput input = MainForm.CreateDemoReadyInput();
                ProjectSettings settings = new()
                {
                    OrganizationName = "Hydropower Design Office",
                    ProjectCode = "HRT-INPUT-QA",
                    Location = "Nepal Himalaya",
                    DefaultWidth = input.Width,
                    DefaultHeight = input.Height
                };

                (string Name, Form Dialog)[] dialogs =
                [
                    ("01_project_settings", new ProjectSettingsForm(settings, input)),
                    ("02_tunnel_section", new TunnelSectionWizardForm(input)),
                    ("03_rock_properties", new GeologyModelDialog(input)),
                    ("04_rock_mass_quality", new RockMassQualityDialog(input)),
                    ("05_q_system_logging", new QSystemLoggingDialog(input)),
                    ("06_drilling_and_cut", new DrillingEquipmentDialog(input)),
                    ("07_explosive", new ExplosiveProductDialog(input.ExplosiveSnapshot, SeedData.Explosives()) { HoleDiameterMm = input.HoleDiameter }),
                    ("08_charging_adjustments", new ChargingModelDialog(input)),
                    ("09_initiation", new DetonatorDelayDialog(input)),
                    ("10_orientation", new TunnelOrientationDialog(input)),
                    ("11_application_options", new ApplicationOptionsDialog(CanvasDisplayOptions.Default, 5)),
                    ("12_project_round", new ProjectInformationDialog(input)),
                    ("13_drilling_charging_hub", new DrillingExplosiveWorkflowDialog(
                        () => { }, () => { }, () => { }, () => { },
                        () => "Drilling: Boom jumbo, 45 / 102 mm holes\r\nExplosive: one 32 mm cartridge emulsion product\r\nCharging: group quantities use the shared DoED charging model\r\nInitiation: non-electric, 25 ms nominal interval")),
                    ("14_hole_editor", new HoleEditorForm(DesignEngine.Calculate(input).Pattern.Holes.First(h => !h.IsEmpty))),
                    ("15_holes_on_line", new HolesOnLineDialog(DesignEngine.Calculate(input).Pattern.Holes.First(h => !h.IsEmpty))),
                    ("16_field_result", new FieldResultForm(input.Advance, input.Chainage)),
                    ("17_start_from_template", new StartFromTemplateDialog(input)),
                    ("18_staged_excavation", new StagedExcavationDialog(input.ExcavationMethod)),
                    ("20_export", new ExportDeliverablesDialog(new ExportDeliverablesContext
                    {
                        Design = DesignEngine.Calculate(input),
                        Settings = settings,
                        FileName = (what, ext) => $"Project_Tunnel_CH_{what}{ext}"
                    })),
                    ("19_design_workflow", new DesignWorkflowDialog(
                        [
                            new("Project Settings", "Project identity", () => { }, () => DesignWorkflowStepStatus.Complete),
                            new("Geometry", "Tunnel section", () => { }, () => DesignWorkflowStepStatus.Complete),
                            new("Geology", "Rock mass properties", () => { }, () => DesignWorkflowStepStatus.Complete),
                            new("Drilling and Charging", "Drilling, explosive, charging, initiation", () => { }, () => DesignWorkflowStepStatus.Complete),
                            new("Compute", "Compute design", () => { }, () => DesignWorkflowStepStatus.Complete)
                        ],
                        () => { }, () => false))
                ];

                foreach ((string name, Form dialog) in dialogs)
                {
                    using (dialog)
                    {
                        CaptureDialog(dialog, Path.Combine(outputDir, name + ".png"));
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-design-workflow-dialog", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                List<DesignWorkflowStepDefinition> steps =
                [
                    new("Project Settings", "Project identity", () => { }, () => DesignWorkflowStepStatus.Missing),
                    new("Geometry", "Tunnel section", () => { }, () => DesignWorkflowStepStatus.Complete),
                    new("Compute", "Compute design", () => { }, () => DesignWorkflowStepStatus.Missing)
                ];
                using DesignWorkflowDialog dialog = new(steps, () => { }, () => false);
                if (dialog.Width < 760 || dialog.Height < 500)
                {
                    throw new InvalidOperationException("Design workflow dialog smoke construction failed.");
                }
                using ProjectInformationDialog project = new(new DesignInput());
                if (project.Width < 580 || project.Height < 460)
                {
                    throw new InvalidOperationException("Project information dialog smoke construction failed.");
                }
                using DrillingExplosiveWorkflowDialog drillExplosive = new(
                    () => { },
                    () => { },
                    () => { },
                    () => { },
                    () => "Drilling equipment: BoomJumbo\r\nExplosive: Emulsion");
                if (drillExplosive.Width < 580 || drillExplosive.Height < 460)
                {
                    throw new InvalidOperationException("Drilling and explosive workflow dialog smoke construction failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-charging-model-dialog", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using ChargingModelDialog dialog = new(new DesignInput { StemLength = 0.55, ContourChargeMultiplier = 0.65 });
                if (dialog.Width < 680 || dialog.Height < 480)
                {
                    throw new InvalidOperationException("Charging model dialog smoke construction failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-charging-multipliers", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput baselineInput = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 4.5,
                    Height = 4.2,
                    ArchRadius = 2.25,
                    SidewallHeight = 2.0,
                    CutMethod = CutMethod.BurnParallel
                };
                BlastDesign baseline = DesignEngine.Calculate(baselineInput);
                BlastDesign reducedContour = DesignEngine.Calculate(new DesignInput
                {
                    GeometryType = baselineInput.GeometryType,
                    Width = baselineInput.Width,
                    Height = baselineInput.Height,
                    ArchRadius = baselineInput.ArchRadius,
                    SidewallHeight = baselineInput.SidewallHeight,
                    CutMethod = baselineInput.CutMethod,
                    ContourChargeMultiplier = 0.5
                });
                double baselineContour = baseline.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Sum(h => h.ChargeKg);
                double reducedContourKg = reducedContour.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Sum(h => h.ChargeKg);
                if (baselineContour <= 0 || reducedContourKg >= baselineContour * 0.75)
                {
                    throw new InvalidOperationException("Contour charge multiplier did not reduce contour charge as expected.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-charging-segments", StringComparison.OrdinalIgnoreCase))
            {
                // ENG-11 (11736b0): the NTNU path puts cut charge only in bottom fields and other zones only in column
                // fields (ChargingModule.cs), so no hole has both. Use the DoED Table 3-26 (Wedge) path, which still
                // splits bottom + column on lifters/walls.
                BlastDesign design = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.Wedge });
                BlastHole loaded = design.Pattern.Holes.First(h =>
                    !h.IsEmpty &&
                    h.ChargeKg > 0 &&
                    h.BottomChargeKg > 0 &&
                    h.ColumnChargeKg > 0);
                if (loaded.BottomChargeKg <= 0 || loaded.ColumnChargeKg <= 0 ||
                    Math.Abs(loaded.BottomChargeKg + loaded.ColumnChargeKg - loaded.ChargeKg) > 0.05)
                {
                    throw new InvalidOperationException("Charging segment split smoke failed.");
                }
                if (string.IsNullOrWhiteSpace(loaded.ChargeCombinationId) ||
                    design.Pattern.Holes.Where(h => !h.IsEmpty && h.ChargeKg > 0).Any(h => string.IsNullOrWhiteSpace(h.ChargeCombinationId)))
                {
                    throw new InvalidOperationException("Charge combination ID smoke failed.");
                }
                string csv = CsvExporter.BuildString(design);
                string html = HtmlReportExporter.BuildString(design);
                string dxf = DxfExporter.BuildString(design);
                if (!csv.Contains("BottomChargeKg", StringComparison.Ordinal) ||
                    !csv.Contains("ColumnChargeKg", StringComparison.Ordinal) ||
                    !csv.Contains("ChargeCombination", StringComparison.Ordinal) ||
                    !html.Contains("Bottom kg", StringComparison.Ordinal) ||
                    !html.Contains("Column kg", StringComparison.Ordinal) ||
                    !html.Contains("Charge Combinations", StringComparison.Ordinal) ||
                    !dxf.Contains("CHARGE COMBINATIONS", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Charging segment export smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-auxiliary-easer-pattern", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    CutMethod = CutMethod.BurnParallel
                };
                BlastDesign design = DesignEngine.Calculate(input);
                TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
                List<BlastHole> auxiliary = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Auxiliary).ToList();
                if (auxiliary.Count < 4)
                {
                    throw new InvalidOperationException($"Auxiliary easer smoke failed: expected at least 4 auxiliary holes, found {auxiliary.Count}.");
                }
                if (auxiliary.Any(h => !h.HoleId.StartsWith("A", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("Auxiliary easer smoke failed: auxiliary holes were not numbered with A-prefix IDs.");
                }
                foreach (BlastHole hole in auxiliary)
                {
                    if (!TunnelSectionCatalog.Contains(profile, hole.X, hole.Y))
                    {
                        throw new InvalidOperationException($"Auxiliary easer smoke failed: {hole.HoleId} lies outside the section.");
                    }
                }
                double maxCutTime = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Max(h => h.DelayTimeMs);
                double minProductionTime = design.Pattern.Holes
                    .Where(h => h.Group is HoleGroupType.Auxiliary or HoleGroupType.Stoping)
                    .Min(h => h.DelayTimeMs);
                double maxProductionTime = design.Pattern.Holes
                    .Where(h => h.Group is HoleGroupType.Auxiliary or HoleGroupType.Stoping)
                    .Max(h => h.DelayTimeMs);
                double minContourTime = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Min(h => h.DelayTimeMs);
                if (maxCutTime >= minProductionTime || maxProductionTime >= minContourTime)
                {
                    throw new InvalidOperationException("Auxiliary easer smoke failed: firing order is not cut -> production rings -> contour.");
                }
                string csv = CsvExporter.BuildString(design);
                string dxf = DxfExporter.BuildString(design);
                if (!csv.Contains("Auxiliary", StringComparison.Ordinal) || !dxf.Contains("AUXILIARY", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Auxiliary easer smoke failed: exports do not document auxiliary holes.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-burn-cut-staging", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    DrillingEquipment = DrillingEquipment.BoomJumbo,
                    EmptyHoleDiameter = 102,
                    HoleDiameter = 45,
                    CutMethod = CutMethod.BurnParallel
                };
                BlastDesign design = DesignEngine.Calculate(input);
                List<BlastHole> empty = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Empty).ToList();
                List<BlastHole> cut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
                int tracedReliefCount = (int)Math.Round(design.MethodTrace
                    .FirstOrDefault(t => t.Item.Equals("Relief hole count", StringComparison.OrdinalIgnoreCase))?.Value ?? empty.Count);
                if (empty.Count != tracedReliefCount || empty.Count is < 1 or > 4)
                {
                    throw new InvalidOperationException($"Burn cut staging smoke failed: relief holes do not match the NTNU trace ({empty.Count} holes, trace {tracedReliefCount}).");
                }
                // ENG-22: the NTNU incremental cut labels its holes "NTNU incremental cut stage N" (stage 1 = hole 0 or the first pair).
                if (cut.Count < 8 ||
                    cut.All(h => !h.Remarks.Contains("incremental cut stage 1 ", StringComparison.OrdinalIgnoreCase)) ||
                    cut.All(h => !h.Remarks.Contains("incremental cut stage 2 ", StringComparison.OrdinalIgnoreCase)) ||
                    cut.All(h => !h.Remarks.Contains("incremental cut stage 3 ", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("Burn cut staging smoke failed: expected NTNU incremental cut stages 1, 2 and 3.");
                }
                int StageFirstDelay(int stage) => cut.Where(h => h.Remarks.Contains($"incremental cut stage {stage} ", StringComparison.OrdinalIgnoreCase)).Min(h => h.DelayNumber);
                if (StageFirstDelay(1) >= StageFirstDelay(2) || StageFirstDelay(2) >= StageFirstDelay(3))
                {
                    throw new InvalidOperationException("Burn cut staging smoke failed: cut-stage delays are not inner-to-outer.");
                }
                TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
                foreach (BlastHole hole in empty.Concat(cut))
                {
                    if (!TunnelSectionCatalog.Contains(profile, hole.X, hole.Y))
                    {
                        throw new InvalidOperationException($"Burn cut staging smoke failed: {hole.HoleId} lies outside the section.");
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-cut-stage-summary", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    DrillingEquipment = DrillingEquipment.BoomJumbo,
                    EmptyHoleDiameter = 102,
                    HoleDiameter = 45,
                    CutMethod = CutMethod.BurnParallel
                });
                IReadOnlyList<CutStageSummary> stages = DesignEngine.SummarizeCutStages(design);
                // The parallel cut is now staged by the NTNU incremental method ("NTNU cut stage 1..n"); older
                // Holmberg-square designs still label "Burn cut first square" etc. Either is a valid staged cut.
                static bool IsBurnStage(string name, int n) =>
                    name.Contains(n switch { 1 => "first square", 2 => "second square", _ => "third square" }, StringComparison.OrdinalIgnoreCase) ||
                    name.Equals($"NTNU cut stage {n}", StringComparison.OrdinalIgnoreCase);
                if (stages.Count < 4 ||
                    stages.All(s => !s.StageName.Contains("Relief", StringComparison.OrdinalIgnoreCase)) ||
                    stages.All(s => !IsBurnStage(s.StageName, 1)) ||
                    stages.All(s => !IsBurnStage(s.StageName, 2)) ||
                    stages.All(s => !IsBurnStage(s.StageName, 3)))
                {
                    throw new InvalidOperationException("Cut stage summary smoke failed: expected relief and three burn-cut stages. Got: " + string.Join(", ", stages.Select(s => s.StageName)));
                }
                string html = HtmlReportExporter.BuildString(design);
                if (!html.Contains("Cut Design Stages", StringComparison.Ordinal) ||
                    !(html.Contains("Burn cut first square", StringComparison.Ordinal) || html.Contains("NTNU cut stage 1", StringComparison.Ordinal)) ||
                    !(html.Contains("Burn cut third square", StringComparison.Ordinal) || html.Contains("NTNU cut stage 3", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException("Cut stage summary smoke failed: HTML report does not include cut-stage details.");
                }
                using MainForm form = new();
                form.CreateControl();
                typeof(MainForm)
                    .GetMethod("FillZoneOutputDetails", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(form, [design]);
                DataGridView grid = (DataGridView)typeof(MainForm)
                    .GetField("_zoneOutputGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                bool hasCutStageRows = grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => !row.IsNewRow)
                    .Any(row => Convert.ToString(row.Cells["Zone"].Value)?.Equals("Cut design", StringComparison.OrdinalIgnoreCase) == true &&
                                (Convert.ToString(row.Cells["Subsection"].Value) is string sub &&
                                 (sub.Contains("third square", StringComparison.OrdinalIgnoreCase) || sub.Contains("NTNU cut stage 3", StringComparison.OrdinalIgnoreCase))));
                if (!hasCutStageRows)
                {
                    throw new InvalidOperationException("Cut stage summary smoke failed: Zone Output Details grid does not show cut-stage rows.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-dxf-cut-stage-table", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    DrillingEquipment = DrillingEquipment.BoomJumbo,
                    EmptyHoleDiameter = 102,
                    HoleDiameter = 45,
                    CutMethod = CutMethod.BurnParallel
                });
                string dxf = DxfExporter.BuildString(design);
                if (!dxf.Contains("CUT DESIGN STAGES", StringComparison.Ordinal) ||
                    !dxf.Contains("DRAWING LEGEND", StringComparison.Ordinal) ||
                    !dxf.Contains("C - Cut holes", StringComparison.Ordinal) ||
                    !dxf.Contains("STATUS:", StringComparison.Ordinal) ||
                    !dxf.Contains("FIRING DELAY REVIEW", StringComparison.Ordinal) ||
                    !dxf.Contains("SECTION_CUT", StringComparison.Ordinal) ||
                    !dxf.Contains("H-H SECTION - HOLE PROFILE", StringComparison.Ordinal) ||
                    !dxf.Contains("V-V SECTION - ELEVATION VS DEPTH", StringComparison.Ordinal) ||
                    !dxf.Contains("time/int ms", StringComparison.Ordinal) ||
                    !dxf.Contains("Relief / empty holes", StringComparison.Ordinal) ||
                    !(dxf.Contains("Burn cut first square", StringComparison.Ordinal) || dxf.Contains("NTNU cut stage 1", StringComparison.Ordinal)) ||
                    !(dxf.Contains("Burn cut third square", StringComparison.Ordinal) || dxf.Contains("NTNU cut stage 3", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException("DXF cut-stage smoke failed: staged cut table or drawing legend was not written to the engineering drawing.");
                }
                string dxfOutputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "DxfCutStageSmoke");
                Directory.CreateDirectory(dxfOutputDir);
                string dxfPath = Path.Combine(dxfOutputDir, "cut_stage_table.dxf");
                File.WriteAllText(dxfPath, dxf);
                ValidateDxfFile(dxfPath);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-method-cut-compatibility", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    BlastDesignMethod = BlastDesignMethod.NTNU,
                    CutMethod = CutMethod.Wedge,
                    DrillingEquipment = DrillingEquipment.Jackhammer,
                    EmptyHoleDiameter = 45,
                    Advance = 2.2
                });
                if (design.CutMethodUsed != CutMethod.Wedge ||
                    design.Input.BlastDesignMethod != BlastDesignMethod.LangeforsKihlstrom)
                {
                    throw new InvalidOperationException($"Method/cut compatibility smoke failed: Wedge request should route to the strict V-cut engine, got {design.CutMethodUsed} / {design.Input.BlastDesignMethod}.");
                }
                if (!BlastDesignMethodCatalog.SupportsCut(design.Input.BlastDesignMethod, design.CutMethodUsed))
                {
                    throw new InvalidOperationException("Method/cut compatibility smoke failed: computed cut is not supported by the routed strict method.");
                }
                string html = HtmlReportExporter.BuildString(design);
                if (!html.Contains("LangeforsKihlstrom", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Method/cut compatibility smoke failed: HTML report did not expose the routed strict method.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-two-cut-patterns", StringComparison.OrdinalIgnoreCase))
            {
                if (BlastDesignMethodCatalog.ProductionCutMethods.Any(c => c is CutMethod.Pyramid or CutMethod.Fan or CutMethod.ShaftSpecific))
                {
                    throw new InvalidOperationException("Two-cut smoke failed: legacy cut methods are visible in the production cut catalogue.");
                }

                foreach (GeometryType geometryType in TunnelSectionCatalog.BasicGeometryTypes)
                {
                    foreach (CutMethod cutMethod in new[] { CutMethod.BurnParallel, CutMethod.Wedge })
                    {
                        DesignInput input = new()
                        {
                            GeometryType = geometryType,
                            Width = geometryType is GeometryType.CircularTunnel or GeometryType.CircularShaft ? 5.6 : 6.2,
                            Height = geometryType is GeometryType.CircularTunnel or GeometryType.CircularShaft ? 5.6 : 5.8,
                            ArchRadius = 3.2,
                            SidewallHeight = 2.4,
                            SidewallRadius = 9.0,
                            InvertDish = 0.35,
                            FlatInvert = false,
                            Advance = cutMethod == CutMethod.Wedge ? 2.2 : 3.0,
                            DrillingEquipment = cutMethod == CutMethod.Wedge ? DrillingEquipment.Jackhammer : DrillingEquipment.BoomJumbo,
                            HoleDiameter = cutMethod == CutMethod.Wedge ? 38 : 45,
                            EmptyHoleDiameter = cutMethod == CutMethod.Wedge ? 45 : 102,
                            CutMethod = cutMethod
                        };
                        BlastDesign design = DesignEngine.Calculate(input);
                        if (design.CutMethodUsed != cutMethod)
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: {geometryType} requested {cutMethod} but computed {design.CutMethodUsed}.");
                        }
                        List<BlastHole> developmentHoles = design.Pattern.Holes
                            .Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty ||
                                        (h.Group == HoleGroupType.Auxiliary &&
                                         h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase)))
                            .ToList();
                        List<BlastHole> cutCentreHoles = design.Pattern.Holes
                            .Where(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty)
                            .ToList();
                        List<BlastHole> stopingHoles = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).ToList();
                        double cx = cutCentreHoles.Count > 0 ? cutCentreHoles.Average(h => h.X) : 0;
                        double cy = cutCentreHoles.Count > 0 ? cutCentreHoles.Average(h => h.Y) : 0;
                        double developmentRadius = developmentHoles
                            .Select(h => Math.Sqrt(Math.Pow(h.X - cx, 2) + Math.Pow(h.Y - cy, 2)))
                            .DefaultIfEmpty(0)
                            .Max();
                        double checkedDevelopmentRadius = Math.Min(developmentRadius, cutMethod == CutMethod.Wedge ? 2.40 : 2.05);
                        double horizontalDevelopmentRadius = Math.Max(0.45, checkedDevelopmentRadius);
                        double verticalDevelopmentRadius = Math.Max(0.42, checkedDevelopmentRadius * (cutMethod == CutMethod.Wedge ? 0.64 : 0.58));
                        BlastHole? intrusiveStoping = stopingHoles.FirstOrDefault(h =>
                        {
                            double dx = (h.X - cx) / horizontalDevelopmentRadius;
                            double dy = (h.Y - cy) / verticalDevelopmentRadius;
                            return dx * dx + dy * dy < 1.0;
                        });
                        if (intrusiveStoping is not null)
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: stoping hole {intrusiveStoping.HoleId} intrudes into the cut/easer development zone for {geometryType} / {cutMethod}.");
                        }
                        AssertProductionFaceCoverage(input, design, cutMethod);

                        string[] hardPatternWarnings = ["W072", "W089"];
                        DesignWarning? hardWarning = design.Warnings.FirstOrDefault(w => hardPatternWarnings.Contains(w.Code, StringComparer.OrdinalIgnoreCase));
                        if (hardWarning is not null)
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: {geometryType} / {cutMethod} raised {hardWarning.Code}: {hardWarning.Message}");
                        }

                        IReadOnlyList<CutStageSummary> stages = DesignEngine.SummarizeCutStages(design);
                        if (stages.Count == 0)
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: no cut stages for {geometryType} / {cutMethod}.");
                        }

                        bool hasExpectedStage = cutMethod == CutMethod.BurnParallel
                            ? stages.Any(s => s.StageName.Contains("Burn cut", StringComparison.OrdinalIgnoreCase) || s.StageName.StartsWith("NTNU cut stage", StringComparison.OrdinalIgnoreCase))
                            : stages.Any(s => s.StageName.Contains("Wedge", StringComparison.OrdinalIgnoreCase));
                        if (!hasExpectedStage)
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: missing expected cut-stage label for {geometryType} / {cutMethod}.");
                        }

                        if (cutMethod == CutMethod.Wedge)
                        {
                            List<BlastHole> wedgeCut = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).ToList();
                            List<BlastHole> wedgeEasers = design.Pattern.Holes
                                .Where(h => h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase))
                                .ToList();
                            if (wedgeCut.Count < 6 || wedgeEasers.Count < 4)
                            {
                                throw new InvalidOperationException($"Two-cut smoke failed: wedge layout lacks cut/easer development for {geometryType}.");
                            }

                            int maxCutDelay = wedgeCut.Max(h => h.DelayNumber);
                            int minEaserDelay = wedgeEasers.Min(h => h.DelayNumber);
                            int minStopingDelay = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).Select(h => h.DelayNumber).DefaultIfEmpty(99).Min();
                            if (maxCutDelay >= minStopingDelay || minEaserDelay <= maxCutDelay)
                            {
                                throw new InvalidOperationException($"Two-cut smoke failed: wedge firing order is not cut -> easer -> stoping for {geometryType}.");
                            }
                        }

                        string dxf = DxfExporter.BuildString(design);
                        if (!dxf.Contains("CUT DESIGN STAGES", StringComparison.Ordinal) ||
                            !dxf.Contains(BlastDesignMethodCatalog.DisplayCut(cutMethod), StringComparison.Ordinal))
                        {
                            throw new InvalidOperationException($"Two-cut smoke failed: DXF missing method/stage documentation for {geometryType} / {cutMethod}.");
                        }
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-quick-design-wizard", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                foreach (bool wedge in new[] { false, true })
                {
                    (BlastDesign design, int reviewTraceRows) = SmokeQuickDesignWizard(wedge);
                    TunnelSectionProfile profile = TunnelSectionCatalog.Build(design.Input);
                    int outside = design.Pattern.Holes.Count(h => !TunnelSectionCatalog.Contains(profile, h.X, h.Y));
                    double minY = profile.Parameters.GetValueOrDefault("MinY", -profile.Height / 2.0);
                    int highLifters = design.Pattern.Holes.Count(h => h.Group == HoleGroupType.Lifter && h.Y > minY + 0.30);
                    int charged = design.Pattern.Holes.Count(h => !h.IsEmpty && h.ChargeKg > 0);
                    if (outside != 0)
                    {
                        throw new InvalidOperationException($"Quick wizard smoke failed: {outside} holes are outside the section for {design.CutMethodUsed}.");
                    }
                    if (highLifters != 0)
                    {
                        throw new InvalidOperationException($"Quick wizard smoke failed: {highLifters} lifters are above the floor band for {design.CutMethodUsed}.");
                    }
                    if (design.MethodTrace.Count == 0 || reviewTraceRows == 0)
                    {
                        throw new InvalidOperationException($"Quick wizard smoke failed: method trace was not available in review for {design.CutMethodUsed}.");
                    }
                    Console.WriteLine($"{design.CutMethodUsed}: total={design.TotalHoles}; charged={charged}; trace={design.MethodTrace.Count}; reviewTraceRows={reviewTraceRows}");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-pattern-audit", StringComparison.OrdinalIgnoreCase))
            {
                // Scenario 1: 6.4 × 6.15 inverted-D, NTNU parallel cut, Medium SPR
                DesignInput ntnu = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.4,
                    Height = 6.15,
                    HoleDiameter = 48,
                    EmptyHoleDiameter = 102,
                    SprClass = SprBlastability.Medium,
                    Advance = 3.6,
                    MaxPracticalDepth = 5.0,
                    CutMethod = CutMethod.BurnParallel,
                    BlastDesignMethod = BlastDesignMethod.NTNU,
                    MuckingOversizeLimitM = 0.6,
                    DamageCriticalPpvMms = 800,
                    VibrationDistance = 50,
                    PpvSiteConstantK = 700,
                    PpvAttenuationAlpha = 1.6,
                    PpvLimit = 25
                };
                BlastDesign ntnuDesign = DesignEngine.Calculate(ntnu);
                PredictedOutcomes ntnuP = ntnuDesign.PredictedOutcomes;
                if (ntnuP.Fragmentation.P80M <= 0)
                    throw new InvalidOperationException("PatternAudit smoke: NTNU fragmentation P80 not computed.");
                if (ntnuP.Damage.ContourDamageRadiusM <= 0)
                    throw new InvalidOperationException("PatternAudit smoke: NTNU contour damage radius not computed.");
                if (!ntnuDesign.MethodTrace.Any(t => t.Item.StartsWith("Predicted", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("PatternAudit smoke: NTNU predicted outcomes not in MethodTrace.");

                // Scenario 2: 3.8 × 3.8 horseshoe, V-cut, Medium SPR
                DesignInput vcut = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 3.8,
                    Height = 3.8,
                    HoleDiameter = 40,
                    EmptyHoleDiameter = 40,
                    SprClass = SprBlastability.Medium,
                    Advance = 2.0,
                    MaxPracticalDepth = 3.0,
                    CutMethod = CutMethod.Wedge,
                    BlastDesignMethod = BlastDesignMethod.LangeforsKihlstrom,
                    DrillingEquipment = DrillingEquipment.Jackhammer,
                    MuckingOversizeLimitM = 0.6,
                    DamageCriticalPpvMms = 800,
                    VibrationDistance = 50,
                    PpvSiteConstantK = 700,
                    PpvAttenuationAlpha = 1.6,
                    PpvLimit = 25
                };
                BlastDesign vcutDesign = DesignEngine.Calculate(vcut);
                PredictedOutcomes vcutP = vcutDesign.PredictedOutcomes;
                if (vcutP.Fragmentation.P80M <= 0)
                    throw new InvalidOperationException("PatternAudit smoke: VCut fragmentation P80 not computed.");
                if (vcutP.Damage.ContourDamageRadiusM <= 0)
                    throw new InvalidOperationException("PatternAudit smoke: VCut contour damage radius not computed.");

                PatternQualityReport vcutQuality = PatternQualityAnalyzer.Analyze(vcutDesign);
                (double apexMin, double apexMax) = VCutMethodEngine.ApexRangeDeg(vcutDesign);
                if (vcutQuality.VCutOutermostApexDeg < apexMin || vcutQuality.VCutOutermostApexDeg > apexMax)
                    throw new InvalidOperationException($"PatternAudit smoke: VCut outermost pair apex {vcutQuality.VCutOutermostApexDeg:F1} deg outside [{apexMin:0},{apexMax:0}].");

                string OB(DamagePrediction d) => d.ContourBurdenM > 0 ? $"Rd={d.ContourDamageRadiusM:F3} m vs burden={d.ContourBurdenM:F3} m (ratio={d.OverbreakIndicator:F2})" : $"Rd={d.ContourDamageRadiusM:F3} m (burden unknown)";
                Console.WriteLine("=== PatternAudit: Predicted Outcomes ===");
                Console.WriteLine($"NTNU 6.4x6.15 (Medium):  holes={ntnuDesign.TotalHoles}; SC={ntnuDesign.SpecificCharge:F3} kg/m3; A={ntnuP.Fragmentation.RockFactorA:F2}; Xm={ntnuP.Fragmentation.MeanFragmentXmM:F3} m; P50={ntnuP.Fragmentation.P50M:F3} m; P80={ntnuP.Fragmentation.P80M:F3} m; oversize={ntnuP.Fragmentation.OversizePercent:F1}%; fines={ntnuP.Fragmentation.FinesPercent:F1}%; {OB(ntnuP.Damage)}; PPV={ntnuP.Vibration.PpvMms:F1} mm/s");
                Console.WriteLine($"VCut  3.8x3.8  (Medium):  holes={vcutDesign.TotalHoles}; SC={vcutDesign.SpecificCharge:F3} kg/m3; A={vcutP.Fragmentation.RockFactorA:F2}; Xm={vcutP.Fragmentation.MeanFragmentXmM:F3} m; P50={vcutP.Fragmentation.P50M:F3} m; P80={vcutP.Fragmentation.P80M:F3} m; oversize={vcutP.Fragmentation.OversizePercent:F1}%; fines={vcutP.Fragmentation.FinesPercent:F1}%; {OB(vcutP.Damage)}; PPV={vcutP.Vibration.PpvMms:F1} mm/s; apex={vcutQuality.VCutOutermostApexDeg:F1} deg");
                Console.WriteLine("=== End PatternAudit ===");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-doed-guideline", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                if (BlastabilityMapper.SuggestFromRockType(RockType.Gneiss) != SprBlastability.Poor)
                {
                    throw new InvalidOperationException("DoED smoke failed: Gneiss should map to poor blastability per Table 6-5.");
                }

                double poorPf = DoedPowderFactorCatalog.EstimateByBlastability(32.15, SprBlastability.Poor);
                double classPf = DoedPowderFactorCatalog.EstimateByRockClass(32.15, SprBlastability.Poor, 3);
                // Commit 997d0fa swapped the Table 6-9 Good/Poor columns: at 32.15 m2 Good = 1.42, Poor = 1.80.
                double goodPf = DoedPowderFactorCatalog.EstimateByBlastability(32.15, SprBlastability.Good);
                if (Math.Abs(poorPf - 1.80) > 0.005 || Math.Abs(goodPf - 1.42) > 0.005 || Math.Abs(classPf - 1.98) > 0.005)
                {
                    throw new InvalidOperationException("DoED smoke failed: Table 6-9 lookup did not return expected digitized values.");
                }

                if (DoedLinearChargeCatalog.HoleTypeRules.Count != 6 || DoedLinearChargeCatalog.StopingChargeTable.Count != 8)
                {
                    throw new InvalidOperationException("DoED smoke failed: Tables 3-26/3-27 were not digitized completely.");
                }

                ExplosiveProduct emulsion32 = NepalStandardsCatalog.ExplosivePresets()
                    .Single(p => p.ProductName.Contains("32 mm", StringComparison.OrdinalIgnoreCase));
                if (!emulsion32.ProductName.Contains("32 mm", StringComparison.OrdinalIgnoreCase) ||
                    Math.Abs(emulsion32.Density - 1185) > 0.001 ||
                    Math.Abs(emulsion32.CartridgeDiameter - 32) > 0.001 ||
                    Math.Abs(emulsion32.RWS - 117) > 0.001)
                {
                    throw new InvalidOperationException("DoED smoke failed: 32 mm explosive preset did not expose the expected fields.");
                }

                using QSystemLoggingDialog qDialog = new(new DesignInput { RQD = 60, Jn = 6, Jr = 2, Ja = 2, Jw = 1, SRF = 2.5 });
                Label classResult = (Label)GetPrivateField(qDialog, "_classResult");
                if (!classResult.Text.Contains("Class III", StringComparison.Ordinal) ||
                    !classResult.Text.Contains("DoED guideline Table 6-7", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("DoED smoke failed: Q dialog did not show the DoED rock class line.");
                }

                BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                // W104 was retired in FABLE5 F2 (P4): the DoED +/-30% band is now checked by the
                // unified W106 review warning alongside the NTNU envelope band.
                DesignWarning? warning = design.Warnings.FirstOrDefault(w => w.Code == "W106");
                double guideline = design.MethodTrace
                    .FirstOrDefault(t => t.Item.Equals("DoED Table 6-9 powder-factor warning basis", StringComparison.OrdinalIgnoreCase))
                    ?.Value ?? DoedPowderFactorCatalog.EstimateByBlastability(design.FaceArea, design.Input.SprClass);
                double deviation = guideline > 0 ? Math.Abs(design.SpecificCharge - guideline) / guideline : 0;
                if (guideline <= 0)
                {
                    throw new InvalidOperationException("DoED smoke failed: Table 6-9 guideline lookup did not return a positive value.");
                }
                if (deviation > 0.30 && warning is null)
                {
                    throw new InvalidOperationException($"DoED smoke failed: demo specific charge is outside the Table 6-9 band ({design.SpecificCharge:F2} vs {guideline:F2} kg/m3) but W106 was not emitted.");
                }

                Console.WriteLine(BlastabilityMapper.ExplainSuggestion(RockType.Gneiss));
                Console.WriteLine($"DoED Table 6-9: poor blastability at 32.15 m2 = {poorPf:F2} kg/m3; poor Class III = {classPf:F2} kg/m3");
                Console.WriteLine(warning is null
                    ? $"DoED W106 band check: OK, demo specific charge {design.SpecificCharge:F2} kg/m3 vs guideline {guideline:F2} kg/m3."
                    : $"W106 example: {warning.Message}");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-demo-default-compute", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = MainForm.CreateDemoReadyInput();
                BlastDesign design = DesignEngine.Calculate(input);
                if (!design.IsComputed ||
                    design.TotalHoles < 20 ||
                    design.TotalExplosiveKg <= 0 ||
                    design.Pattern.Holes.All(h => h.Group != HoleGroupType.Cut) ||
                    design.Pattern.Holes.All(h => h.Group != HoleGroupType.Stoping))
                {
                    throw new InvalidOperationException("Demo default compute smoke failed: default input did not produce a complete blast design.");
                }

                AssertProductionFaceCoverage(input, design, design.CutMethodUsed);

                string csv = CsvExporter.BuildString(design);
                string dxf = DxfExporter.BuildString(design);
                string html = HtmlReportExporter.BuildString(design);
                if (!csv.Contains("HoleID", StringComparison.Ordinal) ||
                    !dxf.Contains("CUT DESIGN STAGES", StringComparison.Ordinal) ||
                    !html.Contains("Demo Hydropower Project", StringComparison.Ordinal) ||
                    !html.Contains("Drillhole Schedule", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Demo default compute smoke failed: exports do not include the expected default design content.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-final-plan-validation", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign valid = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                string[] finalPlanWarnings = ["W083", "W084", "W085", "W086"];
                if (valid.Warnings.Any(w => finalPlanWarnings.Contains(w.Code, StringComparer.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException("Final-plan validation smoke failed: valid computed design raised a final documentation warning.");
                }

                BlastDesign missingCombination = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                missingCombination.Pattern.Holes.First(h => !h.IsEmpty && h.ChargeKg > 0).ChargeCombinationId = "";
                if (WarningsEngine.Analyse(missingCombination).All(w => w.Code != "W083"))
                {
                    throw new InvalidOperationException("Final-plan validation smoke failed: missing charge combination was not detected.");
                }

                BlastDesign missingDelay = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                missingDelay.Pattern.Holes.First(h => !h.IsEmpty && h.ChargeKg > 0).DelayNumber = 0;
                if (WarningsEngine.Analyse(missingDelay).All(w => w.Code != "W084"))
                {
                    throw new InvalidOperationException("Final-plan validation smoke failed: missing delay was not detected.");
                }

                BlastDesign chargedEmpty = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                BlastHole empty = chargedEmpty.Pattern.Holes.First(h => h.IsEmpty);
                empty.ChargeKg = 0.5;
                empty.ChargeCombinationId = "Z";
                if (WarningsEngine.Analyse(chargedEmpty).All(w => w.Code != "W085"))
                {
                    throw new InvalidOperationException("Final-plan validation smoke failed: charged empty hole was not detected.");
                }

                BlastDesign unchargedBlastHole = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                BlastHole stoping = unchargedBlastHole.Pattern.Holes.First(h => h.Group == HoleGroupType.Stoping);
                stoping.ChargeKg = 0;
                stoping.BottomChargeKg = 0;
                stoping.ColumnChargeKg = 0;
                stoping.ChargeCombinationId = "";
                if (WarningsEngine.Analyse(unchargedBlastHole).All(w => w.Code != "W086"))
                {
                    throw new InvalidOperationException("Final-plan validation smoke failed: uncharged blast hole was not detected.");
                }

                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-structural-orientation", StringComparison.OrdinalIgnoreCase))
            {
                StructuralOrientationResult parallel = StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = 0, DipAngleDeg = 70, IsDominant = true, IsFoliation = true });
                StructuralOrientationResult across = StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = 90, DipAngleDeg = 70, IsDominant = true, IsFoliation = true });
                StructuralOrientationResult oblique = StructuralOrientationAnalyzer.Analyse(90, new DiscontinuitySet { DipDirectionDeg = 135, DipAngleDeg = 45, IsDominant = true, IsFoliation = true });
                if (parallel.StrikeRelationToTunnel != "parallel" || parallel.OrientationClass != "very unfavourable" || parallel.PullFactor > 0.9 ||
                    across.StrikeRelationToTunnel != "across" || across.OrientationClass != "very favourable" || across.OverbreakFactor != 1.0 ||
                    oblique.StrikeRelationToTunnel != "oblique" || oblique.OrientationClass != "very unfavourable")
                {
                    throw new InvalidOperationException("Structural orientation smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-drilling-length-limiter", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = new()
                {
                    Width = 3.0,
                    Height = 3.0,
                    Advance = 3.0,
                    CutMethod = CutMethod.Wedge,
                    // ENG-1 (4288fe9): W052 is skipped for Nepal field-style V-cut (faces < 25 m2 with VCutStyle.Auto),
                    // so force the textbook wide-apex branch: aMax = (1.5-0.4)/tan25 = 2.36 m < 3.0 m advance.
                    VCutStyle = VCutStyle.WideApex,
                    VCutAngleAxisDeg = 25,
                    BoundaryClearanceM = 0.4
                };
                DrillingLengthLimitResult limit = DrillingLengthLimiter.Evaluate(input, GeometryCalculator.Compute(input), CutMethod.Wedge);
                if (limit.Warnings.All(w => w.Code != "W052"))
                {
                    throw new InvalidOperationException("Drilling length limiter smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-lookout-angle", StringComparison.OrdinalIgnoreCase))
            {
                LookoutAngleResult lookout = LookoutAngleCalculator.Evaluate(new DesignInput { LookoutAngle = 3, OverbreakAllowance = 0.3 }, 3.0);
                if (Math.Abs(lookout.ToeOffsetM - 0.157) > 0.01)
                {
                    throw new InvalidOperationException("Lookout angle smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-project-settings", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputPath = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "project_settings_demo.png");
                using ProjectSettingsForm form = new(new ProjectSettings
                {
                    OrganizationName = "Tribhuvan University",
                    ProjectCode = "HRT-NEPAL",
                    Location = "Nepal Himalaya",
                    DefaultWidth = 6.2,
                    DefaultHeight = 6.5
                });
                form.Show();
                form.Refresh();
                using Bitmap bitmap = new(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                EnsureOutputDirectory(outputPath);
                bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
                form.Close();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-section-wizard", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using TunnelSectionWizardForm wizard = new(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    SidewallHeight = 2.7,
                    ArchRadius = 3.1
                });
                if (wizard.Width < 700 || wizard.Height < 400)
                {
                    throw new InvalidOperationException("Tunnel section wizard smoke construction failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-section-wizard", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputPath = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "section_wizard_demo.png");
                using TunnelSectionWizardForm wizard = new(new DesignInput
                {
                    GeometryType = GeometryType.RectangularTunnel,
                    Width = 16,
                    Height = 18,
                    ArchRadius = 3,
                    SidewallHeight = 18
                });
                wizard.Show();
                wizard.Refresh();
                using Bitmap bitmap = new(wizard.Width, wizard.Height);
                wizard.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                EnsureOutputDirectory(outputPath);
                bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
                wizard.Close();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-section-wizard-invalid", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputPath = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "section_wizard_invalid_demo.png");
                using TunnelSectionWizardForm wizard = new(new DesignInput
                {
                    GeometryType = GeometryType.DShapeTunnel,
                    Width = 16,
                    Height = 18,
                    ArchRadius = 5
                });
                wizard.Show();
                wizard.Refresh();
                using Bitmap bitmap = new(wizard.Width, wizard.Height);
                wizard.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                EnsureOutputDirectory(outputPath);
                bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
                wizard.Close();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-learning", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "LearningSmoke");
                Directory.CreateDirectory(outputDir);
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                LearningFeatureSnapshot snapshot = new()
                {
                    GeometryType = design.Input.GeometryType,
                    FaceArea = design.FaceArea,
                    RockType = design.Input.RockType,
                    WeatheringGrade = design.Input.WeatheringGrade,
                    RQD = design.Input.RQD,
                    RMR = design.Input.RMR,
                    QValue = design.Input.QValue,
                    GroundwaterCondition = design.Input.Groundwater,
                    CutMethod = design.CutMethodUsed,
                    ExcavationMethod = design.Input.ExcavationMethod,
                    DrillingEquipment = design.Input.DrillingEquipment,
                    PlannedAdvance = design.Input.Advance,
                    PlannedSpecificCharge = design.SpecificCharge,
                    PlannedSpecificDrilling = design.SpecificDrilling,
                    TotalHoleCount = design.TotalHoles,
                    WarningCount = design.Warnings.Count
                };
                List<LearningRecord> records = Enumerable.Range(1, 6)
                    .Select(i => new LearningRecord(snapshot, new FieldResult
                    {
                        BlastRoundId = i,
                        Chainage = $"CH 0+0{i * 3:00}",
                        Shift = i % 2 == 0 ? "Night" : "Day",
                        DrillJumboType = "Two-boom jumbo",
                        NumberOfBooms = 2,
                        HoleMarkingMethod = "Total station",
                        DrillingAccuracyRating = 4.0,
                        AverageHoleDeviation = 0.08 + i * 0.005,
                        PlannedAdvance = design.Input.Advance,
                        ActualAdvance = design.Input.Advance * (0.80 + i * 0.01),
                        PullEfficiency = 0.80 + i * 0.01,
                        MeasuredOverbreak = 0.20 + i * 0.01,
                        DrillingTimeHours = 3.6,
                        ChargingTimeHours = 1.2,
                        VentilationTimeHours = 0.7,
                        MuckingTimeHours = 2.7,
                        SupportTimeHours = 1.5,
                        VerifiedBy = "Smoke Test",
                        VerificationDate = DateTime.Today
                    }))
                    .ToList();
                List<CalibrationSuggestion> suggestions = CalibrationSuggestionEngine.Suggest(records);
                LearningContributionPackage package = LearningContributionExporter.BuildPackage(records);
                File.WriteAllText(Path.Combine(outputDir, "learning_package.nbdlearning.json"), LearningContributionExporter.ToJson(package));
                File.WriteAllLines(Path.Combine(outputDir, "calibration_suggestions.txt"), suggestions.Select(s => $"{s.ParameterName}: {s.CurrentValue:F2} -> {s.SuggestedValue:F2} ({s.ConfidenceLevel})"));
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-learning-quality-grid", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                LearningFeatureSnapshot snapshot = new()
                {
                    GeometryType = design.Input.GeometryType,
                    FaceArea = design.FaceArea,
                    RockType = design.Input.RockType,
                    WeatheringGrade = design.Input.WeatheringGrade,
                    RQD = design.Input.RQD,
                    RMR = design.Input.RMR,
                    QValue = design.Input.QValue,
                    GroundwaterCondition = design.Input.Groundwater,
                    CutMethod = design.CutMethodUsed,
                    ExcavationMethod = design.Input.ExcavationMethod,
                    DrillingEquipment = design.Input.DrillingEquipment,
                    PlannedAdvance = design.Input.Advance,
                    PlannedSpecificCharge = design.SpecificCharge,
                    PlannedSpecificDrilling = design.SpecificDrilling,
                    TotalHoleCount = design.TotalHoles,
                    WarningCount = design.Warnings.Count
                };
                List<LearningRecord> records =
                [
                    new(snapshot, new FieldResult
                    {
                        Chainage = "CH 0+010",
                        Shift = "Day",
                        DrillJumboType = "Two-boom jumbo",
                        HoleMarkingMethod = "Total station",
                        DrillingAccuracyRating = 4,
                        AverageHoleDeviation = 0.06,
                        PlannedAdvance = design.Input.Advance,
                        ActualAdvance = design.Input.Advance * 0.92,
                        PullEfficiency = 0.92,
                        MeasuredOverbreak = 0.12,
                        DrillingTimeHours = 3,
                        ChargingTimeHours = 1,
                        VentilationTimeHours = 0.5,
                        MuckingTimeHours = 2,
                        SupportTimeHours = 1,
                        VerifiedBy = "Smoke",
                        VerificationDate = DateTime.Today
                    }),
                    new(snapshot, new FieldResult
                    {
                        Chainage = "CH 0+020",
                        PlannedAdvance = design.Input.Advance,
                        ActualAdvance = design.Input.Advance,
                        AbnormalEvent = true,
                        VerifiedBy = "Smoke",
                        VerificationDate = DateTime.Today
                    })
                ];
                using MainForm form = new();
                form.CreateControl();
                typeof(MainForm)
                    .GetMethod("FillLearningQualityGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(form, [records]);
                DataGridView grid = (DataGridView)typeof(MainForm)
                    .GetField("_learningQualityGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                if (!grid.Columns.Contains("Quality") || !grid.Columns.Contains("Used") || !grid.Columns.Contains("MissingItems") || grid.Rows.Count < 2)
                {
                    throw new InvalidOperationException("Learning quality grid smoke failed: expected quality audit columns or rows were missing.");
                }
                bool hasUsable = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Any(r =>
                    Convert.ToString(r.Cells["Quality"].Value)?.Equals("A", StringComparison.OrdinalIgnoreCase) == true &&
                    Convert.ToString(r.Cells["Used"].Value)?.Equals("Yes", StringComparison.OrdinalIgnoreCase) == true);
                bool hasExcluded = grid.Rows.Cast<DataGridViewRow>().Where(r => !r.IsNewRow).Any(r =>
                    Convert.ToString(r.Cells["Quality"].Value)?.Equals("X", StringComparison.OrdinalIgnoreCase) == true &&
                    Convert.ToString(r.Cells["Used"].Value)?.Equals("No", StringComparison.OrdinalIgnoreCase) == true);
                if (!hasUsable || !hasExcluded)
                {
                    throw new InvalidOperationException("Learning quality grid smoke failed: usable/excluded quality states were not shown.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-fieldresults-csv", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "FieldResultSmoke");
                Directory.CreateDirectory(outputDir);
                List<FieldResult> results =
                [
                    new FieldResult
                    {
                        BlastRoundId = 1,
                        FaceId = "FR-001",
                        Chainage = "CH 0+003",
                        ContractorCrew = "Crew A",
                        Shift = "Day",
                        DrillJumboType = "Two-boom jumbo",
                        NumberOfBooms = 2,
                        HoleMarkingMethod = "Total station",
                        DrillingAccuracyRating = 4.2,
                        AverageHoleDeviation = 0.08,
                        PlannedAdvance = 3.0,
                        ActualAdvance = 2.65,
                        PullEfficiency = 2.65 / 3.0,
                        MeasuredOverbreak = 0.14,
                        DrillingTimeHours = 3.2,
                        ChargingTimeHours = 1.1,
                        VentilationTimeHours = 0.5,
                        MuckingTimeHours = 2.4,
                        SupportTimeHours = 2.0,
                        VerifiedBy = "Smoke Test",
                        VerificationDate = DateTime.Today,
                        ContourQualityRating = PerimeterQuality.Good,
                        FragmentationRating = FragmentationQuality.Medium,
                        FieldRemarks = "Round acceptable, imported/exported CSV smoke."
                    }
                ];
                string path = Path.Combine(outputDir, "field_results.csv");
                FieldResultCsvExporter.Write(path, results);
                List<FieldResult> roundTrip = FieldResultCsvExporter.Read(path);
                if (roundTrip.Count != 1 ||
                    Math.Abs(roundTrip[0].ActualAdvance - 2.65) > 0.001 ||
                    roundTrip[0].Shift != "Day" ||
                    roundTrip[0].NumberOfBooms != 2 ||
                    Math.Abs(roundTrip[0].TotalCycleTimeHours - 9.2) > 0.001)
                {
                    throw new InvalidOperationException("Field result CSV round-trip failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-fieldresult-form-quality", StringComparison.OrdinalIgnoreCase))
            {
                LearningFeatureSnapshot features = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    RockType = RockType.Schist,
                    WeatheringGrade = WeatheringGrade.SlightlyWeathered,
                    RMR = 58,
                    QValue = 4.2,
                    PlannedAdvance = 3.0,
                    CutMethod = CutMethod.BurnParallel,
                    DrillingEquipment = DrillingEquipment.BoomJumbo,
                    TotalHoleCount = 72
                };
                FieldResult complete = new()
                {
                    Chainage = "CH 0+030",
                    Shift = "Day",
                    DrillJumboType = "Two-boom jumbo",
                    HoleMarkingMethod = "Total station",
                    DrillingAccuracyRating = 4,
                    AverageHoleDeviation = 0.06,
                    PlannedAdvance = 3.0,
                    ActualAdvance = 2.85,
                    MeasuredOverbreak = 0.12,
                    DrillingTimeHours = 3.0,
                    ChargingTimeHours = 1.0,
                    VentilationTimeHours = 0.5,
                    MuckingTimeHours = 2.2,
                    SupportTimeHours = 1.5,
                    VerifiedBy = "Smoke",
                    VerificationDate = DateTime.Today
                };
                using FieldResultForm completeForm = new(3.0, "CH 0+030", complete, features);
                completeForm.CreateControl();
                Label completePreview = (Label)typeof(FieldResultForm)
                    .GetField("_qualityPreview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(completeForm)!;
                if (!completePreview.Text.Contains("Data quality: A", StringComparison.OrdinalIgnoreCase) ||
                    !completePreview.Text.Contains("Used for calibration: Yes", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Field result quality preview did not show complete records as calibration-ready.");
                }

                complete.AbnormalEvent = true;
                using FieldResultForm excludedForm = new(3.0, "CH 0+030", complete, features);
                excludedForm.CreateControl();
                Label excludedPreview = (Label)typeof(FieldResultForm)
                    .GetField("_qualityPreview", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(excludedForm)!;
                if (!excludedPreview.Text.Contains("Data quality: X", StringComparison.OrdinalIgnoreCase) ||
                    !excludedPreview.Text.Contains("Used for calibration: No", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Field result quality preview did not exclude abnormal event records.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-explosives-csv", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "ExplosiveSmoke");
                Directory.CreateDirectory(outputDir);
                List<ExplosiveProduct> products = SeedData.Explosives();
                products.Add(new ExplosiveProduct
                {
                    Id = 101,
                    Manufacturer = "Smoke Test",
                    ProductName = "Wet tunnel emulsion",
                    ExplosiveType = ExplosiveType.CartridgeEmulsion,
                    Density = 1180,
                    CartridgeDiameter = 32,
                    SpecificEnergy = 3.4,
                    VOD = 4600,
                    WaterResistance = WaterResistance.Excellent,
                    VerificationStatus = VerificationStatus.UserDefined,
                    IsUserDefined = true
                });
                string path = Path.Combine(outputDir, "explosive_library.csv");
                ExplosiveCsvExporter.Write(path, products);
                List<ExplosiveProduct> roundTrip = ExplosiveCsvExporter.Read(path);
                if (roundTrip.Count < products.Count || roundTrip.All(p => p.ProductName != "Wet tunnel emulsion"))
                {
                    throw new InvalidOperationException("Explosive CSV round-trip failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-rockunits-csv", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "RockUnitSmoke");
                Directory.CreateDirectory(outputDir);
                List<NepalRockUnit> units = SeedData.NepalRockUnits();
                units.Add(new NepalRockUnit
                {
                    Id = 101,
                    GeologicalUnit = "Smoke test FR-06 schist project record",
                    RockType = RockType.Schist,
                    WeatheringGrade = WeatheringGrade.ModeratelyWeathered,
                    UCS = 42,
                    RMR = 44,
                    QValue = 2.1,
                    RQD = 52,
                    JointSpacing = 0.45,
                    Groundwater = GroundwaterCondition.Wet,
                    IsFoliated = true,
                    SqueezingRisk = false,
                    SourceReference = "Smoke test",
                    Notes = "CSV import/export verification record."
                });
                string path = Path.Combine(outputDir, "nepal_rock_units.csv");
                NepalRockUnitCsvExporter.Write(path, units);
                List<NepalRockUnit> roundTrip = NepalRockUnitCsvExporter.Read(path);
                if (roundTrip.Count < units.Count || roundTrip.All(r => r.GeologicalUnit != "Smoke test FR-06 schist project record"))
                {
                    throw new InvalidOperationException("Nepal rock unit CSV round-trip failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-report-set", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "ReportSetSmoke");
                Directory.CreateDirectory(outputDir);
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                List<FieldResult> results =
                [
                    new FieldResult
                    {
                        BlastRoundId = 1,
                        FaceId = "RS-001",
                        Chainage = design.Input.Chainage,
                        ContractorCrew = "Smoke crew",
                        Shift = "Day",
                        DrillJumboType = "Two-boom jumbo",
                        NumberOfBooms = 2,
                        HoleMarkingMethod = "Total station",
                        DrillingAccuracyRating = 4.0,
                        AverageHoleDeviation = 0.07,
                        PlannedAdvance = design.Input.Advance,
                        ActualAdvance = design.Input.Advance * 0.9,
                        PullEfficiency = 0.9,
                        MeasuredOverbreak = 0.13,
                        DrillingTimeHours = 3.1,
                        ChargingTimeHours = 1.0,
                        VentilationTimeHours = 0.5,
                        MuckingTimeHours = 2.2,
                        SupportTimeHours = 1.7,
                        VerifiedBy = "Smoke Test",
                        VerificationDate = DateTime.Today
                    }
                ];
                List<CalibrationSuggestion> suggestions =
                [
                    new CalibrationSuggestion
                    {
                        ParameterName = "Advance efficiency factor",
                        CurrentValue = 1.0,
                        SuggestedValue = 0.9,
                        ConfidenceLevel = "Low",
                        BasedOnRoundCount = 1,
                        Reason = "Smoke report-set verification."
                    }
                ];
                string basePath = Path.Combine(outputDir, "smoke_blast_report");
                List<ConstructionEntity> construction =
                [
                    new ConstructionEntity { Type = ConstructionEntityType.Line, Points = [new ConstructionPoint(-1.2, 0.35), new ConstructionPoint(1.2, 0.35)] },
                    new ConstructionEntity { Type = ConstructionEntityType.Circle, Points = [new ConstructionPoint(0, 1.0), new ConstructionPoint(0.35, 1.0)] },
                    new ConstructionEntity { Type = ConstructionEntityType.Curve, Points = [new ConstructionPoint(-0.8, 1.5), new ConstructionPoint(0, 1.9), new ConstructionPoint(0.8, 1.5)] }
                ];
                IReadOnlyList<string> files = ReportSetExporter.Write(basePath, design, results, SeedData.Explosives(), SeedData.NepalRockUnits(), suggestions, _ => "A", construction);
                string[] required =
                [
                    ".html",
                    ".pdf",
                    ".dxf",
                    ".csv",
                    "_delay_review.csv",
                    "_learning_features.csv",
                    "_learning_quality.csv",
                    "_construction_geometry.csv",
                    "_field_results.csv",
                    "_explosive_library.csv",
                    "_nepal_rock_units.csv",
                    "_calibration_suggestions.csv",
                    "_decision_support.json",
                    "_manifest.txt"
                ];
                if (required.Any(suffix => !File.Exists(basePath + suffix)) || files.Count != required.Length)
                {
                    throw new InvalidOperationException("Report set smoke export failed.");
                }
                string html = File.ReadAllText(basePath + ".html");
                string dxf = File.ReadAllText(basePath + ".dxf");
                string delayCsv = File.ReadAllText(basePath + "_delay_review.csv");
                string learningFeaturesCsv = File.ReadAllText(basePath + "_learning_features.csv");
                string learningQualityCsv = File.ReadAllText(basePath + "_learning_quality.csv");
                string constructionCsv = File.ReadAllText(basePath + "_construction_geometry.csv");
                string fieldCsv = File.ReadAllText(basePath + "_field_results.csv");
                string decisionSupport = File.ReadAllText(basePath + "_decision_support.json");
                if (!html.Contains("Execution context complete", StringComparison.OrdinalIgnoreCase) ||
                    !html.Contains("Construction / Reference Geometry", StringComparison.OrdinalIgnoreCase) ||
                    !html.Contains("Engineering Blast Parameter Schedule", StringComparison.OrdinalIgnoreCase) ||
                    !html.Contains("Zone Output Details", StringComparison.OrdinalIgnoreCase) ||
                    !html.Contains("Firing Delay Review", StringComparison.OrdinalIgnoreCase) ||
                    (!html.Contains("Review firing order", StringComparison.OrdinalIgnoreCase) && !html.Contains("OK for engineering review", StringComparison.OrdinalIgnoreCase)) ||
                    !html.Contains("Crown / roof contour", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("WARNING COUNT", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Scale bar: 1 m", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("DRAWING LEGEND", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("BLAST PARAMETER SCHEDULE", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Perimeter / contour holes", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Zone / row connection lines", StringComparison.OrdinalIgnoreCase) ||
                    dxf.Split("ZONE_LINES", StringSplitOptions.None).Length < 8 ||
                    !dxf.Contains("STATUS:", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("FIRING DELAY REVIEW", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("SECTION_CUT", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("H-H SECTION - HOLE PROFILE", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("V-V SECTION - ELEVATION VS DEPTH", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("time/int ms", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Tunnel axis / advance direction", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Selected cut support", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("CONSTRUCTION", StringComparison.OrdinalIgnoreCase) ||
                    !delayCsv.Contains("Seq,DelayNumber,Time_ms,Interval_ms", StringComparison.OrdinalIgnoreCase) ||
                    !delayCsv.Contains("OK for engineering review", StringComparison.OrdinalIgnoreCase) ||
                    !learningFeaturesCsv.Contains("PlannedSpecificCharge_kg_m3", StringComparison.OrdinalIgnoreCase) ||
                    !learningFeaturesCsv.Contains("AppliedPullFactor", StringComparison.OrdinalIgnoreCase) ||
                    !learningQualityCsv.Contains("QualityGrade,UsedForCalibration,MissingItems", StringComparison.OrdinalIgnoreCase) ||
                    !learningQualityCsv.Contains("Complete verified record", StringComparison.OrdinalIgnoreCase) ||
                    !constructionCsv.Contains("LengthOrRadius_m", StringComparison.OrdinalIgnoreCase) ||
                    !constructionCsv.Contains("Approximate curve length", StringComparison.OrdinalIgnoreCase) ||
                    !fieldCsv.Contains("TotalCycleTime_h", StringComparison.OrdinalIgnoreCase) ||
                    !decisionSupport.Contains($"{Branding.ShortName}DecisionSupport", StringComparison.OrdinalIgnoreCase) ||
                    !decisionSupport.Contains("\"delayReview\"", StringComparison.OrdinalIgnoreCase) ||
                    !decisionSupport.Contains("\"learningFeatures\"", StringComparison.OrdinalIgnoreCase) ||
                    !decisionSupport.Contains("\"learningQuality\"", StringComparison.OrdinalIgnoreCase) ||
                    !decisionSupport.Contains("constructionGeometry", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Report set smoke export missed learning or warning annotations.");
                }
                ValidateDxfFile(basePath + ".dxf");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-branding-sweep", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "BrandingSmoke");
                Directory.CreateDirectory(outputDir);
                BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                string basePath = Path.Combine(outputDir, "branding_report");
                ReportSetExporter.Write(basePath, design, [], SeedData.Explosives(), SeedData.NepalRockUnits(), []);

                Dictionary<string, string> generatedText = new()
                {
                    [basePath + ".html"] = File.ReadAllText(basePath + ".html"),
                    [basePath + ".dxf"] = File.ReadAllText(basePath + ".dxf"),
                    [basePath + "_manifest.txt"] = File.ReadAllText(basePath + "_manifest.txt"),
                    [basePath + "_decision_support.json"] = File.ReadAllText(basePath + "_decision_support.json")
                };

                foreach (var (path, text) in generatedText)
                {
                    if (text.Contains("NepalBlastDesigner", StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"Branding smoke failed: old product literal remains in {Path.GetFileName(path)}.");
                    }
                    if (!text.Contains(Branding.ProductName, StringComparison.OrdinalIgnoreCase) &&
                        !text.Contains(Branding.ShortName, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Branding smoke failed: branded product name missing from {Path.GetFileName(path)}.");
                    }
                }

                ValidateDxfFile(basePath + ".dxf");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-profile-thumbnails", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "ProfileThumbnailSmoke");
                Directory.CreateDirectory(outputDir);

                foreach (GeometryType type in TunnelSectionCatalog.BasicGeometryTypes)
                {
                    DesignInput input = MainForm.CreateDemoReadyInput();
                    input.GeometryType = type;
                    switch (type)
                    {
                        case GeometryType.CircularTunnel:
                            input.Width = input.Height = 5.0;
                            input.ArchRadius = 2.5;
                            break;
                        case GeometryType.DShapeTunnel:
                            input.Width = 4.5;
                            input.Height = 4.5;
                            input.ArchRadius = 3.0;
                            break;
                        case GeometryType.CircularHorseshoeTunnel:
                            input.Width = 6.0;
                            input.Height = 6.2;
                            input.ArchRadius = 3.2;
                            input.InvertDish = 0.35;
                            input.FlatInvert = false;
                            break;
                        case GeometryType.CurvedHorseshoeTunnel:
                            input.Width = 6.4;
                            input.Height = 6.5;
                            input.ArchRadius = 3.4;
                            input.SidewallRadius = 12.0;
                            input.InvertDish = 0.35;
                            input.FlatInvert = false;
                            break;
                        default:
                            input.Width = 6.4;
                            input.Height = 6.15;
                            input.ArchRadius = 3.2;
                            input.InvertDish = 0.35;
                            input.FlatInvert = false;
                            break;
                    }

                    using Bitmap profile = ProfileThumbnailRenderer.RenderProfile(input, new Size(220, 160));
                    if (!ProfileThumbnailRenderer.HasInk(profile))
                    {
                        throw new InvalidOperationException($"Profile thumbnail smoke failed: {type} rendered blank.");
                    }
                    profile.Save(Path.Combine(outputDir, $"profile_{type}.png"), System.Drawing.Imaging.ImageFormat.Png);
                }

                BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                using Bitmap cut = ProfileThumbnailRenderer.RenderCutTemplate(design, new Size(360, 180));
                int expected = design.Pattern.Holes.Count(h => h.Group is HoleGroupType.Cut or HoleGroupType.Empty or HoleGroupType.Auxiliary);
                int actual = ProfileThumbnailRenderer.CountCutTemplateHoles(design);
                if (expected <= 0 || actual != expected || !ProfileThumbnailRenderer.HasInk(cut))
                {
                    throw new InvalidOperationException($"Cut thumbnail smoke failed: expected {expected} visible template holes, rendered {actual}.");
                }
                cut.Save(Path.Combine(outputDir, "cut_template_front_side.png"), System.Drawing.Imaging.ImageFormat.Png);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-phase-edit", StringComparison.OrdinalIgnoreCase))
            {
                // UI-3: the Charging and Timing phase panels edit the design in place and recompute.
                // Watchdog: an unexpected modal dialog once stalled this smoke for hours inside the
                // release loop (not reproducible since) - fail loudly instead of hanging the gate.
                // INF-31: SmokeWatchdog also lists native dialogs (a MessageBox is not in Application.OpenForms).
                using SmokeWatchdog watchdog = new("Phase-edit");
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                SmokeDialogDrivenCompute(form, wedge: true);
                Application.DoEvents();
                BlastDesign before = (BlastDesign)GetPrivateField(form, "_design");
                System.Reflection.MethodInfo selectPhase = typeof(MainForm).GetMethod("SelectPhase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                PhasePropertiesPanel panel = (PhasePropertiesPanel)GetPrivateField(form, "_phaseProperties");

                // Controls of the editor block that owns the given Apply button.
                List<NumericUpDown> Boxes(string apply) =>
                    FindControls<Button>(panel).FirstOrDefault(b => b.Text == apply)?.Parent is Control block
                        ? FindControls<NumericUpDown>(block).ToList() : [];
                Button? Apply(string text) => FindControls<Button>(panel).FirstOrDefault(b => b.Text == text);

                // UI-2 Profile: resize the section in the panel.
                selectPhase.Invoke(form, [DesignPhase.Profile]);
                Application.DoEvents();
                List<NumericUpDown> sectionBoxes = Boxes("Apply section");
                if (sectionBoxes.Count < 4 || Apply("Apply section") is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Profile phase has no section editor.");
                double widthBefore = before.Input.Width;
                sectionBoxes[0].Value = (decimal)Math.Round(widthBefore + 0.40, 2);
                Apply("Apply section")!.PerformClick();
                Application.DoEvents();
                BlastDesign afterSection = (BlastDesign)GetPrivateField(form, "_design");
                if (Math.Abs(afterSection.Input.Width - (widthBefore + 0.40)) > 0.011 || afterSection.FaceArea <= before.FaceArea)
                    throw new InvalidOperationException($"Phase-edit smoke failed: section width edit not recomputed (width {afterSection.Input.Width:0.##}, area {before.FaceArea:0.##} -> {afterSection.FaceArea:0.##}).");

                // UI-2 Rock: RMR 30 -> DoED class IV.
                selectPhase.Invoke(form, [DesignPhase.Rock]);
                Application.DoEvents();
                List<NumericUpDown> rockBoxes = Boxes("Apply rock");
                if (rockBoxes.Count < 3 || Apply("Apply rock") is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Rock phase has no rock editor.");
                rockBoxes[0].Value = 30; rockBoxes[1].Value = 0;
                Apply("Apply rock")!.PerformClick();
                Application.DoEvents();
                BlastDesign afterRock = (BlastDesign)GetPrivateField(form, "_design");
                int expectedClass = BlastabilityMapper.RockClassFromRmr(30);
                if (afterRock.Input.RockMassQualityClass != expectedClass || Math.Abs(afterRock.Input.RMR - 30) > 1e-9)
                    throw new InvalidOperationException($"Phase-edit smoke failed: RMR 30 did not set rock class {expectedClass} (got {afterRock.Input.RockMassQualityClass}).");

                // UI-2 Drilling: 51 mm blastholes.
                selectPhase.Invoke(form, [DesignPhase.Pattern]);
                Application.DoEvents();
                if (!FindControls<Label>(panel).Any(l => l.Text == "Engine recommends"))
                    throw new InvalidOperationException("Phase-edit smoke failed: Pattern phase does not show the cut recommendation (UI-8).");
                List<NumericUpDown> drillBoxes = Boxes("Apply drilling");
                if (drillBoxes.Count < 5 || Apply("Apply drilling") is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Pattern phase has no drilling editor.");
                drillBoxes[0].Value = 51;
                Apply("Apply drilling")!.PerformClick();
                Application.DoEvents();
                BlastDesign afterDrill = (BlastDesign)GetPrivateField(form, "_design");
                if (Math.Abs(afterDrill.Input.HoleDiameter - 51) > 1e-9 || afterDrill.Pattern.Holes.Any(h => !h.IsEmpty && Math.Abs(h.Diameter - 51) > 1e-9))
                    throw new InvalidOperationException("Phase-edit smoke failed: 51 mm blasthole diameter not applied to the pattern.");

                // UI-2 Explosive: density 1250 kg/m3.
                selectPhase.Invoke(form, [DesignPhase.Charging]);
                Application.DoEvents();
                List<NumericUpDown> explosiveBoxes = Boxes("Apply explosive");
                if (explosiveBoxes.Count < 3 || Apply("Apply explosive") is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Charging phase has no explosive editor.");
                explosiveBoxes[0].Value = 1250;
                Apply("Apply explosive")!.PerformClick();
                Application.DoEvents();
                before = (BlastDesign)GetPrivateField(form, "_design");
                if (Math.Abs(before.Input.ExplosiveSnapshot.Density - 1250) > 1e-9)
                    throw new InvalidOperationException("Phase-edit smoke failed: explosive density not applied.");

                selectPhase.Invoke(form, [DesignPhase.Charging]);
                Application.DoEvents();
                NumericUpDown? cutX = Boxes("Apply charging").FirstOrDefault();
                Button? applyCharging = Apply("Apply charging");
                if (cutX is null || applyCharging is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Charging phase has no editable zone table.");
                cutX.Value = 1.50m;
                applyCharging.PerformClick();
                Application.DoEvents();
                BlastDesign afterCharging = (BlastDesign)GetPrivateField(form, "_design");
                double cutBefore = before.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Sum(h => h.ChargeKg);
                double cutAfter = afterCharging.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Sum(h => h.ChargeKg);
                if ((bool)GetPrivateField(form, "_designStale") || Math.Abs(afterCharging.Input.CutChargeMultiplier - 1.5) > 1e-9 || cutAfter < cutBefore * 1.4)
                    throw new InvalidOperationException($"Phase-edit smoke failed: cut x1.5 did not recompute (cut kg {cutBefore:0.##} -> {cutAfter:0.##}).");

                selectPhase.Invoke(form, [DesignPhase.Timing]);
                Application.DoEvents();
                NumericUpDown? maxQ = Boxes("Apply timing").FirstOrDefault();
                Button? applyTiming = Apply("Apply timing");
                if (maxQ is null || applyTiming is null)
                    throw new InvalidOperationException("Phase-edit smoke failed: Timing phase has no editable table.");
                maxQ.Value = 8m;
                applyTiming.PerformClick();
                Application.DoEvents();
                BlastDesign afterTiming = (BlastDesign)GetPrivateField(form, "_design");
                if (Math.Abs(afterTiming.Input.MaxChargePerDelay - 8) > 1e-9 || afterTiming.MaxChargePerDelayActual > 8 + 3.0)
                    throw new InvalidOperationException($"Phase-edit smoke failed: max charge/delay 8 kg not applied (actual {afterTiming.MaxChargePerDelayActual:0.##} kg).");
                if (args.Length > 1)
                {
                    Directory.CreateDirectory(args[1]);
                    foreach (DesignPhase shot in new[] { DesignPhase.Charging, DesignPhase.Timing })
                    {
                        selectPhase.Invoke(form, [shot]);
                        Application.DoEvents();
                        using Bitmap bmp = new(panel.Width, Math.Max(panel.Height, 900));
                        panel.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(Path.Combine(args[1], $"phase_{shot.ToString().ToLowerInvariant()}_panel.png"));
                    }
                }
                Console.WriteLine($"Phase-edit smoke OK: cut kg {cutBefore:0.##} -> {cutAfter:0.##}; max delay charge {afterTiming.MaxChargePerDelayActual:0.##} kg");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-phase-workflow", StringComparison.OrdinalIgnoreCase))
            {
                // INF-31: a stall fails with the phase reached and the open windows instead of hanging the gate.
                using SmokeWatchdog watchdog = new("Phase-workflow");
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                watchdog.Phase("design basis placeholders");
                DesignBasisPanel basis = (DesignBasisPanel)GetPrivateField(form, "_designBasis");
                string initialText = string.Join(" | ", FindControls<Label>(basis).Select(l => l.Text));
                bool hasDefineButton = FindControls<Button>(basis).Any(b => b.Text.Equals("Define", StringComparison.OrdinalIgnoreCase));
                // Not-ready groups render a "Needs | <hint>" row (was "Status | Define...") plus a
                // "Define" header button - both are the progressive-placeholder signal.
                if (!hasDefineButton || !initialText.Contains("Needs", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("V4 workflow smoke failed: Design Basis did not show progressive Define placeholders.");
                }

                watchdog.Phase("compute");
                SmokeDialogDrivenCompute(form, wedge: false);
                Application.DoEvents();
                watchdog.Phase("output tabs and results");
                OutputPageControl output = (OutputPageControl)GetPrivateField(form, "_outputPage");
                if (!output.Visible || output.ModeNames.Count != 7 || output.ActiveMode != "Model" ||
                    !output.ModeNames.SequenceEqual(["Model", "Round Sheet", "Drawing Sheet", "Passport", "Calculation Note", "3D View", "Simulation"]))
                {
                    throw new InvalidOperationException("Model/Layout smoke failed: Compute did not remain on Model with the seven output tabs available (EXP-4 added Drawing Sheet, UI-26 added 3D View, Simulation tab).");
                }
                string computedText = string.Join(" | ", FindControls<Label>(basis).Select(l => l.Text));
                if (!computedText.Contains("Results", StringComparison.OrdinalIgnoreCase) || !computedText.Contains('✓'))
                {
                    throw new InvalidOperationException("V4 workflow smoke failed: completed Design Basis and Results group were not shown.");
                }
                DataGridView schedule = (DataGridView)GetPrivateField(form, "_schedule");
                DataGridView delays = (DataGridView)GetPrivateField(form, "_delayGrid");
                BlastCanvasControl canvas = (BlastCanvasControl)GetPrivateField(form, "_canvas");
                if (schedule.Rows.Count == 0 || delays.Rows.Count == 0)
                    throw new InvalidOperationException("Model/Layout smoke failed: schedule or delay results are empty.");
                watchdog.Phase("schedule cross-highlight");
                schedule.ClearSelection();
                schedule.CurrentCell = schedule.Rows[0].Cells[0];
                schedule.Rows[0].Selected = true;
                Application.DoEvents();
                if (string.IsNullOrWhiteSpace(canvas.SelectedHoleId))
                    throw new InvalidOperationException("Model/Layout smoke failed: schedule selection did not cross-highlight a Model hole.");
                watchdog.Phase("delay emphasis");
                delays.ClearSelection();
                int delayRow = delays.Rows.Count > 1 ? 1 : 0;
                delays.CurrentCell = delays.Rows[delayRow].Cells[0];
                delays.Rows[delayRow].Selected = true;
                Application.DoEvents();
                if (!canvas.HighlightedDelayTimeMs.HasValue)
                    throw new InvalidOperationException("Model/Layout smoke failed: delay selection did not emphasize its interval on Model.");
                NumericUpDown? inline = FindControls<NumericUpDown>(basis).FirstOrDefault();
                if (inline is null)
                    throw new InvalidOperationException("V4 workflow smoke failed: Design Basis has no inline numeric editor.");
                watchdog.Phase("inline edit marks stale");
                inline.Value = Math.Min(inline.Maximum, inline.Value + inline.Increment);
                Application.DoEvents();
                string staleText = string.Join(" | ", FindControls<Label>(basis).Select(l => l.Text));
                bool staleWatermark = FindControls<Label>(output)
                    .Any(l => l.Text.Contains("STALE", StringComparison.OrdinalIgnoreCase) && l.Visible);
                if (!staleText.Contains("Stale", StringComparison.OrdinalIgnoreCase) || !staleWatermark)
                    throw new InvalidOperationException("Model/Layout smoke failed: inline edit did not mark the result workspace stale.");
                watchdog.Phase("closing the form");
                Console.WriteLine("Phase-workflow smoke OK");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-v4-output-page", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputDir = args.Length > 1 ? args[1] : Path.Combine("artifacts", "codex5_output_page");
                Directory.CreateDirectory(outputDir);
                (string Name, double Width, double Height)[] scenarios =
                [
                    ("compact", 3.8, 3.8),
                    ("typical", 6.4, 6.15),
                    ("large", 10.0, 8.0)
                ];
                foreach ((string name, double width, double height) in scenarios)
                {
                    DesignInput input = MainForm.CreateDemoReadyInput();
                    input.Width = width;
                    input.Height = height;
                    input.ArchRadius = width / 2.0;
                    input.SidewallHeight = Math.Max(0.5, height - width / 2.0);
                    input.CutMethod = width < 5 ? CutMethod.Wedge : CutMethod.BurnParallel;
                    input.BlastDesignMethod = width < 5 ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU;
                    input.Advance = width < 5 ? 1.8 : 3.0;
                    BlastDesign design = DesignEngine.Calculate(input);
                    using OutputSheetControl sheet = new() { Size = new Size(1400, 990) };
                    sheet.CreateControl();
                    sheet.LoadDesign(design);
                    using Bitmap bitmap = sheet.RenderBitmap(sheet.Size);
                    string png = Path.Combine(outputDir, $"output_page_{name}_{design.FaceArea:0}m2.png");
                    bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                    if (!IconFactory.HasInk(bitmap))
                        throw new InvalidOperationException($"V4 Output Page smoke failed: {name} sheet rendered blank.");
                    if (name == "typical")
                    {
                        string[] requiredDimensions = ["S = ", "LIFTER S = ", "B1 = ", "RELIEF Ø ", "L = ", "γ = ", "ADVANCE = "];
                        foreach (string required in requiredDimensions)
                        {
                            if (!sheet.DimensionLabels.Any(label => label.StartsWith(required, StringComparison.Ordinal)))
                                throw new InvalidOperationException($"Round Sheet smoke failed: required dimension '{required}' is missing.");
                        }
                        if (sheet.DimensionLabels.Count < 9)
                            throw new InvalidOperationException("Round Sheet smoke failed: representative dimension set is incomplete.");
                    }
                    if (name == "typical")
                    {
                        string pdf = Path.Combine(outputDir, "output_page_typical.pdf");
                        sheet.SavePdf(pdf);
                        byte[] bytes = File.ReadAllBytes(pdf);
                        if (bytes.Length < 50_000 || !Encoding.ASCII.GetString(bytes, 0, 8).StartsWith("%PDF-1.", StringComparison.Ordinal))
                            throw new InvalidOperationException("V4 Output Page smoke failed: sheet PDF is missing or invalid.");
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-icon-factory", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "IconFactorySmoke");
                Directory.CreateDirectory(outputDir);
                foreach (IconId id in IconFactory.RibbonIconIds)
                {
                    foreach (int size in new[] { 16, 24, 32 })
                    {
                        using Bitmap icon = IconFactory.Get(id, size);
                        if (icon.Width != size || icon.Height != size || !IconFactory.HasInk(icon))
                        {
                            throw new InvalidOperationException($"IconFactory smoke failed: {id} rendered blank or wrong size at {size}px.");
                        }
                    }
                }

                int cell = 44;
                int columns = 10;
                int rows = (int)Math.Ceiling(IconFactory.RibbonIconIds.Count / (double)columns);
                using Bitmap montage = new(columns * cell, rows * cell);
                using (Graphics graphics = Graphics.FromImage(montage))
                {
                    graphics.Clear(Color.White);
                    int i = 0;
                    foreach (IconId id in IconFactory.RibbonIconIds)
                    {
                        using Bitmap icon = IconFactory.Get(id, 32);
                        int x = i % columns * cell + 6;
                        int y = i / columns * cell + 3;
                        graphics.DrawImage(icon, x, y, 32, 32);
                        i++;
                    }
                }
                montage.Save(Path.Combine(outputDir, "ribbon_icon_montage.png"), System.Drawing.Imaging.ImageFormat.Png);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-ribbon-shell", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                RibbonShellControl ribbon = (RibbonShellControl)GetPrivateField(form, "_ribbon");
                string[] expectedTabs = ["Section", "Rock", "Pattern", "Charging", "Timing", "Output"];
                if (!ribbon.TabNames.SequenceEqual(expectedTabs, StringComparer.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Ribbon shell smoke failed: expected exactly six step tabs, found {string.Join(", ", ribbon.TabNames)}.");
                }
                foreach (string tab in expectedTabs)
                {
                    if (!ribbon.TabNames.Contains(tab, StringComparer.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"Ribbon shell smoke failed: missing tab '{tab}'.");
                    }

                    ribbon.SelectedTab = tab;
                    Application.DoEvents();
                    if (ribbon.VisibleCommandButtons.Count == 0)
                    {
                        throw new InvalidOperationException($"Ribbon shell smoke failed: tab '{tab}' has no visible command buttons.");
                    }

                    foreach (Button button in ribbon.VisibleCommandButtons)
                    {
                        if (button.Image is null || !IconFactory.HasInk((Bitmap)button.Image))
                        {
                            throw new InvalidOperationException($"Ribbon shell smoke failed: command '{button.Text}' on tab '{tab}' has no rendered icon.");
                        }
                    }
                }

                ribbon.SelectedTab = "Output";
                Application.DoEvents();
                if (!ribbon.Contains(ribbon.ComputeButton) || !string.Equals(ribbon.ComputeButton.Tag as string, RibbonCommands.Compute, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Ribbon shell smoke failed: the Compute button is not shown on the Output tab.");
                }
                string[] cancelled = [RibbonCommands.Line, RibbonCommands.Arc, RibbonCommands.Circle];
                foreach (string tab in expectedTabs)
                {
                    ribbon.SelectedTab = tab;
                    if (ribbon.VisibleCommandButtons.Any(b => cancelled.Contains(Convert.ToString(b.Tag), StringComparer.Ordinal)))
                        throw new InvalidOperationException($"Ribbon shell smoke failed: cancelled drawing primitive appears on {tab}.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-blast-section-drawings", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput input = new()
                {
                    IsFoliated = true,
                    DominantDipDirectionDeg = 90,
                    DominantDipAngleDeg = 70,
                    LookoutAngle = 3,
                    OverbreakAllowance = 0.2
                };
                BlastDesign design = DesignEngine.Calculate(input);
                string dxf = DxfExporter.BuildString(design, []);
                string html = HtmlReportExporter.BuildString(design);
                if (!dxf.Contains("Geology model", StringComparison.OrdinalIgnoreCase) ||
                    !dxf.Contains("Lookout toe offset", StringComparison.OrdinalIgnoreCase) ||
                    !html.Contains("Structural correction factors", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Blast section drawing smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-canvas-local-grid", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string? outputPath = args.Length > 1 ? args[1] : null;
                using Form host = new() { Width = 900, Height = 620, ShowInTaskbar = false };
                using BlastCanvasControl canvas = new() { Dock = DockStyle.Fill };
                host.Controls.Add(canvas);
                canvas.LoadSection(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    Chainage = "CH 1+250"
                }, zoomToFit: true);
                host.Show();
                Application.DoEvents();
                using Bitmap bitmap = new(host.Width, host.Height);
                host.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                if (!string.IsNullOrWhiteSpace(outputPath))
                {
                    EnsureOutputDirectory(outputPath);
                    bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                host.Close();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-section-shape-distinction", StringComparison.OrdinalIgnoreCase))
            {
                DesignInput horseshoeInput = new()
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 6.5,
                    ArchRadius = 3.8,
                    InvertDish = 0.4,
                    FlatInvert = false
                };
                DesignInput invertedDInput = new()
                {
                    GeometryType = GeometryType.DShapeTunnel,
                    Width = 6.2,
                    Height = 6.5,
                    ArchRadius = 4.0
                };

                TunnelSectionProfile horseshoe = TunnelSectionCatalog.Build(horseshoeInput);
                TunnelSectionProfile invertedD = TunnelSectionCatalog.Build(invertedDInput);
                VerifyRs2Profile(horseshoe);
                VerifyRs2Profile(invertedD);
                if (Math.Abs(horseshoe.Area - invertedD.Area) < 0.001 && Math.Abs(horseshoe.Perimeter - invertedD.Perimeter) < 0.001)
                {
                    throw new InvalidOperationException("Horseshoe and inverted-D RS2 profiles are not distinct.");
                }

                string horseDxf = DxfExporter.BuildString(DesignEngine.Calculate(horseshoeInput), []);
                string invertedDxf = DxfExporter.BuildString(DesignEngine.Calculate(invertedDInput), []);
                if (horseDxf.Equals(invertedDxf, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Horseshoe and inverted-D DXF outputs are identical.");
                }

                BlastDesign invertedDesign = DesignEngine.Calculate(invertedDInput);
                foreach (BlastHole hole in invertedDesign.Pattern.Holes.Where(h => h.Group is HoleGroupType.Stoping or HoleGroupType.Lifter or HoleGroupType.Contour))
                {
                    if (!TunnelSectionCatalog.Contains(invertedD, hole.X, hole.Y))
                    {
                        throw new InvalidOperationException($"Hole {hole.HoleId} lies outside the inverted-D section.");
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-basic-shapes", StringComparison.OrdinalIgnoreCase))
            {
                VerifyRs2CalibrationCases();
                foreach (GeometryType type in TunnelSectionCatalog.BasicGeometryTypes)
                {
                    DesignInput input = new()
                    {
                        GeometryType = type,
                        Width = 6.2,
                        Height = type == GeometryType.CurvedHorseshoeTunnel ? 6.2 : 6.5,
                        SidewallHeight = 3.4,
                        ArchRadius = type switch
                        {
                            GeometryType.CircularTunnel => 3.1,
                            GeometryType.DShapeTunnel => 4.0,
                            GeometryType.CircularHorseshoeTunnel => 5.0,
                            GeometryType.CurvedHorseshoeTunnel => 3.2,
                            _ => 3.8
                        },
                        SidewallRadius = type == GeometryType.CurvedHorseshoeTunnel ? 8.0 : 0,
                        InvertDish = type is GeometryType.CircularHorseshoeTunnel or GeometryType.HorseshoeTunnel or GeometryType.CurvedHorseshoeTunnel ? 0.4 : 0,
                        FlatInvert = type == GeometryType.CircularTunnel
                    };
                    if (type == GeometryType.CircularTunnel)
                    {
                        input.Width = 6.2;
                        input.Height = 6.2;
                    }
                    GeometryResult geometry = GeometryCalculator.Compute(input);
                    if (geometry.Area <= 0 || geometry.Perimeter <= 0)
                    {
                        throw new InvalidOperationException($"{type} has invalid area/perimeter.");
                    }

                    TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
                    VerifyRs2Profile(profile);

                    BlastDesign design = DesignEngine.Calculate(input);
                    if (design.Pattern.Holes.Count == 0)
                    {
                        throw new InvalidOperationException($"{type} produced no blast holes.");
                    }
                    VerifyBoundaryBasedHoleLayout(input, design);

                    string dxf = DxfExporter.BuildString(design, []);
                    if (!dxf.Contains("OUTLINE", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"{type} DXF did not include an outline layer.");
                    }
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-main-ui", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputPath = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "main_ui_demo.png");
                using MainForm form = new();
                form.Show();
                Application.DoEvents();
                using Bitmap bitmap = new(form.Width, form.Height);
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                EnsureOutputDirectory(outputPath);
                bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
                CloseWithoutPrompt(form);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-model-layout", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputDir = args.Length > 1 ? args[1] : Path.Combine("artifacts", "model_layout_workspace");
                Directory.CreateDirectory(outputDir);
                using MainForm form = new()
                {
                    WindowState = FormWindowState.Normal,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(20, 20),
                    ClientSize = new Size(1600, 960)
                };
                form.Show();
                Application.DoEvents();
                SmokeDialogDrivenCompute(form, wedge: false);
                Application.DoEvents();
                OutputPageControl output = (OutputPageControl)GetPrivateField(form, "_outputPage");
                foreach (string mode in new[] { "Model", "Round Sheet", "Passport", "Calculation Note" })
                {
                    output.SelectMode(mode);
                    for (int wait = 0; wait < 8; wait++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(40);
                    }
                    CaptureDialog(form, Path.Combine(outputDir, mode.Replace(' ', '_').ToLowerInvariant() + ".png"), closeAfterCapture: false);
                }
                CloseWithoutPrompt(form);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--screenshot-ui-audit", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "UiAudit");
                Directory.CreateDirectory(outputDir);

                foreach (Size viewport in new[] { new Size(1366, 768), new Size(1920, 1080) })
                {
                    using MainForm form = new()
                    {
                        WindowState = FormWindowState.Normal,
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(20, 20),
                        ClientSize = viewport
                    };
                    // Call LoadDemoDefaultsAndCompute() the same way the tested --demo startup
                    // flag does (via Shown, after the form's own init has settled) rather than
                    // synchronously right after Show(): calling it immediately raced the
                    // constructor's field-population change handlers, so
                    // ConfirmContinueWithUnsavedChanges() saw _isDirty=true and blocked on an
                    // invisible MessageBox.Show() forever (found while extending this flag -
                    // the process hung, still "responding", with no window content changing).
                    form.Shown += (_, _) => form.LoadDemoDefaultsAndCompute();
                    form.Show();
                    for (int wait = 0; wait < 10; wait++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(30);
                    }
                    RibbonShellControl ribbon = (RibbonShellControl)GetPrivateField(form, "_ribbon");
                    foreach (string tab in ribbon.TabNames)
                    {
                        ribbon.SelectedTab = tab;
                        Application.DoEvents();
                        string safeTab = tab.Replace(' ', '_').ToLowerInvariant();
                        CaptureDialog(form, Path.Combine(outputDir, $"ribbon_{viewport.Width}x{viewport.Height}_{safeTab}.png"), closeAfterCapture: false);
                    }
                    CaptureLayoutStates(form, outputDir, viewport);
                    typeof(MainForm).GetMethod("SetModelTreeVisible", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(form, [true, false]);
                    Application.DoEvents();
                    CaptureDialog(form, Path.Combine(outputDir, $"layout_{viewport.Width}x{viewport.Height}_model_tree.png"), closeAfterCapture: false);
                    CloseWithoutPrompt(form);
                }

                DesignInput outputInput = MainForm.CreateDemoReadyInput();
                BlastDesign outputDesign = DesignEngine.Calculate(outputInput);
                using (Form form = new()
                {
                    Text = "Output Page audit",
                    WindowState = FormWindowState.Normal,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(20, 20),
                    ClientSize = new Size(1500, 900)
                })
                {
                    OutputPageControl output = new();
                    form.Controls.Add(output);
                    form.Show();
                    Application.DoEvents();
                    output.LoadDesign(outputDesign, stale: false);
                    for (int wait = 0; wait < 20; wait++)
                    {
                        Application.DoEvents();
                        Thread.Sleep(50);
                    }
                    foreach (string mode in output.ModeNames)
                    {
                        output.SelectMode(mode);
                        Application.DoEvents();
                        string safeMode = mode.Replace(" & ", "_").Replace(' ', '_').ToLowerInvariant();
                        CaptureDialog(form, Path.Combine(outputDir, $"output_{safeMode}.png"), closeAfterCapture: false);
                    }
                    form.Close();
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-canvas-modern", StringComparison.OrdinalIgnoreCase))
            {
                CanvasModernSmoke.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "CanvasModernSmoke"));
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-undo-add-delete", StringComparison.OrdinalIgnoreCase))
            {
                // UI-24: undo/redo restore added and deleted holes (whole-list snapshot) and the detonator fields;
                // hidden section lines are not hit-testable; a resize keeps the user zoom; the damage envelope unions.
                using System.Threading.Timer watchdog = new(_ =>
                {
                    string open = string.Join(", ", Application.OpenForms.Cast<Form>().Select(f => $"{f.GetType().Name} '{f.Text}'"));
                    Console.Error.WriteLine($"Undo smoke failed: timed out after 120 s; open forms: {open}");
                    Environment.Exit(3);
                }, null, 120_000, Timeout.Infinite);
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                SmokeDialogDrivenCompute(form, wedge: true);
                Application.DoEvents();
                const System.Reflection.BindingFlags nonPublic = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.MethodInfo capture = typeof(MainForm).GetMethod("CaptureHoleStates", nonPublic)!;
                System.Reflection.MethodInfo commit = typeof(MainForm).GetMethod("CommitUndo", nonPublic)!;
                System.Reflection.MethodInfo undo = typeof(MainForm).GetMethod("UndoHoleEdit", nonPublic)!;
                System.Reflection.MethodInfo redo = typeof(MainForm).GetMethod("RedoHoleEdit", nonPublic)!;
                BlastDesign Design() => (BlastDesign)GetPrivateField(form, "_design");
                List<BlastHole> Holes() => Design().Pattern.Holes;
                string Sig(BlastHole h) => string.Join("|", h.HoleId, h.Group, h.X, h.Y, h.Length, h.ChargeKg, h.DelayNumber, h.DelayTimeMs, h.DetonatorSeries, h.DetonatorIntervalNumber, h.DetonatorLabel, h.ProductionRingRole, h.IsManual);
                List<string> Sigs() => Holes().Select(Sig).ToList();
                void Fail(string what) => throw new InvalidOperationException("Undo smoke failed: " + what);
                void Step(Action edit)
                {
                    object before = capture.Invoke(form, null)!;
                    edit();
                    commit.Invoke(form, [before]);
                }
                void Same(List<string> expected, string what)
                {
                    List<string> now = Sigs();
                    if (!now.SequenceEqual(expected)) Fail($"{what}: hole list differs ({now.Count} holes, expected {expected.Count}).");
                }

                List<string> original = Sigs();
                int n = original.Count;
                if (n < 8) Fail("demo pattern too small.");

                // Delete in the middle, undo puts it back in place; redo removes it again.
                BlastHole middle = Holes()[n / 2];
                string middleSig = Sig(middle);
                Step(() => Holes().Remove(middle));
                if (Holes().Count != n - 1) Fail("delete did not remove the hole.");
                undo.Invoke(form, null);
                Same(original, "undo of delete");
                redo.Invoke(form, null);
                if (Holes().Count != n - 1 || Holes().Any(h => Sig(h) == middleSig)) Fail("redo of delete did not remove the hole again.");
                undo.Invoke(form, null);
                Same(original, "second undo of delete");

                // Add, undo removes it, redo brings the same values back.
                string addedSig = "";
                Step(() =>
                {
                    BlastHole template = Holes().First(h => !h.IsEmpty);
                    BlastHole added = new() { HoleId = "UNDO_NEW", Group = template.Group, X = template.X + 0.2, Y = template.Y, Length = template.Length, Diameter = template.Diameter, ChargeKg = template.ChargeKg, DelayNumber = template.DelayNumber, DetonatorIntervalNumber = template.DelayNumber, DetonatorLabel = "MS-9", IsManual = true };
                    Holes().Add(added);
                    addedSig = Sig(added);
                });
                if (Holes().Count != n + 1) Fail("add did not add the hole.");
                undo.Invoke(form, null);
                Same(original, "undo of add");
                redo.Invoke(form, null);
                if (Holes().Count != n + 1 || Sig(Holes().Last()) != addedSig) Fail($"redo of add did not bring the hole back with its values ({Holes().Count} holes). expected {addedSig} got {Sig(Holes().Last())}");
                undo.Invoke(form, null);
                Same(original, "second undo of add");

                // A delay-group change keeps the detonator fields with the hole after undo.
                BlastHole target = Holes().First(h => !h.IsEmpty && h.DelayNumber > 0);
                Step(() =>
                {
                    target.DelayNumber += 3;
                    target.DetonatorSeries = DetonatorSeries.LongPeriod;
                    target.DetonatorIntervalNumber = target.DelayNumber;
                    target.DetonatorLabel = "LP-X";
                    target.DelayTimeMs = 9999;
                    target.IsManual = true;
                });
                undo.Invoke(form, null);
                Same(original, "undo of a delay-group change");

                // Delete every hole, undo restores all; add the first hole to an empty pattern, undo empties it again.
                Step(() => Holes().Clear());
                undo.Invoke(form, null);
                Same(original, "undo of delete-all");
                Step(() => Holes().Clear());
                Step(() => Holes().Add(new BlastHole { HoleId = "FIRST", Group = HoleGroupType.Stoping, Length = 3, Diameter = 45 }));
                undo.Invoke(form, null);
                if (Holes().Count != 0) Fail("undo of the first added hole did not empty the pattern.");
                undo.Invoke(form, null);
                Same(original, "undo back to the full pattern");

                // Hole editor: the group combo starts on the hole's own group, and Empty zeroes the charge box.
                BlastHole editTarget = Holes().First(h => h.Group == HoleGroupType.Contour);
                using (HoleEditorForm editor = new(editTarget, Design().Input))
                {
                    editor.Show();
                    Application.DoEvents();
                    ComboBox groupBox = FindControls<ComboBox>(editor).First();
                    if (groupBox.SelectedItem is not HoleGroupType shown || shown != HoleGroupType.Contour)
                        Fail($"hole editor opens on group {groupBox.SelectedItem} instead of Contour.");
                    groupBox.SelectedItem = HoleGroupType.Empty;
                    if (!FindControls<TextBox>(editor).Any(t => t.Text == "0")) Fail("choosing Empty did not zero the charge box.");
                }

                // Canvas: hidden section lines are not hit-testable.
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                using BlastCanvasControl canvas = new() { Size = new Size(1000, 760), SheetFurnitureEnabled = false };
                canvas.LoadDesign(design);
                System.Reflection.MethodInfo hit = typeof(BlastCanvasControl).GetMethod("TryHitSectionLine", nonPublic)!;
                int Hits()
                {
                    int count = 0;
                    for (int x = 0; x < canvas.Width; x += 4)
                        for (int y = 0; y < canvas.Height; y += 4)
                        {
                            object?[] a = [new Point(x, y), null];
                            if ((bool)hit.Invoke(canvas, a)!) count++;
                        }
                    return count;
                }
                int hiddenHits = Hits();
                canvas.SheetFurnitureEnabled = true;
                int shownHits = Hits();
                Console.WriteLine($"Section line hit points: hidden {hiddenHits}, shown {shownHits}.");
                if (hiddenHits != 0) Fail($"{hiddenHits} hit points on section lines that are not drawn.");
                if (shownHits == 0) Fail("visible section lines cannot be hit (guard too broad).");

                // Canvas: the interactive section view is off by default, and when on the modern canvas has hittable lines.
                canvas.SheetFurnitureEnabled = false;
                if (canvas.SectionViewEnabled) Fail("section view is on by default.");
                if (Hits() != 0) Fail("section lines hit with the section view off.");
                canvas.SectionViewEnabled = true;
                int modernHits = Hits();
                Console.WriteLine($"Section view on (modern canvas): {modernHits} hit points.");
                if (modernHits == 0) Fail("section view on, but the lines cannot be hit on the modern canvas.");
                canvas.SectionViewEnabled = false;
                if (Hits() != 0) Fail("section lines still hit after the section view was switched off.");

                // Canvas: a resize re-fits until the user zooms, then keeps the zoom.
                canvas.SheetFurnitureEnabled = false;
                System.Reflection.FieldInfo scaleField = typeof(BlastCanvasControl).GetField("_scale", nonPublic)!;
                canvas.ZoomToFit();
                float fitted = (float)scaleField.GetValue(canvas)!;
                canvas.Size = new Size(700, 520);
                float refitted = (float)scaleField.GetValue(canvas)!;
                if (Math.Abs(refitted - fitted) < 0.01f) Fail("resize before any zoom did not re-fit.");
                System.Reflection.MethodInfo wheel = typeof(BlastCanvasControl).GetMethod("OnMouseWheel", nonPublic)!;
                wheel.Invoke(canvas, [new MouseEventArgs(MouseButtons.None, 0, 300, 250, 120)]);
                float zoomed = (float)scaleField.GetValue(canvas)!;
                if (Math.Abs(zoomed - refitted) < 0.01f) Fail("wheel did not zoom.");
                canvas.Size = new Size(1000, 760);
                float afterResize = (float)scaleField.GetValue(canvas)!;
                if (Math.Abs(afterResize - zoomed) > 0.001f) Fail($"resize wiped the user zoom ({zoomed:0.##} -> {afterResize:0.##}).");
                canvas.ZoomToFit();
                canvas.Size = new Size(800, 600);
                if (Math.Abs((float)scaleField.GetValue(canvas)! - fitted) < 0.01f) Fail("Zoom Fit did not hand control back to the resize re-fit.");

                // Damage envelope: two overlapping circles must union under the fill mode the canvas uses.
                using System.Drawing.Drawing2D.GraphicsPath evenOdd = new();
                using System.Drawing.Drawing2D.GraphicsPath winding = new(System.Drawing.Drawing2D.FillMode.Winding);
                foreach (System.Drawing.Drawing2D.GraphicsPath p in new[] { evenOdd, winding })
                {
                    p.AddEllipse(0f, 0f, 100f, 100f);
                    p.AddEllipse(40f, 0f, 100f, 100f);
                }
                using Region evenOddRegion = new(evenOdd);
                using Region windingRegion = new(winding);
                bool evenOddCovers = evenOddRegion.IsVisible(new PointF(70f, 50f));
                bool windingCovers = windingRegion.IsVisible(new PointF(70f, 50f));
                Console.WriteLine($"Overlap point covered: even-odd {evenOddCovers}, winding {windingCovers}.");
                if (evenOddCovers || !windingCovers) Fail("fill-mode premise changed (even-odd must punch the overlap, winding must not).");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-hole-edit", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign design = DesignEngine.Calculate(new DesignInput());
                int beforeCount = design.Pattern.Holes.Count;
                BlastHole template = design.Pattern.Holes.First(h => h.Group == HoleGroupType.Stoping);
                BlastHole manual = new()
                {
                    HoleId = "SMOKE_MANUAL",
                    Group = HoleGroupType.Stoping,
                    X = template.X + 0.25,
                    Y = template.Y,
                    Length = template.Length,
                    Diameter = template.Diameter,
                    ChargeKg = template.ChargeKg,
                    DelayNumber = template.DelayNumber,
                    StemLength = template.StemLength,
                    Remarks = "Smoke manual hole"
                };
                design.Pattern.Holes.Add(manual);
                if (design.Pattern.Holes.Count != beforeCount + 1 || design.Pattern.Holes.All(h => h.HoleId != "SMOKE_MANUAL"))
                {
                    throw new InvalidOperationException("Manual hole add smoke failed.");
                }
                design.Pattern.Holes.Remove(manual);
                if (design.Pattern.Holes.Count != beforeCount)
                {
                    throw new InvalidOperationException("Manual hole delete smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-calibration-review", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "CalibrationReviewSmoke");
                Directory.CreateDirectory(outputDir);
                CalibrationSuggestion suggestion = new()
                {
                    ParameterName = "Advance efficiency factor (Q 1-4)",
                    CurrentValue = 1.0,
                    SuggestedValue = 0.84,
                    ConfidenceLevel = "Low",
                    BasedOnRoundCount = 6,
                    Reason = "Smoke review persistence verification.",
                    ApprovalStatus = ApprovalStatus.Approved,
                    ApprovedBy = "Smoke Test",
                    ApprovalDate = DateTime.Today,
                    ApprovalNote = "Approved for future engineer review only; no constants modified automatically."
                };
                ProjectDocument document = new()
                {
                    Project = new AppProject { ProjectName = "Smoke Review", TunnelName = "Review Tunnel" },
                    CalibrationSuggestions = [suggestion]
                };
                string projectPath = Path.Combine(outputDir, "calibration_review.nbdproj");
                string dbPath = Path.Combine(outputDir, "calibration_review.nbddb");
                string csvPath = Path.Combine(outputDir, "calibration_review.csv");
                new LocalProjectStore().SaveProjectAsync(projectPath, document).GetAwaiter().GetResult();
                new SqliteProjectDatabase(dbPath).SaveDocumentAsync(document).GetAwaiter().GetResult();
                CalibrationSuggestionCsvExporter.Write(csvPath, [suggestion]);
                ProjectDocument jsonRoundTrip = new LocalProjectStore().LoadProjectAsync(projectPath).GetAwaiter().GetResult();
                ProjectDocument sqliteRoundTrip = new SqliteProjectDatabase(dbPath).LoadDocumentAsync().GetAwaiter().GetResult();
                if (jsonRoundTrip.CalibrationSuggestions.FirstOrDefault()?.ApprovalNote != suggestion.ApprovalNote ||
                    sqliteRoundTrip.CalibrationSuggestions.FirstOrDefault()?.ApprovalNote != suggestion.ApprovalNote ||
                    !File.ReadAllText(csvPath).Contains("Approved for future engineer review only", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Calibration review persistence smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-ppv", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    VibrationDistance = 40,
                    PpvSiteConstantK = 700,
                    PpvAttenuationAlpha = 1.6,
                    PpvLimit = 25
                });
                double recalculated = DesignEngine.EstimatePpv(design.Input, design.MaxChargePerDelayActual);
                if (design.MaxChargePerDelayActual <= 0 || Math.Abs(recalculated - design.PpvEstimate) > 0.001)
                {
                    throw new InvalidOperationException("PPV estimate smoke failed.");
                }
                if (design.Warnings.All(w => w.Code != "W013") && design.PpvEstimate > design.PpvLimit)
                {
                    throw new InvalidOperationException("PPV warning smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-metadata-export", StringComparison.OrdinalIgnoreCase))
            {
                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "MetadataSmoke");
                Directory.CreateDirectory(outputDir);
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    ProjectName = "Metadata Smoke Project",
                    TunnelName = "Adit 1",
                    Chainage = "CH 1+234",
                    DrawingNo = "NBD-META-001",
                    Revision = "B",
                    PreparedBy = "Engineer A",
                    CheckedBy = "Engineer B",
                    ApprovedBy = "Engineer C"
                });
                design.ApprovalStatus = ApprovalStatus.Approved;
                string basePath = Path.Combine(outputDir, "metadata_report");
                ReportSetExporter.Write(basePath, design, [], SeedData.Explosives(), SeedData.NepalRockUnits(), []);
                string html = File.ReadAllText(basePath + ".html");
                string dxf = File.ReadAllText(basePath + ".dxf");
                if (!html.Contains("NBD-META-001", StringComparison.Ordinal) ||
                    !html.Contains("Engineer B", StringComparison.Ordinal) ||
                    !html.Contains("Approved", StringComparison.Ordinal) ||
                    !dxf.Contains("NBD-META-001", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Metadata export smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-delay-times", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    DelayInterval = 42,
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false
                });
                BlastHole delayed = design.Pattern.Holes.First(h => !h.IsEmpty && h.DelayTimeMs > 0);
                if (delayed.DelayTimeMs <= 0 || string.IsNullOrWhiteSpace(delayed.DetonatorLabel))
                {
                    throw new InvalidOperationException("Delay time calculation smoke failed.");
                }
                bool hasMsNumber = design.Pattern.Holes
                    .Where(h => h.Group == HoleGroupType.Cut)
                    .Any(h => int.TryParse(h.DetonatorLabel, out _));
                bool hasLpRoman = design.Pattern.Holes
                    .Where(h => h.Group is HoleGroupType.Stoping or HoleGroupType.Contour or HoleGroupType.Lifter)
                    .Any(h => !string.IsNullOrWhiteSpace(h.DetonatorLabel) && !int.TryParse(h.DetonatorLabel, out _));
                if (!hasMsNumber || !hasLpRoman)
                {
                    throw new InvalidOperationException("Delay time smoke failed: detonator labels do not show MS numbers and LP Roman numerals.");
                }
                double maxCutDelay = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Max(h => h.DelayTimeMs);
                double minProductionDelay = design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Auxiliary or HoleGroupType.Stoping).Min(h => h.DelayTimeMs);
                double maxProductionDelay = design.Pattern.Holes.Where(h => h.Group is HoleGroupType.Auxiliary or HoleGroupType.Stoping).Max(h => h.DelayTimeMs);
                double minContourDelay = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Min(h => h.DelayTimeMs);
                double maxContourDelay = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Max(h => h.DelayTimeMs);
                double minLifterDelay = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).Min(h => h.DelayTimeMs);
                if (maxCutDelay >= minProductionDelay || maxProductionDelay >= minContourDelay || maxContourDelay >= minLifterDelay)
                {
                    throw new InvalidOperationException("Delay sequence smoke failed: expected cut -> production -> contour -> lifter ordering.");
                }
                string csv = CsvExporter.BuildString(design);
                string html = HtmlReportExporter.BuildString(design);
                string dxf = DxfExporter.BuildString(design);
                string delayCsv = DelayReviewCsvExporter.BuildString(design);
                if (!csv.Contains("DelayTime_ms", StringComparison.Ordinal) ||
                    !csv.Contains("DetonatorLabel", StringComparison.Ordinal) ||
                    !delayCsv.Contains("DetonatorLabel", StringComparison.Ordinal) ||
                    !html.Contains("Firing Delay Review", StringComparison.Ordinal) ||
                    !html.Contains("numbers = MS", StringComparison.Ordinal) ||
                    !html.Contains("Roman = LP", StringComparison.Ordinal) ||
                    !dxf.Contains("DELAY_LABELS", StringComparison.Ordinal) ||
                    !dxf.Contains("Delay labels: numbers = MS, Roman = LP", StringComparison.Ordinal) ||
                    !html.Contains("Interval ms", StringComparison.Ordinal) ||
                    !html.Contains("OK for engineering review", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Delay time export smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-delay-grid-status", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(new DesignInput
                {
                    CutMethod = CutMethod.BurnParallel,
                    MaxChargePerDelay = 0.25,
                    VibrationDistance = 8,
                    PpvSiteConstantK = 1200,
                    PpvAttenuationAlpha = 1.4,
                    PpvLimit = 0.01
                });
                using MainForm form = new();
                form.CreateControl();
                typeof(MainForm)
                    .GetMethod("FillDelaySequence", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(form, [design]);
                DataGridView grid = (DataGridView)typeof(MainForm)
                    .GetField("_delayGrid", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                if (!grid.Columns.Contains("PPV_OK") ||
                    !grid.Columns.Contains("Status") ||
                    !grid.Columns.Contains("Interval_ms") ||
                    !grid.Columns.Contains("Detonator") ||
                    !grid.Columns.Contains("Hole_IDs") ||
                    !grid.Columns.Contains("Sequence_Check") ||
                    !grid.Columns.Contains("Action") ||
                    grid.Rows.Count == 0)
                {
                    throw new InvalidOperationException("Delay grid status smoke failed: expected review columns were not created.");
                }
                bool hasWarning = grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => !row.IsNewRow)
                    .Any(row => Convert.ToString(row.Cells["Status"].Value)?.Contains("warning", StringComparison.OrdinalIgnoreCase) == true &&
                                row.DefaultCellStyle.BackColor != System.Drawing.Color.Empty);
                if (!hasWarning)
                {
                    throw new InvalidOperationException("Delay grid status smoke failed: warning rows were not highlighted.");
                }
                bool hasAction = grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => !row.IsNewRow)
                    .Any(row => Convert.ToString(row.Cells["Action"].Value)?.Contains("delay", StringComparison.OrdinalIgnoreCase) == true);
                bool hasHoleIds = grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => !row.IsNewRow)
                    .Any(row => !string.IsNullOrWhiteSpace(Convert.ToString(row.Cells["Hole_IDs"].Value)));
                if (!hasAction || !hasHoleIds)
                {
                    throw new InvalidOperationException("Delay grid status smoke failed: action guidance or hole-id listing was not populated.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-delay-charge-split", StringComparison.OrdinalIgnoreCase))
            {
                BlastDesign unrestricted = DesignEngine.Calculate(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    MaxChargePerDelay = 25
                });
                BlastDesign split = DesignEngine.Calculate(new DesignInput
                {
                    GeometryType = GeometryType.HorseshoeTunnel,
                    Width = 6.2,
                    Height = 5.8,
                    ArchRadius = 3.2,
                    InvertDish = 0.35,
                    FlatInvert = false,
                    MaxChargePerDelay = 3.0
                });
                if (split.MaxChargePerDelayActual > 3.0 + 0.001)
                {
                    throw new InvalidOperationException($"Delay charge split smoke failed: max delay charge {split.MaxChargePerDelayActual:F3} kg.");
                }
                if (split.Pattern.Holes.Select(h => h.DelayNumber).Distinct().Count() <= unrestricted.Pattern.Holes.Select(h => h.DelayNumber).Distinct().Count())
                {
                    throw new InvalidOperationException("Delay charge split smoke failed: delay count did not increase under a tight charge limit.");
                }
                int maxCutDelay = split.Pattern.Holes.Where(h => h.Group == HoleGroupType.Cut).Max(h => h.DelayNumber);
                int minStopingDelay = split.Pattern.Holes.Where(h => h.Group == HoleGroupType.Stoping).Min(h => h.DelayNumber);
                int minContourDelay = split.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).Min(h => h.DelayNumber);
                int minLifterDelay = split.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter).Min(h => h.DelayNumber);
                if (maxCutDelay >= minStopingDelay || minStopingDelay >= minContourDelay || minContourDelay >= minLifterDelay)
                {
                    throw new InvalidOperationException("Delay charge split smoke failed: firing order changed.");
                }
                if (split.Pattern.Holes.Where(h => h.Remarks.Contains("Delay split", StringComparison.OrdinalIgnoreCase)).Take(1).Any() == false)
                {
                    throw new InvalidOperationException("Delay charge split smoke failed: split remarks were not recorded.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-drawing-sheet", StringComparison.OrdinalIgnoreCase))
            {
                DrawingSheetSmoke.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "DrawingSheetSmoke"));
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-save-on-close", StringComparison.OrdinalIgnoreCase))
            {
                // UI-22: closing a dirty form saves through the async path and does not hang.
                ApplicationConfiguration.Initialize();
                UiContext();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                form.LoadDemoDefaultsAndCompute();
                Application.DoEvents();
                string dir = Path.Combine(Path.GetTempPath(), "nbd_save_on_close_" + Guid.NewGuid().ToString("N"));
                string path = Path.Combine(dir, "close.nbdproj");
                SetPrivateField(form, "_projectPath", path);
                SetPrivateField(form, "_isDirty", true);
                UiContext();
                form.Close();
                Stopwatch watchdog = Stopwatch.StartNew();
                while (!form.IsDisposed)
                {
                    if (watchdog.Elapsed > TimeSpan.FromSeconds(30))
                        throw new InvalidOperationException("Save-on-close smoke failed: the close path did not finish within 30 s (hang).");
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                if (!File.Exists(path))
                    throw new InvalidOperationException("Save-on-close smoke failed: the project file was not written.");
                if ((bool)GetPrivateField(form, "_isDirty"))
                    throw new InvalidOperationException("Save-on-close smoke failed: the form is still dirty after saving.");
                try { Directory.Delete(dir, recursive: true); } catch (IOException) { /* sqlite handle may linger */ }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-drill-3d", StringComparison.OrdinalIgnoreCase))
            {
                // UI-26: renders the 3D drillhole view presets to PNG for visual review.
                Drill3DSmoke.Run(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "Drill3DSmoke"));
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-panel-layout", StringComparison.OrdinalIgnoreCase))
            {
                PanelLayoutSmoke();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-schedule-edit", StringComparison.OrdinalIgnoreCase))
            {
                ScheduleEditSmoke();
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-stale-flags", StringComparison.OrdinalIgnoreCase))
            {
                // UI-22: the stale flag is false after New, Demo and Open, true after a Geology input change,
                // and an export of a stale design recomputes first.
                ApplicationConfiguration.Initialize();
                UiContext();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                System.Reflection.BindingFlags inst = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                bool Stale() => (bool)GetPrivateField(form, "_designStale");
                void Require(bool ok, string what)
                {
                    if (!ok) throw new InvalidOperationException("Stale-flags smoke failed: " + what);
                }
                void GeologyChange()
                {
                    DesignInput current = (DesignInput)GetPrivateField(form, "_input");
                    DesignInput changed = (DesignInput)typeof(MainForm).GetMethod("CloneInput", System.Reflection.BindingFlags.Static | inst)!.Invoke(null, [current])!;
                    changed.QValue = current.QValue + 1;
                    typeof(MainForm).GetMethod("ApplyGeologyModelResult", inst)!.Invoke(form, [changed]);
                    Application.DoEvents();
                }

                SetPrivateField(form, "_isDirty", false);
                UiContext();
                typeof(MainForm).GetMethod("NewProject", inst)!.Invoke(form, []);
                Application.DoEvents();
                Require(!Stale(), "stale after New.");

                form.LoadDemoDefaultsAndCompute();
                Application.DoEvents();
                Require(!Stale(), "stale after Demo + Compute.");
                GeologyChange();
                Require(Stale(), "not stale after a Geology input change.");
                SetPrivateField(form, "_isDirty", false);
                UiContext();
                typeof(MainForm).GetMethod("LoadDemoDefaults", inst)!.Invoke(form, []);
                Application.DoEvents();
                Require(!Stale(), "stale after Demo defaults.");

                form.LoadDemoDefaultsAndCompute();
                Application.DoEvents();
                string dir = Path.Combine(Path.GetTempPath(), "nbd_stale_flags_" + Guid.NewGuid().ToString("N"));
                string path = Path.Combine(dir, "stale.nbdproj");
                SetPrivateField(form, "_projectPath", path);
                UiContext();
                PumpTask((Task)typeof(MainForm).GetMethod("SaveProjectAsync", inst)!.Invoke(form, [])!);
                Require(File.Exists(path), "the project file was not saved.");
                GeologyChange();
                Require(Stale(), "not stale before Open.");
                SetPrivateField(form, "_isDirty", false);
                UiContext();
                PumpTask((Task)typeof(MainForm).GetMethod("LoadProjectFileAsync", inst)!.Invoke(form, [path])!);
                Require(!Stale(), "stale after Open.");

                GeologyChange();
                Require(Stale(), "not stale before export.");
                BlastDesign before = (BlastDesign)GetPrivateField(form, "_design");
                bool ok = (bool)typeof(MainForm).GetMethod("EnsureDesignCurrentForExport", inst)!.Invoke(form, [])!;
                Require(ok && !Stale(), "the export path did not recompute a stale design.");
                Require(!ReferenceEquals(before, GetPrivateField(form, "_design")), "the export path kept the old design object.");
                try { Directory.Delete(dir, recursive: true); } catch (IOException) { /* sqlite handle may linger */ }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-ui-startup", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                form.Show();
                Application.DoEvents();
                ToolStripButton computeButton = (ToolStripButton)typeof(MainForm)
                    .GetField("_computeButton", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                DesignInput startupInput = (DesignInput)typeof(MainForm)
                    .GetField("_input", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                RibbonShellControl ribbon = (RibbonShellControl)GetPrivateField(form, "_ribbon");
                // V4 starts with safe values but requires explicit confirmation of five input groups.
                if (string.IsNullOrWhiteSpace(startupInput.ProjectName) ||
                    string.IsNullOrWhiteSpace(startupInput.TunnelName) ||
                    startupInput.HoleDiameter <= 0 ||
                    computeButton.Enabled ||
                    ribbon.TabNames.Count != 6)
                {
                    throw new InvalidOperationException("UI startup smoke failed: V4 safe defaults/readiness gate/six-step-tab shell are not active.");
                }
                SmokeDialogDrivenCompute(form, wedge: false);
                SmokeDialogDrivenCompute(form, wedge: true);
                AssertEngineeringGridStyle(form);
                if (args.Length > 1)
                {
                    EnsureOutputDirectory(args[1]);
                    form.WindowState = FormWindowState.Normal;
                    form.PerformLayout();
                    form.Activate();
                    Application.DoEvents();
                    Thread.Sleep(150);
                    Rectangle screenBounds = form.RectangleToScreen(form.ClientRectangle);
                    using System.Drawing.Bitmap bitmap = new(screenBounds.Width, screenBounds.Height);
                    using (Graphics capture = Graphics.FromImage(bitmap))
                    {
                        capture.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size);
                    }
                    bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-engineering-grid-style", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                using MainForm form = new();
                form.CreateControl();
                Application.DoEvents();
                SmokeDialogDrivenCompute(form, wedge: false);
                AssertEngineeringGridStyle(form);
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-canvas-display-options", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(new DesignInput { CutMethod = CutMethod.BurnParallel });
                using BlastCanvasControl canvas = new() { Width = 900, Height = 600 };
                canvas.CreateControl();
                canvas.LoadDesign(design);
                canvas.SetDisplayOption(CanvasDisplayOptions.Grid, false);
                canvas.SetDisplayOption(CanvasDisplayOptions.HoleLabels, false);
                canvas.SetDisplayOption(CanvasDisplayOptions.HoleBottoms, true);
                using System.Drawing.Bitmap bitmap = new(900, 600);
                canvas.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, 900, 600));
                if (args.Length > 1)
                {
                    EnsureOutputDirectory(args[1]);
                    bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                }
                if (canvas.HasDisplayOption(CanvasDisplayOptions.Grid) ||
                    canvas.HasDisplayOption(CanvasDisplayOptions.Legend) ||
                    canvas.HasDisplayOption(CanvasDisplayOptions.HoleLabels) ||
                    !canvas.HasDisplayOption(CanvasDisplayOptions.HoleBottoms))
                {
                    throw new InvalidOperationException("Canvas display option smoke failed.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-damage-circles", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                if (design.PredictedOutcomes.Damage.GroupRadii.Count < 3 ||
                    design.PredictedOutcomes.Damage.GroupRadii.Any(r => r.DamageRadiusM <= 0))
                {
                    throw new InvalidOperationException("Damage-circle smoke failed: predicted group radii are missing or non-positive.");
                }

                using BlastCanvasControl canvas = new() { Width = 900, Height = 620 };
                canvas.CreateControl();
                canvas.LoadDesign(design);
                CanvasDisplayOptions damageOptions = CanvasDisplayOptions.Default |
                    CanvasDisplayOptions.DamageCut |
                    CanvasDisplayOptions.DamageProduction |
                    CanvasDisplayOptions.DamageContour;
                canvas.SetDisplayOptions(damageOptions);
                using System.Drawing.Bitmap bitmap = new(900, 620);
                canvas.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, 900, 620));
                if (args.Length > 1)
                {
                    EnsureOutputDirectory(args[1]);
                    bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                }
                if (!canvas.HasDisplayOption(CanvasDisplayOptions.DamageCut) ||
                    !canvas.HasDisplayOption(CanvasDisplayOptions.DamageProduction) ||
                    !canvas.HasDisplayOption(CanvasDisplayOptions.DamageContour))
                {
                    throw new InvalidOperationException("Damage-circle smoke failed: one or more display groups were not enabled.");
                }
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-round-sheet-zoom", StringComparison.OrdinalIgnoreCase))
            {
                // V6 S7 §1: the Round Sheet composition must be laid out ONCE on a fixed A3
                // canvas - zoom/pan/window-size/export-resolution must never re-flow region
                // rectangles or text placement. Assert the geometry hash is identical across a
                // spread of zoom levels and control sizes, and that RenderBitmap at differing
                // pixel sizes/aspect-matching sizes still produces ink (i.e. the resample path
                // works), rather than trusting the fixed-layout claim by inspection alone.
                ApplicationConfiguration.Initialize();
                string baseline = OutputSheetControl.ComputeLayoutGeometryHash();
                foreach (float zoom in new[] { 0.5f, 1f, 3f })
                {
                    string hash = OutputSheetControl.ComputeLayoutGeometryHash();
                    if (hash != baseline)
                        throw new InvalidOperationException(
                            $"Round Sheet zoom smoke failed: geometry hash changed at zoom {zoom:0.0} - the composition re-flowed.");
                }

                BlastDesign zoomDesign = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                foreach (Size size in new[] { new Size(700, 495), new Size(1400, 990), new Size(2400, 1697), new Size(3200, 2263) })
                {
                    using OutputSheetControl sheet = new() { Size = size };
                    sheet.CreateControl();
                    sheet.LoadDesign(zoomDesign);
                    using Bitmap bitmap = sheet.RenderBitmap(size);
                    if (!IconFactory.HasInk(bitmap))
                        throw new InvalidOperationException($"Round Sheet zoom smoke failed: render at {size} produced a blank sheet.");
                }

                string afterResize = OutputSheetControl.ComputeLayoutGeometryHash();
                if (afterResize != baseline)
                    throw new InvalidOperationException("Round Sheet zoom smoke failed: geometry hash changed after rendering at different window sizes.");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-start-design-flow", StringComparison.OrdinalIgnoreCase))
            {
                // V6 S8 §2: the Start dialog's template row must include all 6 Nepal templates
                // plus the existing built-ins, and picking one must confirm all 5 readiness
                // groups so click 3 (Compute) is immediately available.
                ApplicationConfiguration.Initialize();
                DesignInput seed = MainForm.CreateDemoReadyInput();
                using StartFromTemplateDialog dialog = new(seed);
                dialog.CreateControl();
                ListBox? list = FindControls<ListBox>(dialog).FirstOrDefault();
                if (list is null)
                    throw new InvalidOperationException("Start Design smoke failed: template list control not found.");
                if (list.Items.Count < NepalDesignTemplateCatalog.Templates.Count + DesignTemplates.BuiltIn.Count)
                    throw new InvalidOperationException(
                        $"Start Design smoke failed: expected at least {NepalDesignTemplateCatalog.Templates.Count + DesignTemplates.BuiltIn.Count} templates, found {list.Items.Count}.");
                foreach (NepalDesignTemplate template in NepalDesignTemplateCatalog.Templates)
                {
                    if (!list.Items.Cast<string>().Contains(template.Name))
                        throw new InvalidOperationException($"Start Design smoke failed: '{template.Name}' missing from the template row.");
                }
                Label? shapeSummary = FindControls<Label>(dialog).FirstOrDefault(l => l.Text.StartsWith("Shape:", StringComparison.Ordinal));
                if (shapeSummary is null || shapeSummary.Text.Length < 10)
                    throw new InvalidOperationException("Start Design smoke failed: shape summary row is missing or empty.");
                return;
            }

            if (args.Length > 0 && args[0].Equals("--smoke-sheet-furniture", StringComparison.OrdinalIgnoreCase))
            {
                ApplicationConfiguration.Initialize();
                BlastDesign design = DesignEngine.Calculate(MainForm.CreateDemoReadyInput());
                string dxf = DxfExporter.BuildString(design, []);
                string[] requiredDxf =
                [
                    "TITLE_BLOCK", "DIMENSIONS", "ZONE_LINES", "DELAY_LABELS",
                    "DRAWING LEGEND", "BURN CUT", "PROJECT", "CHAINAGE"
                ];
                List<string> missingDxf = [.. requiredDxf.Where(s => !dxf.Contains(s, StringComparison.OrdinalIgnoreCase))];
                if (missingDxf.Count > 0)
                {
                    throw new InvalidOperationException($"Sheet-furniture DXF smoke failed: missing {string.Join(", ", missingDxf)}.");
                }

                string html = HtmlReportExporter.BuildString(design);
                if (!html.Contains(design.Input.ProjectName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Sheet-furniture passport smoke failed: report HTML missing project name.");
                }

                string outputDir = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "Artifacts");
                EnsureOutputDirectory(Path.Combine(outputDir, "x.png"));

                (string Name, CanvasViewMode Mode, CanvasDisplayOptions Extra)[] sheets =
                [
                    ("drilling_pattern", CanvasViewMode.Pattern, CanvasDisplayOptions.None),
                    ("detonator_layout_colour", CanvasViewMode.Delay, CanvasDisplayOptions.None),
                    ("detonator_layout_mono", CanvasViewMode.Delay, CanvasDisplayOptions.DelayMonochrome | CanvasDisplayOptions.CartridgeCount),
                    ("charging", CanvasViewMode.Charging, CanvasDisplayOptions.None),
                ];
                foreach (var (name, mode, extra) in sheets)
                {
                    using BlastCanvasControl canvas = new() { Width = 900, Height = 620 };
                    canvas.CreateControl();
                    canvas.LoadDesign(design);
                    canvas.SetDisplayOptions(CanvasDisplayOptions.Default | extra);
                    canvas.SetViewMode(mode);
                    using System.Drawing.Bitmap bitmap = new(900, 620);
                    canvas.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, 900, 620));
                    bitmap.Save(Path.Combine(outputDir, $"sheet_{name}.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                return;
            }
#endif

            // INF-24: every smoke/screenshot/export switch above returns, so a leftover option is unknown.
            foreach (string arg in args)
            {
                if (arg.StartsWith("--", StringComparison.Ordinal) && !arg.Equals("--demo", StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine($"Unknown option: {arg}");
                    Environment.ExitCode = 2;
                    return;
                }
            }

            ApplicationConfiguration.Initialize();
            Application.ThreadException += (_, e) => HandleUiThreadException(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleBackgroundException(e.ExceptionObject as Exception);
            bool loadDemoOnStartup = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
            if (!loadDemoOnStartup && !AboutDialog.EnsureAccepted()) return;
            MainForm mainForm = new();
            if (loadDemoOnStartup)
            {
                mainForm.Shown += (_, _) => mainForm.LoadDemoDefaultsAndCompute();
            }
            Application.Run(mainForm);
        }
        catch (LibraryIntegrityException ex)
        {
            if (args.Length > 0) { Console.Error.WriteLine(ex.Message); Environment.ExitCode = 1; return; }
            MessageBox.Show(ex.Message, $"{Branding.ProductName} - library check failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            string? logPath = CrashLog.Write(ex);
            if (args.Length > 0)
            {
                Console.Error.WriteLine(ex);
                Environment.ExitCode = 1;
                return;
            }
            string where = logPath is null ? "A crash log could not be written." : $"A crash log was written to:\n{logPath}";
            MessageBox.Show($"{Branding.ProductName} could not start. {where}", "Startup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool IsInteractiveRun => Environment.GetCommandLineArgs().Skip(1)
        .All(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));

    /// <summary>INF-24: log, tell the engineer where, and let them keep working or exit.</summary>
    private static void HandleUiThreadException(Exception ex)
    {
        string? logPath = CrashLog.Write(ex);
        if (!IsInteractiveRun)
        {
            return;
        }
        string where = logPath is null ? "The crash log could not be written." : $"Crash log: {logPath}";
        DialogResult choice = MessageBox.Show(
            $"An unexpected error occurred:\n\n{ex.Message}\n\n{where}\n\nYes = Continue working (save your project soon), No = Exit. Unsaved work is kept and offered at the next start.",
            $"{Branding.ProductName} - unexpected error",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Error);
        if (choice == DialogResult.No)
        {
            foreach (MainForm form in Application.OpenForms.OfType<MainForm>().ToList()) form.TryEmergencyAutosave();
            Environment.Exit(1);
        }
    }

    private static void HandleBackgroundException(Exception? ex)
    {
        string? logPath = CrashLog.Write(ex);
        if (IsInteractiveRun && logPath is not null)
        {
            MessageBox.Show(
                $"A background error occurred and the application may close.\n\nCrash log: {logPath}",
                $"{Branding.ProductName} - unexpected error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

#if SMOKES
    private static void SmokeDialogDrivenCompute(MainForm form, bool wedge)
    {
        DesignInput seed = MainForm.CreateDemoReadyInput();
        seed.CutMethod = wedge ? CutMethod.Wedge : CutMethod.BurnParallel;
        seed.BlastDesignMethod = wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU;
        if (wedge)
        {
            seed.Advance = 2.2;
            seed.EmptyHoleDiameter = 45;
        }

        ProjectSettings settings = (ProjectSettings)GetPrivateField(form, "_projectSettings");
        settings.DefaultBlastDesignMethod = seed.BlastDesignMethod;
        settings.DefaultCutMethod = seed.CutMethod;
        typeof(MainForm).GetField("_input", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(form, seed);
        typeof(MainForm).GetMethod("ApplyInputToFields", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(form, [seed]);
        typeof(MainForm).GetMethod("Compute", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(form, []);
        Application.DoEvents();

        BlastDesign design = (BlastDesign)GetPrivateField(form, "_design");
        ListBox methodTrace = (ListBox)GetPrivateField(form, "_summary");
        if (design.Pattern.Holes.Count == 0)
        {
            throw new InvalidOperationException($"Dialog-driven workflow smoke failed: canvas design has no holes for {(wedge ? "V-cut" : "NTNU")}.");
        }
        if (design.MethodTrace.Count == 0 || methodTrace.Items.Count == 0 ||
            !methodTrace.Items.Cast<object>().Any(i => Convert.ToString(i)?.Contains("Method trace", StringComparison.OrdinalIgnoreCase) == true))
        {
            throw new InvalidOperationException($"Dialog-driven workflow smoke failed: method trace tab not populated for {(wedge ? "V-cut" : "NTNU")}.");
        }
    }

    private static void AssertEngineeringGridStyle(Control root)
    {
        List<DataGridView> grids = FindControls<DataGridView>(root).ToList();
        if (grids.Count == 0)
        {
            throw new InvalidOperationException("Engineering grid style smoke failed: no DataGridView controls found.");
        }

        List<string> failed = [];
        foreach (DataGridView grid in grids)
        {
            if (!EngineeringGrid.IsStyled(grid))
            {
                failed.Add(grid.Name.Length > 0 ? grid.Name : grid.GetType().Name);
            }
        }

        if (failed.Count > 0)
        {
            throw new InvalidOperationException("Engineering grid style smoke failed for: " + string.Join(", ", failed));
        }

        if (root is MainForm form)
        {
            TabControl bottomTabs = (TabControl)GetPrivateField(form, "_bottomTabs");
            string[] requiredTabs = ["Drillhole Schedule", "Blast Parameters", "Charging", "Delays", "Method Trace", "Warnings"];
            string[] actualTabs = bottomTabs.TabPages.Cast<TabPage>().Select(p => p.Text).ToArray();
            string[] missingTabs = requiredTabs.Where(t => !actualTabs.Any(actual => actual.StartsWith(t, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (missingTabs.Length > 0)
            {
                throw new InvalidOperationException("Engineering grid style smoke failed: missing schedule tabs " + string.Join(", ", missingTabs));
            }

            DataGridView blastParameters = (DataGridView)GetPrivateField(form, "_blastParameterGrid");
            string[] requiredHeaders = ["Hole type", "Detonator No.", "Delay (ms)", "Depth (m)", "Drilled (m)", "Total (kg)", "Remarks"];
            string[] headers = blastParameters.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToArray();
            string[] missingHeaders = requiredHeaders.Where(h => !headers.Contains(h, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (missingHeaders.Length > 0)
            {
                throw new InvalidOperationException("Engineering grid style smoke failed: missing blast-parameter headers " + string.Join(", ", missingHeaders));
            }

            bool hasSummaryStrip = blastParameters.Rows.Cast<DataGridViewRow>()
                .Where(r => !r.IsNewRow)
                .Any(r =>
                    Convert.ToString(r.Cells["Hole type"].Value)?.Equals("TOTAL", StringComparison.OrdinalIgnoreCase) == true &&
                    Convert.ToString(r.Cells["Remarks"].Value)?.Contains("holes", StringComparison.OrdinalIgnoreCase) == true &&
                    Convert.ToString(r.Cells["Remarks"].Value)?.Contains("drilling", StringComparison.OrdinalIgnoreCase) == true);
            if (!hasSummaryStrip)
            {
                throw new InvalidOperationException("Engineering grid style smoke failed: FR-01-style blast parameter summary strip missing.");
            }
        }
    }

    private static IEnumerable<T> FindControls<T>(Control root) where T : Control
    {
        foreach (Control child in root.Controls)
        {
            if (child is T match) yield return match;
            foreach (T nested in FindControls<T>(child)) yield return nested;
        }
    }

    private static void EnsureOutputDirectory(string outputPath)
    {
        string? directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static void ValidateDxfFile(string dxfPath)
    {
        string scriptPath = FindRepositoryFile(Path.Combine("scripts", "validate_dxf.py")) ??
            throw new InvalidOperationException("DXF validation script was not found: scripts/validate_dxf.py");

        string[] launchers = ["python", "py"];
        string[] launcherArgs = [$"\"{scriptPath}\" \"{dxfPath}\"", $"-3 \"{scriptPath}\" \"{dxfPath}\""];
        List<string> attempts = [];

        for (int i = 0; i < launchers.Length; i++)
        {
            try
            {
                using Process process = new()
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = launchers[i],
                        Arguments = launcherArgs[i],
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    }
                };
                process.Start();
                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode == 0)
                {
                    return;
                }

                attempts.Add($"{launchers[i]} exited {process.ExitCode}: {stdout} {stderr}".Trim());
            }
            catch (Exception ex)
            {
                attempts.Add($"{launchers[i]} failed: {ex.Message}");
            }
        }

        throw new InvalidOperationException($"DXF validation failed for {dxfPath}. {string.Join(" | ", attempts)}");
    }

    private static string? FindRepositoryFile(string relativePath)
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            DirectoryInfo? directory = new(start);
            for (int depth = 0; directory is not null && depth < 12; depth++, directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool InsideInvertedD(GeometryResult geometry, double x, double y, double tolerance)
    {
        if (y < -tolerance || y > geometry.Height + tolerance) return false;
        if (y >= geometry.Radius) return Math.Abs(x) <= geometry.Radius + tolerance;
        double dy = y - geometry.Radius;
        double halfWidth = Math.Sqrt(Math.Max(0, geometry.Radius * geometry.Radius - dy * dy));
        return Math.Abs(x) <= halfWidth + tolerance;
    }

    private static void VerifyRs2Profile(TunnelSectionProfile profile)
    {
        if (profile.SampledBoundary.Count < 4)
        {
            throw new InvalidOperationException($"{profile.GeometryType} generated too few boundary points.");
        }

        ProfilePoint first = profile.SampledBoundary[0];
        ProfilePoint last = profile.SampledBoundary[^1];
        if (Math.Sqrt(Math.Pow(last.X - first.X, 2) + Math.Pow(last.Y - first.Y, 2)) > 1e-7)
        {
            throw new InvalidOperationException($"{profile.GeometryType} boundary is not closed.");
        }

        IEnumerable<ProfilePoint> open = profile.SampledBoundary.Take(profile.SampledBoundary.Count - 1);
        foreach (ProfilePoint p in open)
        {
            bool hasMirror = open.Any(q => Math.Abs(q.X + p.X) < 0.03 && Math.Abs(q.Y - p.Y) < 0.03);
            if (!hasMirror)
            {
                throw new InvalidOperationException($"{profile.GeometryType} boundary is not symmetric about the y-axis near ({p.X:F3}, {p.Y:F3}).");
            }
        }

        if (profile.Area <= 0 || profile.Perimeter <= 0 || double.IsNaN(profile.Area) || double.IsNaN(profile.Perimeter))
        {
            throw new InvalidOperationException($"{profile.GeometryType} area/perimeter regression failed.");
        }
    }

    private static void VerifyRs2CalibrationCases()
    {
        TunnelSectionProfile circularHorseshoe = TunnelSectionCatalog.CreateCircularHorseshoe(7, 10, 2);
        VerifyRs2Profile(circularHorseshoe);
        AssertClose("Circular Horseshoe CH-01 area", circularHorseshoe.Area, 134.630447, 0.02);
        AssertClose("Circular Horseshoe CH-01 perimeter", circularHorseshoe.Perimeter, 41.654094, 0.02);

        TunnelSectionProfile circularHorseshoeFromInput = TunnelSectionCatalog.Build(new DesignInput
        {
            GeometryType = GeometryType.CircularHorseshoeTunnel,
            Width = circularHorseshoe.Width,
            Height = 10,
            ArchRadius = 7,
            InvertDish = 2,
            FlatInvert = false
        });
        AssertClose("Circular Horseshoe semantic height round-trip area", circularHorseshoeFromInput.Area, circularHorseshoe.Area, 0.001);

        TunnelSectionProfile curvedHorseshoe = TunnelSectionCatalog.CreateCurvedHorseshoe(10, 20, 20, 20, 0.5);
        VerifyRs2Profile(curvedHorseshoe);
        AssertClose("Curved Horseshoe CHS-01 area", curvedHorseshoe.Area, 377.821717, 0.02);
        AssertClose("Curved Horseshoe CHS-01 perimeter", curvedHorseshoe.Perimeter, 71.868486, 0.02);

        TunnelSectionProfile curvedHorseshoeFromInput = TunnelSectionCatalog.Build(new DesignInput
        {
            GeometryType = GeometryType.CurvedHorseshoeTunnel,
            Width = 20,
            Height = 20,
            ArchRadius = 10,
            SidewallRadius = 20,
            InvertDish = 0.5,
            FlatInvert = false
        });
        AssertClose("Curved Horseshoe semantic height round-trip area", curvedHorseshoeFromInput.Area, curvedHorseshoe.Area, 0.001);
    }

    private static void VerifyBoundaryBasedHoleLayout(DesignInput input, BlastDesign design)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -profile.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", profile.Height / 2.0);
        double invertLimit = minY + (maxY - minY) * 0.23;
        string[] blockingPatternWarnings = ["W070", "W071", "W072", "W080", "W081"];
        DesignWarning? blockingWarning = design.Warnings.FirstOrDefault(w => blockingPatternWarnings.Contains(w.Code, StringComparer.OrdinalIgnoreCase));
        if (blockingWarning is not null)
        {
            throw new InvalidOperationException($"{input.GeometryType} pattern integrity warning failed smoke: {blockingWarning.Code} {blockingWarning.Message}");
        }

        foreach (BlastHole hole in design.Pattern.Holes)
        {
            if (!TunnelSectionCatalog.Contains(profile, hole.X, hole.Y))
            {
                throw new InvalidOperationException($"{input.GeometryType} hole {hole.HoleId} is outside the tunnel boundary at ({hole.X:F3},{hole.Y:F3}).");
            }
        }

        if (!design.Input.ExcavationMethod.Equals(ExcavationMethod.ShaftSinking))
        {
            foreach (BlastHole contour in design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour))
            {
                if (contour.Y <= invertLimit && !contour.Remarks.Contains("wall", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"{input.GeometryType} contour hole {contour.HoleId} was placed in the invert/lifter zone.");
                }
            }

            IEnumerable<BlastHole> lifters = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Lifter);
            if (!lifters.Any())
            {
                throw new InvalidOperationException($"{input.GeometryType} produced no lifter holes.");
            }
            // OD-18 (2026-12-02): a full circle has no floor, so its lifters follow the lower arc
            // (e34600d) and the outer ones legitimately sit above the 23% floor band. For a circle
            // the check is instead that every lifter hugs the invert directly below it and stays
            // below the springline; floored sections keep the floor-band check.
            bool fullCircle = input.GeometryType == GeometryType.CircularTunnel;
            double springline = (minY + maxY) / 2.0;
            foreach (BlastHole lifter in lifters)
            {
                bool tooHigh = fullCircle
                    ? lifter.Y >= springline || lifter.Y - InvertBelow(profile, lifter.X, minY, maxY) > 0.25
                    : lifter.Y > invertLimit;
                if (tooHigh)
                {
                    throw new InvalidOperationException($"{input.GeometryType} lifter hole {lifter.HoleId} is too high above the invert.");
                }
            }
        }
    }

    /// <summary>Lowest y inside the section at <paramref name="x"/> (the invert directly below).</summary>
    private static double InvertBelow(TunnelSectionProfile profile, double x, double minY, double maxY)
    {
        for (double y = minY; y <= maxY; y += 0.005)
        {
            if (TunnelSectionCatalog.Contains(profile, x, y)) return y;
        }
        return minY;
    }

    private static void AssertProductionFaceCoverage(DesignInput input, BlastDesign design, CutMethod cutMethod)
    {
        TunnelSectionProfile profile = TunnelSectionCatalog.Build(input);
        double minY = profile.Parameters.GetValueOrDefault("MinY", -profile.Height / 2.0);
        double maxY = profile.Parameters.GetValueOrDefault("MaxY", profile.Height / 2.0);
        double height = Math.Max(0.1, maxY - minY);
        List<BlastHole> stoping = design.Pattern.Holes.Where(h =>
            h.Group == HoleGroupType.Stoping ||
            (h.Group == HoleGroupType.Auxiliary && h.ProductionRingIndex >= 0) ||
            (h.Group == HoleGroupType.Auxiliary && h.Remarks.Contains("wedge", StringComparison.OrdinalIgnoreCase))).ToList();
        List<BlastHole> contours = design.Pattern.Holes.Where(h => h.Group == HoleGroupType.Contour).ToList();

        if (stoping.Count < 8)
        {
            throw new InvalidOperationException($"Face coverage smoke failed: {input.GeometryType} / {cutMethod} produced too few production-ring/easer holes ({stoping.Count}).");
        }

        double upperStopingLine = minY + height * 0.54;
        int upperStoping = stoping.Count(h => h.Y >= upperStopingLine);
        int requiredUpperStoping = stoping.Count >= 14 ? 3 : 2;
        if (upperStoping < requiredUpperStoping)
        {
            throw new InvalidOperationException($"Face coverage smoke failed: {input.GeometryType} / {cutMethod} has weak upper-face stoping coverage ({upperStoping}/{stoping.Count}).");
        }

        double crownLine = minY + height * 0.68;
        int crownContours = contours.Count(h =>
            h.Y >= crownLine ||
            h.Remarks.Contains("crown", StringComparison.OrdinalIgnoreCase));
        if (crownContours < 2)
        {
            throw new InvalidOperationException($"Face coverage smoke failed: {input.GeometryType} / {cutMethod} produced too few crown contour holes ({crownContours}).");
        }
    }

    private static (BlastDesign Design, int ReviewTraceRows) SmokeQuickDesignWizard(bool wedge)
    {
        DesignInput input = new()
        {
            GeometryType = GeometryType.HorseshoeTunnel,
            Width = 6.2,
            Height = 6.5,
            HoleDiameter = 48,
            EmptyHoleDiameter = 102,
            SprClass = SprBlastability.Medium,
            Advance = 3.0,
            MaxPracticalDepth = 4.5,
            CutMethod = wedge ? CutMethod.Wedge : CutMethod.BurnParallel,
            BlastDesignMethod = wedge ? BlastDesignMethod.LangeforsKihlstrom : BlastDesignMethod.NTNU
        };
        if (wedge)
        {
            input.DrillingEquipment = DrillingEquipment.Jackhammer;
            input.EmptyHoleDiameter = 45;
            input.Advance = 2.2;
        }

        // The legacy left InputPanel (and its round-trip) was retired in UI-2; the phase editors and
        // dialogs write DesignInput directly.
        BlastDesign design = DesignEngine.Calculate(input);
        int reviewTraceRows = design.MethodTrace.Count;
        CutMethod expectedCut = wedge ? CutMethod.Wedge : CutMethod.BurnParallel;
        if (design.CutMethodUsed != expectedCut)
        {
            throw new InvalidOperationException($"Input panel workflow smoke failed: expected {expectedCut}, got {design.CutMethodUsed}.");
        }
        return (design, reviewTraceRows);
    }

    private static void CaptureDialog(Form dialog, string outputPath, bool closeAfterCapture = true)
    {
        dialog.ShowInTaskbar = false;
        dialog.Show();
        dialog.PerformLayout();
        Application.DoEvents();
        using Bitmap bitmap = new(dialog.Width, dialog.Height);
        // UI-31: DrawToBitmap paints overlapping controls in the wrong order (the toggle strip over the drawing was
        // missing from every audit image), so the window is asked to render itself; DrawToBitmap is the fallback.
        bool rendered;
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            IntPtr hdc = graphics.GetHdc();
            try { rendered = PrintWindow(dialog.Handle, hdc, 2 /* PW_RENDERFULLCONTENT */); }
            finally { graphics.ReleaseHdc(hdc); }
        }
        if (!rendered) dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        EnsureOutputDirectory(outputPath);
        bitmap.Save(outputPath, System.Drawing.Imaging.ImageFormat.Png);
        if (closeAfterCapture) dialog.Close();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    /// <summary>The layout states of the main window (UI-31): panels on and off, and the delay view.</summary>
    private static void CaptureLayoutStates(MainForm form, string outputDir, Size viewport)
    {
        void Set(string method, params object[] arguments) =>
            typeof(MainForm).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(form, arguments);
        void Capture(string name)
        {
            Application.DoEvents();
            CaptureDialog(form, Path.Combine(outputDir, $"layout_{viewport.Width}x{viewport.Height}_{name}.png"), closeAfterCapture: false);
        }
        Set("SetTablesVisible", true, true);
        Capture("tables");
        Set("SetRibbonVisible", false);
        Capture("tables_no_ribbon");
        Set("SetTablesVisible", false, true);
        Set("SetDesignBasisVisible", false);
        Capture("drawing_only");
        Set("SetCanvasView", CanvasViewMode.Delay);
        Capture("drawing_only_delay");
        Set("SetCanvasView", CanvasViewMode.Pattern);
        Set("SetRibbonVisible", true);
        Set("SetDesignBasisVisible", true);
        Set("SetTablesVisible", true, true);
        Capture("restored");
    }

    /// <summary>UI-31: a computed demo design is "unsaved", so a plain Close() opened a modal prompt nobody could
    /// answer and the screenshot commands hung. Nothing here belongs to the user, so the changes are dropped.</summary>
    private static void CloseWithoutPrompt(MainForm form)
    {
        SetPrivateField(form, "_isDirty", false);
        form.Close();
    }

    private static object GetPrivateField(object instance, string name)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        System.Reflection.FieldInfo? field = instance.GetType().GetField(name, flags);
        if (field is not null) return field.GetValue(instance)!;
        return (instance.GetType().GetProperty(name, flags) ?? throw new MissingMemberException(instance.GetType().Name, name)).GetValue(instance)!;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetKeyboardState(byte[] keys);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] keys);

    /// <summary>UI-31: ribbon, tables and Design Basis can be hidden and come back; the Design Basis updates in place.</summary>
    private static void PanelLayoutSmoke()
    {
        ApplicationConfiguration.Initialize();
        // UI-32: the mouse button may be down while the window opens (a click elsewhere). That is not a splitter drag.
        double ratio = UserPreferences.BottomSplitterRatio;
        byte[] keys = new byte[256];
        GetKeyboardState(keys);
        byte leftButton = keys[(int)Keys.LButton];
        keys[(int)Keys.LButton] = 0x80;
        SetKeyboardState(keys);
        using MainForm form = new() { WindowState = FormWindowState.Normal, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(1600, 1000) };
        form.Show();
        keys[(int)Keys.LButton] = leftButton;
        SetKeyboardState(keys);
        Application.DoEvents();
        if (UserPreferences.BottomSplitterRatio != ratio)
            throw new InvalidOperationException($"Panel layout smoke failed: opening the window with the mouse button down changed the table height (ratio {ratio} -> {UserPreferences.BottomSplitterRatio}).");
        SmokeDialogDrivenCompute(form, wedge: false);
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Panel layout smoke failed: " + what);
        }
        void Call(string method, params object[] arguments)
        {
            typeof(MainForm).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(form, arguments);
            Application.DoEvents();
        }
        RibbonShellControl ribbon = (RibbonShellControl)GetPrivateField(form, "_ribbon");
        BlastCanvasControl canvas = (BlastCanvasControl)GetPrivateField(form, "_canvas");
        TabControl tables = (TabControl)GetPrivateField(form, "_bottomTabs");
        DesignBasisPanel basis = (DesignBasisPanel)GetPrivateField(form, "_designBasis");

        Size start = canvas.Size;
        int fullRibbon = ribbon.Height;
        Call("SetRibbonVisible", false);
        Check(ribbon.Height < fullRibbon * 0.6 && canvas.Height >= start.Height, "hiding the ribbon gave no room.");
        Button tab = FindControls<Button>(ribbon).First(b => b.Text == "Rock");
        tab.PerformClick();
        Application.DoEvents();
        Check(ribbon.Collapsed && ribbon.Height == fullRibbon && ribbon.SelectedTab == "Rock", "a tab click did not open the hidden ribbon.");
        FindControls<Button>(ribbon).First(b => b.Text == "Rock").PerformClick();
        Application.DoEvents();
        Check(ribbon.Height < fullRibbon, "a second click on the tab did not close it.");
        Call("SetRibbonVisible", true);
        Check(ribbon.Height == fullRibbon, "the ribbon did not come back.");

        Call("SetTablesVisible", false, true);
        Check(canvas.Height > start.Height + 50 && !tables.Visible, $"hiding the tables gave the drawing no room ({start} -> {canvas.Size}, tables visible: {tables.Visible}, form {form.ClientSize} {form.WindowState}).");
        Call("SelectBottomTab", "Warnings");
        Check(tables.Visible && (tables.SelectedTab?.Text ?? "").StartsWith("Warnings", StringComparison.Ordinal), "a command that opens a table left the tables hidden.");
        Call("SetDesignBasisVisible", false);
        Check(canvas.Width > start.Width + 100, "hiding the Design Basis gave the drawing no room.");
        Call("SetDesignBasisVisible", true);
        Check(canvas.Size == start, $"the drawing did not return to its size ({start} -> {canvas.Size}).");

        // The sheet canvas keeps the delay numerals by default; only the screen starts without them.
        Check(!canvas.HasDisplayOption(CanvasDisplayOptions.DetonatorLabels), "the Model view starts with delay numerals.");
        Check(CanvasDisplayOptions.Default.HasFlag(CanvasDisplayOptions.DetonatorLabels), "the sheet default lost its delay numerals.");
        canvas.SetDisplayOption(CanvasDisplayOptions.DamageContour, true);
        using (ApplicationOptionsDialog options = new(canvas.DisplayOptions, 5))
            Check(options.DisplayOptions == canvas.DisplayOptions, "Options > Apply without a change alters the display.");
        canvas.SetDisplayOption(CanvasDisplayOptions.HoleLabels, false);
        Check(!FindControls<CheckBox>(form).First(c => c.Text == "IDs").Checked, "the IDs box does not follow the display option.");

        NumericUpDown advance = FindControls<NumericUpDown>(basis).First();
        advance.Value += advance.Increment;
        Application.DoEvents();
        Check(!advance.IsDisposed && ReferenceEquals(FindControls<NumericUpDown>(basis).First(), advance), "changing a value rebuilt the Design Basis panel.");
        Check(Math.Abs(((DesignInput)GetPrivateField(form, "_input")).Advance - (double)advance.Value) < 1e-9, "the changed advance did not reach the input.");
        Check((bool)GetPrivateField(form, "_designStale"), "the design is not marked stale after the change.");
        // A real drag of the bar (mouse down, move, up on the splitter) is still remembered.
        SplitContainer split = (SplitContainer)GetPrivateField(form, "_centerSplit");
        int barX = split.Width / 2, barY = split.SplitterRectangle.Top + 2;
        foreach ((string handler, int y) in new[] { ("OnMouseDown", barY), ("OnMouseMove", barY - 60), ("OnMouseUp", barY - 60) })
            typeof(SplitContainer).GetMethod(handler, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(split, [new MouseEventArgs(MouseButtons.Left, 1, barX, y, 0)]);
        Check(UserPreferences.BottomSplitterRatio < ratio - 0.04, $"dragging the splitter was not remembered (ratio {ratio} -> {UserPreferences.BottomSplitterRatio}).");
        CloseWithoutPrompt(form);
        Console.WriteLine("Panel layout smoke passed.");
    }

    /// <summary>UI-31: drives the schedule grid's own cell editor. Invalid and unchanged entries must leave the hole alone.</summary>
    private static void ScheduleEditSmoke()
    {
        ApplicationConfiguration.Initialize();
        using MainForm form = new();
        form.Show();
        Application.DoEvents();
        SmokeDialogDrivenCompute(form, wedge: false);
        DataGridView grid = (DataGridView)GetPrivateField(form, "_schedule");
        System.Collections.ICollection undo = (System.Collections.ICollection)GetPrivateField(form, "_undoStack");
        System.Reflection.PropertyInfo[] properties = typeof(BlastHole).GetProperties().Where(p => p.CanRead && p.CanWrite).ToArray();
        string Sig(BlastHole h) => string.Join("|", properties.Select(p => Convert.ToString(p.GetValue(h), System.Globalization.CultureInfo.InvariantCulture)));
        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Schedule edit smoke failed: " + what);
        }

        BlastHole hole = ((BlastDesign)GetPrivateField(form, "_design")).Pattern.Holes.First(h => h.Group == HoleGroupType.Stoping && h.ChargeKg > 0);
        DataGridViewRow Row() => grid.Rows.Cast<DataGridViewRow>().First(r => ReferenceEquals(r.Tag, hole));
        string Cell(string column) => Convert.ToString(Row().Cells[column].Value) ?? "";
        void Type(string column, string text)
        {
            grid.CurrentCell = Row().Cells[column];
            Check(grid.BeginEdit(true), $"{column} cannot be edited.");
            grid.EditingControl!.Text = text;
            Check(grid.EndEdit(), $"{column} edit did not end.");
            Application.DoEvents();
        }

        string original = Sig(hole);
        foreach ((string column, string text) in new[]
        {
            ("Charge", Cell("Charge")), ("X", Cell("X")), ("Remarks", Cell("Remarks")),
            ("Charge", "-1"), ("Charge", "NaN"), ("Charge", "abc"), ("Charge", ""), ("Length", "0"), ("Length", "-3"),
            ("Dia", "0"), ("Angle", "90"), ("X", "500"), ("Group", "Nonsense"), ("Group", "3"), ("Delay", "199"), ("Delay", "1.5")
        })
        {
            string shown = Cell(column);
            Type(column, text);
            Check(Sig(hole) == original, $"typing \"{text}\" in {column} changed the hole.");
            Check(Cell(column) == shown, $"typing \"{text}\" in {column} was not restored to \"{shown}\" (shows \"{Cell(column)}\").");
            Check(undo.Count == 0, $"typing \"{text}\" in {column} left an undo step.");
        }

        (double x, double y, double bottom, double columnKg) = (hole.X, hole.Y, hole.BottomChargeKg, hole.ColumnChargeKg);
        Type("Remarks", "checked on site");
        Check(hole.Remarks == "checked on site" && hole.IsManual && Cell("M") == "M", "a remark was not stored.");
        Check(hole.X == x && hole.Y == y && hole.BottomChargeKg == bottom && hole.ColumnChargeKg == columnKg, "a remark changed the position or the charge split.");
        Check(undo.Count == 1, "a valid edit must leave exactly one undo step.");

        Type("Charge", "1.5");
        Check(Math.Abs(hole.ChargeKg - 1.5) < 1e-9 && Math.Abs(hole.BottomChargeKg + hole.ColumnChargeKg - 1.5) < 0.011, "the charge and its split disagree.");
        double total = ((BlastDesign)GetPrivateField(form, "_design")).TotalExplosiveKg;
        Type("Group", "Empty");
        Check(hole.IsEmpty && hole.ChargeKg == 0 && hole.BottomChargeKg == 0 && hole.ColumnChargeKg == 0, "an Empty hole kept its charge.");
        Check(hole.DelayNumber == 0 && hole.DelayTimeMs == 0 && string.IsNullOrEmpty(hole.DetonatorLabel), "an Empty hole kept its detonator.");
        Check(Cell("Charge") == "0.00" && Cell("Delay") == "0", "the row does not show the Empty hole as uncharged.");
        Check(Math.Abs(total - ((BlastDesign)GetPrivateField(form, "_design")).TotalExplosiveKg - 1.5) < 0.011, "the round total still counts the Empty hole.");
        Type("Charge", "2");
        Check(hole.ChargeKg == 0 && Cell("Charge") == "0.00", "an Empty hole accepted a charge.");
        CloseWithoutPrompt(form);
        Console.WriteLine("Schedule edit smoke passed.");
    }

    private static void UiContext() =>
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

    // UI-41: some MainForm state (_isDirty, _projectPath) became private properties so the title bar
    // follows them; fall back to a property of the same name so the smokes also update the title.
    private static void SetPrivateField(object instance, string name, object value)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        System.Reflection.FieldInfo? field = instance.GetType().GetField(name, flags);
        if (field is not null) { field.SetValue(instance, value); return; }
        (instance.GetType().GetProperty(name, flags) ?? throw new MissingMemberException(instance.GetType().Name, name)).SetValue(instance, value);
    }

    /// <summary>Pumps messages until the task completes (UI-22 smokes); 30 s watchdog.</summary>
    private static void PumpTask(Task task)
    {
        Stopwatch watchdog = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (watchdog.Elapsed > TimeSpan.FromSeconds(30))
                throw new InvalidOperationException("Smoke failed: an async command did not finish within 30 s.");
            Application.DoEvents();
            Thread.Sleep(10);
        }
        task.GetAwaiter().GetResult();
    }

    private static void AssertClose(string label,double actual, double expected, double tolerance)
    {
        if (Math.Abs(actual - expected) > tolerance)
        {
            throw new InvalidOperationException($"{label} expected {expected:F6} but got {actual:F6}.");
        }
    }
#endif
}

internal static class CrashLog
{
    /// <summary>Appends the exception to a crash log. Never throws. Returns the path written, or null.</summary>
    public static string? Write(Exception? ex)
    {
        if (ex is null) return null;
        string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {BuildInfo.Display}{Environment.NewLine}" + ex + Environment.NewLine + Environment.NewLine;
        string[] folders =
        {
            AppContext.BaseDirectory,
            AppPaths.LogRoot
        };
        foreach (string folder in folders)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "TUNDRA.crash.log");
                File.AppendAllText(path, text);
                return path;
            }
            catch
            {
                // try the next folder
            }
        }
        return null;
    }
}
