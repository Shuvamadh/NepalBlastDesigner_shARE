using NepalBlastDesigner.Core;

namespace NepalBlastDesigner.UI;

/// <summary>UI-39: the field results of the project - shown as a tab under the drawing, with add, edit and delete.</summary>
public sealed partial class MainForm
{
    internal const string FieldResultsTabName = "Field Results";

    private readonly Button _editFieldResultButton = SmallActionButton("Edit...");
    private readonly Button _deleteFieldResultButton = SmallActionButton("Delete");

    private TabPage BuildFieldResultsTab()
    {
        Button add = SmallActionButton("Add...");
        Button import = SmallActionButton("Import CSV...");
        Button export = SmallActionButton("Export CSV...");
        add.Click += (_, _) => AddFieldResult();
        _editFieldResultButton.Click += (_, _) => EditSelectedFieldResult();
        _deleteFieldResultButton.Click += (_, _) => DeleteSelectedFieldResult();
        import.Click += (_, _) => RunCommand("Import Field Results", ImportFieldResultsCsv);
        export.Click += (_, _) => RunCommand("Export Field Results", ExportFieldResultsCsv);
        _toolTip.SetToolTip(add, "Record the measured result of a blasted round");

        FlowLayoutPanel actions = new()
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Padding = new Padding(2)
        };
        actions.Controls.AddRange([add, _editFieldResultButton, _deleteFieldResultButton, import, export]);

        _fieldResultList.Dock = DockStyle.Fill;
        _fieldResultList.IntegralHeight = false;
        _fieldResultList.HorizontalScrollbar = true;
        _fieldResultList.SelectedIndexChanged += (_, _) => UpdateFieldResultButtons();
        _fieldResultList.DoubleClick += (_, _) => EditSelectedFieldResult();

        TabPage page = new(FieldResultsTabName);
        page.Controls.Add(_fieldResultList);
        page.Controls.Add(actions);
        RefreshFieldResults();
        return page;
    }

    private void UpdateFieldResultButtons() =>
        _editFieldResultButton.Enabled = _deleteFieldResultButton.Enabled = SelectedFieldResult() is not null;

    private void AddFieldResult()
    {
        _input = ReadInput();
        double plannedAdvance = _design?.Input.Advance ?? _input.Advance;
        using FieldResultForm form = new(plannedAdvance, _input.Chainage, null, CurrentLearningSnapshot());
        if (form.ShowDialog(this) != DialogResult.OK) return;
        AddFieldResultRecord(form.Result);
    }

    /// <summary>Gives the record its ids, binds it to the computed design and adds it to the project.</summary>
    internal void AddFieldResultRecord(FieldResult result)
    {
        result.FieldResultId = FieldResultIds.NextResultId(_fieldResults);
        result.BlastRoundId = FieldResultIds.NextRoundId(_fieldResults);
        BindFieldResultToCurrentDesign(result);
        _fieldResults.Add(result);
        FieldResultsChanged($"Field result added: pull efficiency {result.PullEfficiency:P0}");
    }

    private void EditSelectedFieldResult()
    {
        if (SelectedFieldResult() is not FieldResult selected) return;
        _input = ReadInput();
        using FieldResultForm form = new(selected.PlannedAdvance > 0 ? selected.PlannedAdvance : (_design?.Input.Advance ?? _input.Advance), selected.Chainage, selected, FeaturesForFieldResult(selected));
        if (form.ShowDialog(this) != DialogResult.OK) return;
        ReplaceFieldResult(selected, form.Result);
    }

    internal void ReplaceFieldResult(FieldResult selected, FieldResult edited)
    {
        int index = _fieldResults.IndexOf(selected);
        if (index < 0) return;
        if (edited.BlastRoundId <= 0) edited.BlastRoundId = selected.BlastRoundId;
        _fieldResults[index] = edited;
        FieldResultsChanged($"Edited field result: {edited.Chainage}, pull {edited.PullEfficiency:P0}");
    }

    private void DeleteSelectedFieldResult()
    {
        if (SelectedFieldResult() is not FieldResult selected) return;
        if (Ask("delete-field-result", $"Delete field result for {selected.Chainage} on {selected.BlastDate:yyyy-MM-dd}?\n\nThis cannot be undone.",
                "Delete Field Result", MessageBoxButtons.YesNo, DialogResult.Yes) != DialogResult.Yes) return;

        _fieldResults.Remove(selected);
        FieldResultsChanged("Deleted field result");
    }

    private void FieldResultsChanged(string status)
    {
        RefreshFieldResults();
        FillIntelligence();
        UpdateModelTree();
        MarkDirty();
        _statusText.Text = status;
    }

    private void RefreshFieldResults()
    {
        _fieldResultList.Items.Clear();
        if (_fieldResults.Count == 0)
        {
            _fieldResultList.Items.Add("No field results yet.");
            _fieldResultList.Items.Add("Add verified results after each blast round to build local learning data.");
        }
        else
        {
            foreach (FieldResult result in _fieldResults.OrderByDescending(r => r.BlastDate))
                _fieldResultList.Items.Add(new FieldResultListItem(result, QualityForFieldResult(result)));
        }
        UpdateFieldResultButtons();
    }

    private FieldResult? SelectedFieldResult() =>
        _fieldResultList.SelectedItem is FieldResultListItem item ? item.Result : null;
}
