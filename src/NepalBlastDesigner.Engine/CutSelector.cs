using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.Engine;

public static class CutSelector
{
    public static CutRecommendationResult Recommend(DesignInput input, GeometryResult geometry)
    {
        Dictionary<CutMethod, double> score = new()
        {
            [CutMethod.BurnParallel] = 0,
            [CutMethod.Wedge] = 0
        };
        Dictionary<CutMethod, List<string>> notes = score.Keys.ToDictionary(k => k, _ => new List<string>());

        AddEquipment(score, notes, input.DrillingEquipment);
        AddAdvance(score, notes, input.Advance);
        double burnReliefTerm = AddEmptyHole(score, notes, input.EmptyHoleDiameter);
        AddFaceArea(score, notes, geometry.Area);
        AddRock(score, notes, input.UCS, input.ProtodyakonovF);
        AddRockClass(score, notes, input.RockMassQualityClass);
        AddAccuracy(score, notes, input.DrillingAccuracyPercent);
        AddGeometry(score, notes, geometry, input);

        if (input.Groundwater is GroundwaterCondition.Dripping or GroundwaterCondition.Flowing)
        {
            score[CutMethod.BurnParallel] -= 2;
            score[CutMethod.Wedge] -= 1;
            notes[CutMethod.BurnParallel].Add("groundwater penalty for precision burn cut");
            notes[CutMethod.Wedge].Add("minor groundwater penalty");
        }

        AddSameSizeReliefCut(score, notes, input, burnReliefTerm);

        if (input.CutMethod != CutMethod.Auto && score.ContainsKey(input.CutMethod))
        {
            score[input.CutMethod] += 10;
            notes[input.CutMethod].Add("engineer preference bonus");
        }

        List<string> advisories = [];
        if (input.IsFoliated)
        {
            // Bhandari 1997 Ch.13.5.1: angled cuts are laid out to suit the fissures/foliation
            // (e.g. a horizontal cut for horizontal fissures); NTNU 2A-05 sec 3.11 rotates a fan cut
            // to attack schistosity perpendicularly. Orientation guidance only - no score change.
            advisories.Add("Foliated rock: if a V-cut is used, orient the V pairs to break across the foliation (Bhandari 1997 13.5.1; NTNU 2A-05 3.11).");
        }

        CutMethod best = score.OrderByDescending(x => x.Value).First().Key;
        double bestScore = Math.Clamp(score[best], 0, 100);
        string reason = best switch
        {
            CutMethod.BurnParallel => "Accurate drilling, available relief-hole diameter, and face size support an NTNU-style parallel-hole cut.",
            CutMethod.SmallReliefParallel => "No reamer for large relief holes, but drilling accuracy and face size support a parallel cut whose relief holes are drilled with the charged-hole bit.",
            CutMethod.Wedge => "Equipment, advance length, or drilling accuracy favours a wedge/V-cut over a precise parallel burn cut.",
            _ => "Cut selected from engineering score."
        };
        return new CutRecommendationResult
        {
            RecommendedMethod = best,
            Score = bestScore,
            Reason = reason,
            Scores = score.Select(s => new CutScore(s.Key, Math.Clamp(s.Value, 0, 100), string.Join("; ", notes[s.Key]))).ToList(),
            Warnings = advisories
        };
    }

    /// <summary>UI-8 geology term (2026-09-26). DoED rock class I-II (hard/massive): the large-hole
    /// parallel cut "allows a deep pull even in tough rock formations" (DoED guideline md:5401-5403)
    /// while hard rock needs a series of wedges for an angled cut (Bhandari 1997 13.5.1). Class IV-VI
    /// (easily blasted): the V-cut "is satisfactory in easily blasted rocks" (Bhandari 1997 13.5.1).
    /// Class III or unset: neutral. Deliberately small (+8) next to equipment/relief/face terms.</summary>
    private static void AddRockClass(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, int rockClass)
    {
        if (rockClass is 1 or 2)
        {
            s[CutMethod.BurnParallel] += 8; n[CutMethod.BurnParallel].Add("hard/massive rock (class I-II): large-hole cut pulls deep in tough rock (DoED)");
            n[CutMethod.Wedge].Add("hard rock (class I-II) needs a staged series of wedges (Bhandari 13.5.1)");
        }
        else if (rockClass is >= 4 and <= 6)
        {
            s[CutMethod.Wedge] += 8; n[CutMethod.Wedge].Add("easily blasted rock (class IV-VI) suits a V-cut (Bhandari 13.5.1)");
        }
    }

    private static CutRecommendationResult Build(CutMethod method, double score, string reason, DesignInput input) =>
        new()
        {
            RecommendedMethod = input.CutMethod == CutMethod.Auto ? method : input.CutMethod,
            Score = score,
            Reason = reason,
            Scores = [new CutScore(input.CutMethod == CutMethod.Auto ? method : input.CutMethod, score, reason)]
        };

    private static void AddEquipment(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, DrillingEquipment eq)
    {
        if (eq == DrillingEquipment.BoomJumbo)
        {
            s[CutMethod.BurnParallel] += 25; n[CutMethod.BurnParallel].Add("boomer/jumbo supports accurate parallel holes");
            s[CutMethod.Wedge] += 8; n[CutMethod.Wedge].Add("boomer can drill angled pairs");
        }
        else if (eq == DrillingEquipment.Jackhammer)
        {
            s[CutMethod.BurnParallel] += 5; n[CutMethod.BurnParallel].Add("manual drilling limits parallel-hole accuracy");
            s[CutMethod.Wedge] += 25; n[CutMethod.Wedge].Add("jackhammer practice favours wedge/V-cut");
        }
        else
        {
            s[CutMethod.Wedge] += 15; n[CutMethod.Wedge].Add("general equipment favours robust angled cut");
            s[CutMethod.BurnParallel] += 10; n[CutMethod.BurnParallel].Add("parallel cut possible if accuracy is controlled");
        }
    }

    private static void AddAdvance(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, double advance)
    {
        if (advance > 2.5)
        {
            s[CutMethod.BurnParallel] += 15; n[CutMethod.BurnParallel].Add("long advance benefits from burn cut relief");
        }
        else if (advance >= 1.5)
        {
            s[CutMethod.BurnParallel] += 9; n[CutMethod.BurnParallel].Add("medium advance can use burn cut");
            s[CutMethod.Wedge] += 12; n[CutMethod.Wedge].Add("medium advance suits wedge cut");
        }
        else
        {
            s[CutMethod.Wedge] += 15; n[CutMethod.Wedge].Add("short advance suits wedge cut");
        }
    }

    /// <summary>Returns the score the relief-hole term gave the large-hole parallel cut.</summary>
    private static double AddEmptyHole(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, double dia)
    {
        if (dia >= 75)
        {
            s[CutMethod.BurnParallel] += 20; n[CutMethod.BurnParallel].Add("large empty-hole diameter provides burn relief");
            return 20;
        }
        if (dia >= 50)
        {
            s[CutMethod.BurnParallel] += 12; n[CutMethod.BurnParallel].Add("moderate empty-hole diameter supports burn cut with caution");
            return 12;
        }
        s[CutMethod.BurnParallel] += 2; n[CutMethod.BurnParallel].Add("small/no empty hole weakens burn cut");
        s[CutMethod.Wedge] += 20; n[CutMethod.Wedge].Add("limited empty-hole capacity favours wedge cut");
        return 2;
    }

    /// <summary>
    /// The same-size relief-hole parallel cut shares every drilling, face, rock and water term with the
    /// large-hole parallel cut; only the relief-hole term differs. It scores the large-hole relief
    /// term only when the engineer has said there is no reamer (relief-hole diameter within 5 mm of
    /// the charged-hole diameter), so Auto never swaps a large-hole cut for it. Beyond about 3.2 m
    /// drill depth it needs 6 or more relief holes (Langefors &amp; Kihlstrom 1978 Table 8:4), so it is
    /// marked down there.
    /// </summary>
    private static void AddSameSizeReliefCut(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, DesignInput input, double burnReliefTerm)
    {
        const CutMethod cut = CutMethod.SmallReliefParallel;
        s[cut] = s[CutMethod.BurnParallel] - burnReliefTerm;
        n[cut] = [.. n[CutMethod.BurnParallel].Where(note => !note.Contains("empty hole", StringComparison.OrdinalIgnoreCase) && !note.Contains("empty-hole", StringComparison.OrdinalIgnoreCase))];
        bool noReamer = input.EmptyHoleDiameter <= input.HoleDiameter + 5.0;
        if (noReamer)
        {
            s[cut] += 20; n[cut].Add("no reamer: relief holes are drilled with the charged-hole bit (Langefors 8.2b)");
        }
        else
        {
            n[cut].Add("a reamer for large relief holes is available, so the large-hole parallel cut pulls further for the same drilling");
        }

        if (input.Advance / NtnuPullFactor.ForDiameterMm(input.HoleDiameter) > 3.2)
        {
            s[cut] -= 10; n[cut].Add("beyond about 3.2 m drill depth this cut needs 6 or more same-size relief holes (Langefors Table 8:4)");
        }
    }

    private static void AddFaceArea(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, double area)
    {
        if (area > 20)
        {
            s[CutMethod.BurnParallel] += 10; n[CutMethod.BurnParallel].Add("large face area gives room for burn layout");
        }
        else if (area < 15)
        {
            s[CutMethod.BurnParallel] -= 25;
            s[CutMethod.Wedge] += 55;
            n[CutMethod.BurnParallel].Add("small face below about 15 m2 can read below the NTNU small-drift specific-charge target; use parallel cut only after engineering review");
            n[CutMethod.Wedge].Add("small face below about 15 m2 is better suited to a wedge/V-cut unless drilling accuracy and relief holes are exceptional");
        }
        else if (area >= 10)
        {
            s[CutMethod.BurnParallel] += 7; n[CutMethod.BurnParallel].Add("medium face can accommodate burn layout");
            s[CutMethod.Wedge] += 7; n[CutMethod.Wedge].Add("medium face also suits wedge layout");
        }
        else
        {
            s[CutMethod.Wedge] += 8; n[CutMethod.Wedge].Add("small face can use wedge cut");
        }
    }

    private static void AddRock(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, double ucs, double f)
    {
        if (ucs > 80 || f > 8)
        {
            s[CutMethod.BurnParallel] += 10; n[CutMethod.BurnParallel].Add("hard rock benefits from strong central relief");
        }
        else if (ucs >= 40)
        {
            foreach (CutMethod m in s.Keys.ToList()) { s[m] += 7; n[m].Add("medium-strength rock accepts this cut"); }
        }
        else
        {
            s[CutMethod.Wedge] += 9; n[CutMethod.Wedge].Add("weaker rock can break with wedge cut");
        }
    }

    private static void AddAccuracy(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, double accuracyPercent)
    {
        if (accuracyPercent < 2)
        {
            s[CutMethod.BurnParallel] += 10; n[CutMethod.BurnParallel].Add("high drilling accuracy supports parallel holes");
        }
        else if (accuracyPercent <= 5)
        {
            s[CutMethod.BurnParallel] += 5; n[CutMethod.BurnParallel].Add("moderate drilling accuracy supports burn cut with controls");
        }
        else
        {
            s[CutMethod.Wedge] += 10; n[CutMethod.Wedge].Add("high deviation risk favours more forgiving wedge cut");
        }
    }

    private static void AddGeometry(Dictionary<CutMethod, double> s, Dictionary<CutMethod, List<string>> n, GeometryResult geometry, DesignInput input)
    {
        if (geometry.IsShaft || input.ExcavationMethod == ExcavationMethod.ShaftSinking)
        {
            s[CutMethod.BurnParallel] += 10;
            n[CutMethod.BurnParallel].Add("vertical/shaft-like geometry is kept in the parallel-hole family in the first production release");
            s[CutMethod.Wedge] -= 8;
            n[CutMethod.Wedge].Add("wedge cut is less suitable for shaft-like geometry");
        }

        if (input.Advance > Math.Max(0.1, geometry.Width * 0.50))
        {
            double penalty = geometry.Area < 15 ? 3 : 10;
            s[CutMethod.Wedge] -= penalty;
            n[CutMethod.Wedge].Add(geometry.Area < 15
                ? "V-cut is preferred for this small face, but the round length should be reduced to about half the heading width"
                : "planned advance exceeds the usual V-cut pull limit of about half the heading width");
        }
    }
}
